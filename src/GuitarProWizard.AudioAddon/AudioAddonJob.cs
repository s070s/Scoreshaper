using System.Diagnostics;
using GuitarProWizard.Core.Audio;

namespace GuitarProWizard.AudioAddon;

/// <summary>
/// The Audio Add-on's job: reads the file, finds the beats and tempo, then the notes with their cross-check (or the drum
/// hits), reporting each step, and stops quickly when the token is cancelled. Nothing is written to disk.
/// </summary>
public sealed class AudioAddonJob : IAudioAddon
{
    // The accuracy numbers were measured with a search from E1 to C7 for every instrument (AccuracyCase runner), so the
    // product searches the same range instead of the narrower PitchRanges per kind.
    private static readonly PitchRange SearchRange = new(LowestMidi: 28, HighestMidi: 96);

    // Seconds of work per second of sound, for each step, measured in a Release build on the 7 test-set cases (41 s and 70 s
    // of sound; whole job about 4 s). The time-left estimate scales them by how fast the finished steps really ran (see StepRunner).
    private const double ReadingCost = 0.014;
    private const double BeatsCost = 0.014;
    private const double NotesCost = 0.05;
    private const double CrossCheckCost = 0.026;
    private const double DrumHitsCost = 0.011;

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
        catch (Exception)
        {
            // Never an exception text: the musician reads one plain sentence.
            throw new InvalidDataException(AudioFailures.Unexpected);
        }
        finally
        {
            thread.Priority = priorityBefore;
        }
    }

    private static AudioJobResult Run(string path, AudioKind kind, IProgress<AudioStep> progress, CancellationToken cancellation)
    {
        double seconds = AudioFile.ReadSeconds(path);
        bool isDrums = kind == AudioKind.Drums;
        double[] expected = isDrums
            ? [ReadingCost * seconds, BeatsCost * seconds, DrumHitsCost * seconds]
            : [ReadingCost * seconds, BeatsCost * seconds, NotesCost * seconds, CrossCheckCost * seconds];
        var runner = new StepRunner(progress, expected, cancellation);

        AudioSamples audio = runner.Run(AudioStepNames.Reading, () => AudioFile.Read(path, cancellation), sound => $"{Math.Round(sound.Seconds)} s of sound");
        BeatResult beats = runner.Run(AudioStepNames.Beats, () => BeatTracker.Track(audio.Samples, audio.SampleRate, cancellation), DescribeTempo);

        IReadOnlyList<FoundNote> notes = isDrums
            ? runner.Run(AudioStepNames.DrumHits, () => DrumOnsets.Transcribe(audio.Samples, audio.SampleRate, cancellation), found => Count(found.Count, "drum hit"))
            : FindMarkedNotes(runner, audio, kind, cancellation);

        TempoChoice found = beats.Found;
        return new AudioJobResult(notes, found.BeatSeconds, found.BeatsPerMinute, beats.Half, beats.Double);
    }

    private static IReadOnlyList<FoundNote> FindMarkedNotes(StepRunner runner, AudioSamples audio, AudioKind kind, CancellationToken cancellation)
    {
        IReadOnlyList<FoundNote> pyinNotes = runner.Run(
            AudioStepNames.Notes,
            () => NoteCutter.Transcribe(audio.Samples, audio.SampleRate, SearchRange, cancellation),
            found => $"{Count(found.Count, "note")} so far");

        return runner.Run(
            AudioStepNames.CrossCheck,
            () => CrossCheck.Mark(pyinNotes, SpectrumNotes.Transcribe(audio.Samples, audio.SampleRate, cancellation)),
            marked => $"{Count(marked.Count, "note")}, {marked.Count(note => !note.Sure)} to check");
    }

    private static string DescribeTempo(BeatResult beats) =>
        beats.Found.BeatSeconds.Count == 0 ? "no steady beat found" : $"{Math.Round(beats.Found.BeatsPerMinute)} BPM";

    private static string Count(int count, string noun) => count == 1 ? $"1 {noun}" : $"{count} {noun}s";

    /// <summary>
    /// Runs the steps one after another and reports each twice: when it starts and when it is done (with its time and result).
    /// The time left is the work of the steps still to run, from <c>expected</c> (seconds per step on the reference PC),
    /// multiplied by how much slower or faster the finished steps really were than expected.
    /// </summary>
    private sealed class StepRunner(IProgress<AudioStep> progress, double[] expectedSeconds, CancellationToken cancellation)
    {
        private int _nextStep;
        private double _expectedOfFinished;
        private double _actualOfFinished;

        public T Run<T>(string name, Func<T> work, Func<T, string> describe)
        {
            cancellation.ThrowIfCancellationRequested();
            progress.Report(new AudioStep(name, Done: false, TimeSpan.Zero, string.Empty, TimeLeft()));

            Stopwatch stopwatch = Stopwatch.StartNew();
            T result = work();
            stopwatch.Stop();

            _expectedOfFinished += expectedSeconds[_nextStep];
            _actualOfFinished += stopwatch.Elapsed.TotalSeconds;
            _nextStep++;
            progress.Report(new AudioStep(name, Done: true, stopwatch.Elapsed, describe(result), TimeLeft()));
            return result;
        }

        private TimeSpan TimeLeft()
        {
            double speed = _expectedOfFinished > 0 ? _actualOfFinished / _expectedOfFinished : 1;
            double remaining = expectedSeconds.Skip(_nextStep).Sum();
            return TimeSpan.FromSeconds(remaining * speed);
        }
    }
}
