using GuitarProWizard.Core.Audio;
using GuitarProWizard.Core.Batch;

namespace GuitarProWizard.AudioAddon;

/// <summary>
/// The Audio Add-on's job: reads the file (at most 10 minutes), finds the beats, tempo and bar length (beat_this, with the stage 1 tracker as fallback and second opinion), then the notes with their cross-check (or the drum
/// hits), reporting each step, and stops quickly when the token is cancelled. Nothing is written to disk.
/// Single notes (Guitar, Bass, Voice): pYIN finds the notes, then the spectrum method and Basic Pitch check them (sure when all three
/// agree). Chords and Piano: Basic Pitch finds the notes, the spectrum method checks them, and <see cref="ChordGrouper"/> makes chords of them. A model that fails ends the job
/// with the "something went wrong" sentence: the job never falls back to another way on its own.
/// </summary>
public sealed class AudioAddonJob : IAudioAddon
{
    // Seconds of work per second of sound, for each step, measured in a Release build on the 7 test-set cases (41 s and 70 s
    // of sound; whole job about 4 s). The time-left estimate scales them by how fast the finished steps really ran (see StepRunner).
    private const double ReadingCost = 0.014;
    private const double BeatsCost = 0.1; // beat_this and the stage 1 tracker: 17 to 23 s for 200 s of sound, 53 s for 600 s
    private const double NotesCost = 0.05;
    private const double CrossCheckCost = 0.026;
    private const double DrumHitsCost = 0.011;

    // Basic Pitch's own cost per second of sound (windows and notes), measured in a Release build on the 6 pitched test-set cases
    // (5.4 s for 235 s of sound): part of the check step for single notes, the notes step for chords.
    private const double BasicPitchCost = 0.023;

    private readonly Func<OnnxModel> _openBasicPitch;
    private readonly Func<OnnxModel> _openBeatThis;

    public AudioAddonJob()
        : this(OpenShippedBasicPitch, OpenShippedBeatThis)
    {
    }

    /// <summary>For tests: the function that opens the Basic Pitch model (the job disposes the model after the run); beat_this is the shipped one.</summary>
    public AudioAddonJob(Func<OnnxModel> openBasicPitch)
        : this(openBasicPitch, OpenShippedBeatThis)
    {
    }

    /// <summary>For tests: the functions that open the Basic Pitch and the beat_this models (the job disposes each model after use).</summary>
    public AudioAddonJob(Func<OnnxModel> openBasicPitch, Func<OnnxModel> openBeatThis)
    {
        ArgumentNullException.ThrowIfNull(openBasicPitch);
        ArgumentNullException.ThrowIfNull(openBeatThis);
        _openBasicPitch = openBasicPitch;
        _openBeatThis = openBeatThis;
    }

    public int ContractVersion => AudioContract.Version;

    public AudioJobResult Transcribe(string path, AudioKind kind, IProgress<AudioStep> progress, CancellationToken cancellation)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(progress);

        // The job runs below normal priority, so the app stays responsive; the thread gets its old priority back at the end.
        Thread thread = Thread.CurrentThread;
        ThreadPriority priorityBefore = thread.Priority;
        thread.Priority = ThreadPriority.BelowNormal;
        try
        {
            return Run(path, kind, progress, cancellation);
        }
        catch (Exception error) when (error is OperationCanceledException or InvalidDataException)
        {
            throw;
        }
        catch (Exception) when (cancellation.IsCancellationRequested)
        {
            // A step that was stopped half-way can surface as another exception type; the user asked to stop.
            throw new OperationCanceledException(cancellation);
        }
        catch (OutOfMemoryException error)
        {
            throw new InvalidDataException(AudioFailures.OutOfMemory, error);
        }
        catch (Exception error)
        {
            // Never an exception text: the musician reads one plain sentence. The cause goes along for the problem log.
            throw new InvalidDataException(AudioFailures.Unexpected, error);
        }
        finally
        {
            thread.Priority = priorityBefore;
        }
    }

    private AudioJobResult Run(string path, AudioKind kind, IProgress<AudioStep> progress, CancellationToken cancellation)
    {
        // Only a first guess for the time left: a head can claim any length, so the reading decides what is too long.
        double claimed = AudioFile.ReadSeconds(path);
        bool isDrums = kind == AudioKind.Drums;
        bool isClaimBelievable = claimed > 0 && claimed <= AudioFile.MostSeconds;
        var runner = new StepRunner(progress, ExpectedSeconds(kind, claimed), BasicPitchCost * claimed, isClaimBelievable, cancellation);

        AudioSamples audio = runner.Run(
            AudioStepNames.Reading,
            () =>
            {
                AudioSamples sound = AudioFile.Read(path, cancellation);
                runner.Expect(ExpectedSeconds(kind, sound.Seconds), BasicPitchCost * sound.Seconds);
                return sound;
            },
            sound => DescribeReading(sound, isDrums));
        TempoFinding tempo = runner.Run(AudioStepNames.Beats, () => FindTempo(audio, cancellation), DescribeTempo);

        IReadOnlyList<FoundNote> notes = isDrums
            ? runner.Run(AudioStepNames.DrumHits, () => DrumOnsets.Transcribe(audio.Samples, audio.SampleRate, cancellation), found => Count(found.Count, "drum hit"))
            : FindMarkedNotes(runner, audio, kind, ChordGrouper.QuartersPerMinute(tempo.Tempos.Found.BeatsPerMinute, tempo.TimeSignatureUnit), cancellation);

        TempoChoice found = tempo.Tempos.Found;
        return new AudioJobResult(notes, found.BeatSeconds, found.BeatsPerMinute, tempo.Tempos.Half, tempo.Tempos.Double,
            tempo.TimeSignatureBeats, tempo.TimeSignatureUnit, tempo.Unsure, tempo.FirstBarStartSeconds, tempo.TimeSignatureMixed, tempo.CommonBarBeats, audio.SourceSampleRate, tempo.BarsShiftSeconds, audio.Seconds, audio.ClaimedSeconds, audio.SourceChannels);
    }

    // The expected seconds of each step for a sound of this length.
    private static double[] ExpectedSeconds(AudioKind kind, double seconds) => kind switch
    {
        AudioKind.Drums => [ReadingCost * seconds, BeatsCost * seconds, DrumHitsCost * seconds],
        AudioKind.Chords or AudioKind.Piano => [ReadingCost * seconds, BeatsCost * seconds, BasicPitchCost * seconds, CrossCheckCost * seconds],
        _ => [ReadingCost * seconds, BeatsCost * seconds, NotesCost * seconds, (CrossCheckCost + BasicPitchCost) * seconds],
    };

    // beat_this finds the beats and downbeats; the stage 1 tracker runs too, as the second opinion and the fallback.
    private TempoFinding FindTempo(AudioSamples audio, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        using OnnxModel beatThis = _openBeatThis();
        BeatThisFrames frames = BeatThisInput.Run(beatThis, audio, cancellation: cancellation);
        BeatResult stageOne = BeatTracker.Track(audio.Samples, audio.SampleRate, cancellation);
        return BeatThisTempo.Find(frames, stageOne);
    }

    private IReadOnlyList<FoundNote> FindMarkedNotes(StepRunner runner, AudioSamples audio, AudioKind kind, double quartersPerMinute, CancellationToken cancellation)
    {
        using OnnxModel basicPitch = _openBasicPitch();
        return kind is AudioKind.Chords or AudioKind.Piano
            ? FindChordNotes(runner, audio, basicPitch, kind, quartersPerMinute, cancellation)
            : FindSingleNotes(runner, audio, basicPitch, kind, cancellation);
    }

    // Single notes: pYIN is the main finder; the spectrum method and Basic Pitch (overtones left out) are the other two ways.
    private static IReadOnlyList<FoundNote> FindSingleNotes(StepRunner runner, AudioSamples audio, OnnxModel basicPitch, AudioKind kind, CancellationToken cancellation)
    {
        PitchRange searchRange = PitchRanges.SearchRange(kind);
        IReadOnlyList<FoundNote> pyinNotes = runner.Run(
            AudioStepNames.Notes,
            () => HumFilter.Apply(NoteCutter.Transcribe(audio.Samples, audio.SampleRate, searchRange, cancellation), audio.Samples, audio.SampleRate, kind),
            found => $"{Count(found.Count, "note")} so far");

        return runner.Run(
            AudioStepNames.CrossCheck,
            () =>
            {
                IReadOnlyList<FoundNote> spectrumNotes = SpectrumNotes.Transcribe(audio.Samples, audio.SampleRate, searchRange.LowestMidi, cancellation);
                IReadOnlyList<FoundNote> basicPitchNotes = BasicPitchNotes.ToFoundNotes(FindBasicPitchNotes(runner, AudioStepNames.CrossCheck, audio, basicPitch, kind, cancellation));
                return CrossCheck.Mark(pyinNotes, spectrumNotes, basicPitchNotes);
            },
            marked => $"{Count(marked.Count, "note")}, {marked.Count(note => !note.Sure)} to check");
    }

    // Chords and piano: Basic Pitch finds the notes (every note of its own is unsure until the spectrum method agrees), then they are grouped into chords.
    private static IReadOnlyList<FoundNote> FindChordNotes(StepRunner runner, AudioSamples audio, OnnxModel basicPitch, AudioKind kind, double quartersPerMinute, CancellationToken cancellation)
    {
        IReadOnlyList<FoundNote> basicPitchNotes = runner.Run(
            AudioStepNames.Notes,
            () => BasicPitchNotes.ToFoundNotes(FindBasicPitchNotes(runner, AudioStepNames.Notes, audio, basicPitch, kind, cancellation)),
            found => $"{Count(found.Count, "note")} so far");
        if (basicPitchNotes.Count == 0)
        {
            throw new InvalidDataException(AudioFailures.NoNotes);
        }

        IReadOnlyList<FoundNote> chordNotes = runner.Run(
            AudioStepNames.CrossCheck,
            () => ChordGrouper.Group(CrossCheck.Mark(basicPitchNotes, SpectrumNotes.Transcribe(audio.Samples, audio.SampleRate, cancellation: cancellation)), kind, quartersPerMinute),
            marked => $"{Count(marked.Count, "note")}, {marked.Count(note => !note.Sure)} to check");
        if (chordNotes.Count == 0)
        {
            throw new InvalidDataException(AudioFailures.NoNotes);
        }

        return chordNotes;
    }

    // The model's notes for the whole sound; the step line shows the windows done. Overtones go only for single notes.
    private static IReadOnlyList<BasicPitchNote> FindBasicPitchNotes(StepRunner runner, string stepName, AudioSamples audio, OnnxModel basicPitch, AudioKind kind, CancellationToken cancellation)
    {
        BasicPitchFrames frames = BasicPitchInput.Run(basicPitch, audio, (done, all) => runner.ShowWindows(stepName, done, all), cancellation);
        IReadOnlyList<BasicPitchNote> notes = BasicPitchNotes.Create(frames, cancellation);
        return OvertoneFilter.IsOnFor(kind) ? OvertoneFilter.Apply(notes) : notes;
    }

    private static OnnxModel OpenShippedBasicPitch() =>
        OnnxModel.Open(Path.Combine(OnnxModel.ModelsFolder, ModelFiles.BasicPitchName), ModelFiles.BasicPitchSha256);

    private static OnnxModel OpenShippedBeatThis() =>
        OnnxModel.Open(Path.Combine(OnnxModel.ModelsFolder, ModelFiles.BeatThisName), ModelFiles.BeatThisSha256);

    private static string DescribeReading(AudioSamples sound, bool isDrums)
    {
        string length = $"{TimeEstimator.FormatDuration(TimeSpan.FromSeconds(sound.Seconds))} of sound";
        return AudioChoice.WithChannelsNote(AudioFailures.IsLowSampleRate(sound.SourceSampleRate) ? $"{length}, {AudioFailures.LowSampleRate(sound.SourceSampleRate, isDrums)}" : length, sound.SourceChannels);
    }

    /// <summary>"96 BPM, 4/4": the tempo in quarter notes (as the Editor counts it) and the time signature, as the progress list shows them.</summary>
    public static string DescribeTempo(TempoFinding tempo)
    {
        double quartersPerMinute = Math.Round(ChordGrouper.QuartersPerMinute(tempo.Tempos.Found.BeatsPerMinute, tempo.TimeSignatureUnit));
        return tempo.Tempos.Found.BeatSeconds.Count == 0
            ? $"no steady beat found, {quartersPerMinute} BPM used"
            : $"{quartersPerMinute} BPM, {tempo.TimeSignatureBeats}/{tempo.TimeSignatureUnit}";
    }

    private static string Count(int count, string noun) => count == 1 ? $"1 {noun}" : $"{count} {noun}s";

    /// <summary>
    /// Runs the steps one after another and reports each twice: when it starts and when it is done (with its time and result).
    /// The time left is the work of the steps still to run, from <c>expected</c> (seconds per step on the reference PC),
    /// multiplied by how much slower or faster the finished steps really were than expected. While the model counts its windows,
    /// only the part of <c>expectedModelSeconds</c> that is still to do and the steps after the running one are left.
    /// </summary>
    internal sealed class StepRunner(IProgress<AudioStep> progress, double[] expectedSeconds, double expectedModelSeconds, bool isLengthKnown, CancellationToken cancellation,
        Func<TimeSpan>? clock = null)
    {
        // A clock that leaves out sleep: a night with the lid closed is not slow work.
        private readonly Func<TimeSpan> _now = clock ?? AwakeTime();
        private double[] _expected = expectedSeconds;
        private double _expectedModel = expectedModelSeconds;
        private bool _isLengthKnown = isLengthKnown;
        private int _nextStep;
        private double _expectedOfFinished;
        private double _actualOfFinished;

        public T Run<T>(string name, Func<T> work, Func<T, string> describe)
        {
            cancellation.ThrowIfCancellationRequested();
            progress.Report(new AudioStep(name, Done: false, TimeSpan.Zero, string.Empty, TimeLeft()));

            TimeSpan startedAt = _now();
            T result = work();
            TimeSpan took = _now() - startedAt;

            _expectedOfFinished += _expected[_nextStep];
            _actualOfFinished += took.TotalSeconds;
            _nextStep++;
            progress.Report(new AudioStep(name, Done: true, took, describe(result), TimeLeft()));
            return result;
        }

        /// <summary>The expected times once the real length of the sound is known; until then no time left is given.</summary>
        public void Expect(double[] expected, double expectedModel)
        {
            _expected = expected;
            _expectedModel = expectedModel;
            _isLengthKnown = true;
        }

        /// <summary>Shows how many of the model's windows are done, on the line of the step that is running.</summary>
        public void ShowWindows(string name, int done, int all)
        {
            double modelLeft = _expectedModel * (all - done) / all;
            double laterSteps = _expected.Skip(_nextStep + 1).Sum();
            progress.Report(new AudioStep(name, Done: false, TimeSpan.Zero, $"{done} of {all} windows", AtMeasuredSpeed(modelLeft + laterSteps)));
        }

        private static Func<TimeSpan> AwakeTime()
        {
            var awakeClock = new AwakeClock();
            return () => awakeClock.Elapsed;
        }

        // The running step counts as not begun: this is for the moment a step starts or ends.
        private TimeSpan? TimeLeft() => _isLengthKnown ? AtMeasuredSpeed(_expected.Skip(_nextStep).Sum()) : null;

        private TimeSpan AtMeasuredSpeed(double expected)
        {
            double speed = _expectedOfFinished > 0 ? _actualOfFinished / _expectedOfFinished : 1;
            return TimeSpan.FromSeconds(expected * speed);
        }
    }
}
