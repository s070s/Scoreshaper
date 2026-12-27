using System.Diagnostics;
using GuitarProWizard.AudioAddon;
using GuitarProWizard.Core.Audio;
using GuitarProWizard.Tests.Budgets;
using NAudio.Wave;
using Xunit.Abstractions;

namespace GuitarProWizard.Tests.Audio;

/// <summary>The add-on's job: its steps and progress, Stop, the plain error sentence and the resampler at an odd rate. Sounds are made in the test.</summary>
public sealed class AudioAddonTests : IDisposable
{
    private const int FileRate = 22050;
    private const int LongFileRate = 44100;
    private const double ShortSeconds = 8;
    private const double MidSeconds = 20;
    private const double LongSeconds = 300; // five minutes
    private const double NoteSeconds = 0.5;
    private const double HitSeconds = 0.25;
    private const double Amplitude = 0.5;

    // Stop must end the job this fast after the token is cancelled (FR-003).
    private static readonly TimeSpan StopLimit = TimeSpan.FromSeconds(1);

    // A normal run only guards against a Stop that never comes: how soon it comes depends on how busy the PC is.
    private static readonly TimeSpan RunawayLimit = TimeSpan.FromSeconds(30);

    private static TimeSpan LimitFor(TimeSpan budget) =>
        Environment.GetEnvironmentVariable(BudgetFactAttribute.EnvironmentVariable) == "1" ? budget : RunawayLimit;

    private const int OddRate = 44101;
    private const double OddRateSeconds = 1;
    private const double MaxSampleError = 1e-3;
    private const long MaxOddRateTableBytes = 8_000_000; // one exact filter per phase would need about 50 MB

    private readonly string folder = Path.Combine(Path.GetTempPath(), "claude", "audio-addon-tests-" + Guid.NewGuid().ToString("N"));

    private readonly ITestOutputHelper output;

    public AudioAddonTests(ITestOutputHelper output)
    {
        this.output = output;
        Directory.CreateDirectory(folder);
    }

    public void Dispose() => Directory.Delete(folder, recursive: true);

    [Fact]
    public void SingleNotes_RunsTheStepsInOrderWithProgress()
    {
        var steps = new List<AudioStep>();

        AudioJobResult result = new AudioAddonJob().Transcribe(MakeTones(ShortSeconds, FileRate), AudioKind.Guitar, new RecordingProgress(steps), CancellationToken.None);

        string[] expected = [AudioStepNames.Reading, AudioStepNames.Beats, AudioStepNames.Notes, AudioStepNames.CrossCheck];
        AssertStepsInOrder(steps, expected);
        Assert.NotEmpty(result.Notes);
        Assert.NotEmpty(result.BeatSeconds);
        Assert.Equal(result.TempoBeatsPerMinute / 2, result.HalfTempo.BeatsPerMinute, precision: 6);
        Assert.Equal(result.TempoBeatsPerMinute * 2, result.DoubleTempo.BeatsPerMinute, precision: 6);
        Assert.Matches(@"^\d+ BPM, \d/\d$", steps.First(step => step.Done && step.Name == AudioStepNames.Beats).Result);
        Assert.EndsWith(" so far", steps.First(step => step.Done && step.Name == AudioStepNames.Notes).Result);
    }

    [Fact]
    public void Drums_RunsTheStepsInOrderWithProgress()
    {
        var steps = new List<AudioStep>();

        AudioJobResult result = new AudioAddonJob().Transcribe(MakeClicks(ShortSeconds), AudioKind.Drums, new RecordingProgress(steps), CancellationToken.None);

        AssertStepsInOrder(steps, [AudioStepNames.Reading, AudioStepNames.Beats, AudioStepNames.DrumHits]);
        Assert.NotEmpty(result.Notes);
        Assert.EndsWith(" drum hits", steps.First(step => step.Done && step.Name == AudioStepNames.DrumHits).Result);
    }

    [Fact]
    public void ContractVersion_IsTheContractsVersion() =>
        Assert.Equal(AudioContract.Version, new AudioAddonJob().ContractVersion);

    [Fact]
    public void Job_RunsBelowNormalPriority_AndGivesTheOldPriorityBack()
    {
        var seen = new List<ThreadPriority>();
        ThreadPriority before = Thread.CurrentThread.Priority;

        new AudioAddonJob().Transcribe(MakeTones(ShortSeconds, FileRate), AudioKind.Guitar,
            new RecordingProgress([], _ => seen.Add(Thread.CurrentThread.Priority)), CancellationToken.None);

        Assert.NotEmpty(seen);
        Assert.All(seen, priority => Assert.Equal(ThreadPriority.BelowNormal, priority));
        Assert.Equal(before, Thread.CurrentThread.Priority);

        string damaged = Path.Combine(folder, "damaged.wav");
        File.WriteAllText(damaged, "not a sound");
        Assert.Throws<InvalidDataException>(() => new AudioAddonJob().Transcribe(damaged, AudioKind.Guitar, new RecordingProgress([]), CancellationToken.None));
        Assert.Equal(before, Thread.CurrentThread.Priority); // also after a failed job
    }

    [Fact]
    public void ContractVersion3_HasTheNewKindsAndResultFields()
    {
        Assert.Equal(3, AudioContract.Version);
        Assert.True(Enum.IsDefined(AudioKind.Chords));
        Assert.True(Enum.IsDefined(AudioKind.Piano));
        Assert.Equal("Piano (from audio)", AudioMidiWriter.TrackName(AudioKind.Piano));

        var tempo = new TempoChoice(120, []);
        var plain = new AudioJobResult([], [], 120, tempo, tempo);
        Assert.Equal((4, 4, false), (plain.TimeSignatureBeats, plain.TimeSignatureUnit, plain.TempoUnsure));

        var waltz = new AudioJobResult([], [], 120, tempo, tempo, TimeSignatureBeats: 3, TimeSignatureUnit: 4, TempoUnsure: true);
        Assert.Equal((3, 4, true), (waltz.TimeSignatureBeats, waltz.TimeSignatureUnit, waltz.TempoUnsure));
    }

    [Fact]
    public void DamagedFile_GivesOnePlainSentence()
    {
        string path = Path.Combine(folder, "damaged.wav");
        File.WriteAllBytes(path, [.. Enumerable.Range(0, 200).Select(value => (byte)(value * 7))]);

        var error = Assert.Throws<InvalidDataException>(() => new AudioAddonJob().Transcribe(path, AudioKind.Guitar, new RecordingProgress([]), CancellationToken.None));

        Assert.Contains(error.Message, new[] { AudioFailures.Damaged, AudioFailures.UnknownFormat, GuitarProWizard.Core.Playback.SoundFileFailures.WrongKind });
    }

    [Fact]
    public void MissingFile_GivesOnePlainSentence()
    {
        string path = Path.Combine(folder, "missing.wav");

        var error = Assert.Throws<InvalidDataException>(() => new AudioAddonJob().Transcribe(path, AudioKind.Bass, new RecordingProgress([]), CancellationToken.None));

        Assert.Contains("missing.wav", error.Message);
    }

    [Fact]
    [Trait("Category", "Budget")]
    public void Stop_WhileReadingALongFile_EndsWithinASecond()
    {
        string path = MakeTones(LongSeconds, LongFileRate);

        AssertStopsQuickly(path, AudioKind.Guitar, stopAtStep: AudioStepNames.Reading, delay: TimeSpan.FromMilliseconds(300));
    }

    [Theory]
    [InlineData(AudioStepNames.Beats, AudioKind.Guitar)]
    [InlineData(AudioStepNames.Notes, AudioKind.Bass)]
    [InlineData(AudioStepNames.CrossCheck, AudioKind.Voice)]
    [InlineData(AudioStepNames.DrumHits, AudioKind.Drums)]
    [Trait("Category", "Budget")]
    public void Stop_InEachStep_EndsWithinASecond(string stopAtStep, AudioKind kind)
    {
        string path = kind == AudioKind.Drums ? MakeClicks(MidSeconds) : MakeTones(MidSeconds, FileRate);

        // The stop comes as the step starts: some steps take less than a fifth of a second on a fast PC, so a stop that waits
        // could arrive after the job has already finished.
        AssertStopsQuickly(path, kind, stopAtStep, delay: TimeSpan.Zero);
    }

    [ModelFact]
    public void SingleNotes_ShowTheWindowsDoneInTheCheckStep_AndNeverTheModelName()
    {
        var steps = new List<AudioStep>();

        new AudioAddonJob().Transcribe(MakeTones(ShortSeconds, FileRate), AudioKind.Guitar, new RecordingProgress(steps), CancellationToken.None);

        AudioStep[] windowLines = steps.Where(step => !step.Done && step.Result.Contains("windows")).ToArray();
        Assert.NotEmpty(windowLines);
        Assert.All(windowLines, line => Assert.Equal(AudioStepNames.CrossCheck, line.Name));
        Assert.Equal("1 of 9 windows", windowLines[0].Result);
        Assert.Equal("9 of 9 windows", windowLines[^1].Result);
        Assert.All(windowLines, line => Assert.NotNull(line.TimeLeft));
        Assert.DoesNotContain(steps, step => step.Name.Contains("Basic", StringComparison.OrdinalIgnoreCase) || step.Name.Contains("model", StringComparison.OrdinalIgnoreCase));
    }

    [ModelFact]
    public void SingleNotes_TheTimeLeftFallsWithEveryWindow_AndNoneIsLeftAfterTheLast()
    {
        var steps = new List<AudioStep>();

        new AudioAddonJob().Transcribe(MakeTones(ShortSeconds, FileRate), AudioKind.Guitar, new RecordingProgress(steps), CancellationToken.None);

        // The model is the last part of the last step, so nothing is left once its last window is done.
        Assert.Equal(TimeSpan.Zero, AssertTimeLeftFalls(steps, AudioStepNames.CrossCheck));
    }

    [ModelFact]
    public void Chords_TheTimeLeftFallsWithEveryWindow_AndTheCheckIsStillLeftAfterTheLast()
    {
        var steps = new List<AudioStep>();

        new AudioAddonJob().Transcribe(MakeChord(ShortSeconds), AudioKind.Chords, new RecordingProgress(steps), CancellationToken.None);

        Assert.True(AssertTimeLeftFalls(steps, AudioStepNames.Notes) > TimeSpan.Zero);
    }

    // The time left of the step's start and of its 9 windows, each less than the one before; returns the last.
    private static TimeSpan AssertTimeLeftFalls(List<AudioStep> steps, string stepName)
    {
        TimeSpan[] left = steps.Where(step => !step.Done && step.Name == stepName).Select(step => step.TimeLeft!.Value).ToArray();
        Assert.Equal(10, left.Length);
        Assert.All(left.Zip(left.Skip(1)), pair => Assert.True(pair.Second < pair.First, $"{pair.Second} after {pair.First}"));
        return left[^1];
    }

    [ModelFact]
    public void Chords_BasicPitchFindsTheNotes_AndTheSpectrumMethodChecksThem()
    {
        var steps = new List<AudioStep>();

        AudioJobResult result = new AudioAddonJob().Transcribe(MakeChord(ShortSeconds), AudioKind.Chords, new RecordingProgress(steps), CancellationToken.None);

        AssertStepsInOrder(steps, [AudioStepNames.Reading, AudioStepNames.Beats, AudioStepNames.Notes, AudioStepNames.CrossCheck]);
        Assert.All(steps.Where(step => !step.Done && step.Result.Contains("windows")), line => Assert.Equal(AudioStepNames.Notes, line.Name));
        Assert.Contains(steps, step => step.Done && step.Name == AudioStepNames.Notes && step.Result.EndsWith(" so far", StringComparison.Ordinal));
        Assert.Subset(result.Notes.Select(note => note.Pitch).ToHashSet(), new HashSet<int> { 60, 64, 67 }); // the three notes are all there
        Assert.All(result.Notes, note => Assert.True(note.EndSeconds > note.StartSeconds));
        // The chord is grouped: the three tones were struck together, so each start is shared by all the notes that began there.
        Assert.All(result.Notes.GroupBy(note => note.StartSeconds), start => Assert.True(start.Count() >= 3));
    }

    [ModelFact]
    public void Piano_RunsLikeChords()
    {
        var steps = new List<AudioStep>();

        AudioJobResult result = new AudioAddonJob().Transcribe(MakeChord(ShortSeconds), AudioKind.Piano, new RecordingProgress(steps), CancellationToken.None);

        AssertStepsInOrder(steps, [AudioStepNames.Reading, AudioStepNames.Beats, AudioStepNames.Notes, AudioStepNames.CrossCheck]);
        Assert.NotEmpty(result.Notes);
    }

    [ModelFact]
    public void SilentChordFile_SaysNoNotesWereFound()
    {
        string path = WriteWav(new float[(int)(ShortSeconds * FileRate)], FileRate);

        var error = Assert.Throws<InvalidDataException>(() =>
            new AudioAddonJob().Transcribe(path, AudioKind.Chords, new RecordingProgress([]), CancellationToken.None));

        Assert.Equal(AudioFailures.NoNotes, error.Message);
    }

    [ModelFact]
    [Trait("Category", "Budget")]
    public void Stop_BetweenWindows_EndsWithinTwoSeconds_AndLeavesNothing()
    {
        string path = MakeChord(MidSeconds);
        string[] filesBefore = Directory.GetFileSystemEntries(folder);
        using var cancellation = new CancellationTokenSource();
        long cancelledAt = 0;
        int windowLines = 0;
        var progress = new RecordingProgress([], step =>
        {
            if (!step.Done && step.Result.Contains("windows") && Interlocked.Increment(ref windowLines) == 1)
            {
                Interlocked.Exchange(ref cancelledAt, Stopwatch.GetTimestamp());
                cancellation.Cancel();
            }
        });

        Assert.Throws<OperationCanceledException>(() => new AudioAddonJob().Transcribe(path, AudioKind.Chords, progress, cancellation.Token));
        TimeSpan latency = Stopwatch.GetElapsedTime(Interlocked.Read(ref cancelledAt));

        output.WriteLine($"Stop between windows: ended {latency.TotalMilliseconds:F0} ms after the cancel.");
        Assert.Equal(1, windowLines); // no second window was started
        Assert.True(latency < LimitFor(TimeSpan.FromSeconds(2)), $"Stop took {latency.TotalSeconds:F2} s.");
        Assert.Equal(filesBefore.Order(), Directory.GetFileSystemEntries(folder).Order());
    }

    [ModelFact]
    public void ModelThatFailsWhileRunning_GivesTheUnexpectedSentence_AndTheStageOneMethodsAreNotRunInItsPlace()
    {
        // The beat model under Basic Pitch's seat starts fine and then refuses Basic Pitch's input: an error halfway through the run.
        static OnnxModel WrongModel() => OnnxModel.Open(Path.Combine(OnnxModel.ModelsFolder, ModelFiles.BeatThisName), ModelFiles.BeatThisSha256);
        var steps = new List<AudioStep>();

        var error = Assert.Throws<InvalidDataException>(() =>
            new AudioAddonJob(WrongModel).Transcribe(MakeTones(ShortSeconds, FileRate), AudioKind.Guitar, new RecordingProgress(steps), CancellationToken.None));

        Assert.Equal(AudioFailures.Unexpected, error.Message);
        Assert.DoesNotContain(steps, step => step.Done && step.Name == AudioStepNames.CrossCheck); // no result came out of the failed step
    }

    [Fact]
    public void MissingModelFile_SaysDownloadTheAddOnAgain_NotTheUnexpectedSentence()
    {
        static OnnxModel Missing() => OnnxModel.Open(Path.Combine(Path.GetTempPath(), "claude", "no-such-model", ModelFiles.BasicPitchName), ModelFiles.BasicPitchSha256);

        var error = Assert.Throws<InvalidDataException>(() =>
            new AudioAddonJob(Missing).Transcribe(MakeTones(ShortSeconds, FileRate), AudioKind.Guitar, new RecordingProgress([]), CancellationToken.None));

        Assert.Equal("Download the add-on again: models/basic_pitch_nmp.onnx is missing.", error.Message);
    }

    [Fact]
    public void Drums_NeverOpenTheNoteModel()
    {
        static OnnxModel MustNotOpen() => throw new InvalidOperationException("The drum job must not open Basic Pitch.");

        AudioJobResult result = new AudioAddonJob(MustNotOpen).Transcribe(MakeClicks(ShortSeconds), AudioKind.Drums, new RecordingProgress([]), CancellationToken.None);

        Assert.NotEmpty(result.Notes);
    }

    [Fact]
    public void OddSampleRate_ResamplesCorrectlyWithABoundedTable()
    {
        float[] input = Sine(1000, OddRate, OddRateSeconds);

        long before = GC.GetAllocatedBytesForCurrentThread();
        float[] output = Resampler.Resample(input, OddRate, AudioFile.SampleRate);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        float[] expected = Sine(1000, AudioFile.SampleRate, OddRateSeconds);
        Assert.Equal((int)((long)input.Length * AudioFile.SampleRate / OddRate), output.Length);
        int edge = AudioFile.SampleRate / 10;
        for (int index = edge; index < output.Length - edge; index++)
        {
            Assert.InRange(Math.Abs(output[index] - expected[index]), 0, MaxSampleError);
        }

        Assert.InRange(allocated, 0, MaxOddRateTableBytes);
    }

    // Cancels when the step starts plus the delay (at once when the delay is zero), then measures how long the job takes to end.
    private void AssertStopsQuickly(string path, AudioKind kind, string stopAtStep, TimeSpan delay)
    {
        string[] filesBefore = Directory.GetFileSystemEntries(folder);
        using var cancellation = new CancellationTokenSource();
        long cancelledAt = 0;

        // The time is written before the stop, on the thread that stops: the job may end before a token callback on another thread has run.
        void StopNow()
        {
            Interlocked.Exchange(ref cancelledAt, Stopwatch.GetTimestamp());
            cancellation.Cancel();
        }

        var progress = new RecordingProgress([], step =>
        {
            if (step.Name != stopAtStep || step.Done)
            {
                return;
            }

            if (delay == TimeSpan.Zero)
            {
                StopNow();
            }
            else
            {
                _ = Task.Delay(delay).ContinueWith(_ => StopNow(), TaskScheduler.Default);
            }
        });

        Assert.Throws<OperationCanceledException>(() => new AudioAddonJob().Transcribe(path, kind, progress, cancellation.Token));
        TimeSpan latency = Stopwatch.GetElapsedTime(Interlocked.Read(ref cancelledAt));

        output.WriteLine($"Stop in '{stopAtStep}': ended {latency.TotalMilliseconds:F0} ms after the cancel.");
        Assert.NotEqual(0, cancelledAt); // the job was still running when the stop came
        Assert.True(latency < LimitFor(StopLimit), $"Stop took {latency.TotalSeconds:F2} s in step '{stopAtStep}'.");
        Assert.Equal(filesBefore.Order(), Directory.GetFileSystemEntries(folder).Order());
    }

    private static void AssertStepsInOrder(List<AudioStep> allSteps, string[] expectedNames)
    {
        // Basic Pitch's "windows done" lines come while a step runs; the start and the end of each step are what is checked here.
        List<AudioStep> steps = allSteps.Where(step => step.Done || step.Result == string.Empty).ToList();
        Assert.Equal(expectedNames, steps.Where(step => step.Done).Select(step => step.Name));
        Assert.Equal(expectedNames.Length * 2, steps.Count);
        for (int index = 0; index < steps.Count; index += 2)
        {
            Assert.False(steps[index].Done);
            Assert.True(steps[index + 1].Done);
            Assert.Equal(steps[index].Name, steps[index + 1].Name);
            Assert.NotNull(steps[index].TimeLeft);
            Assert.NotEqual(string.Empty, steps[index + 1].Result);
            Assert.True(steps[index + 1].Elapsed >= TimeSpan.Zero);
        }

        Assert.Equal(TimeSpan.Zero, steps[^1].TimeLeft);
    }

    [Fact]
    public void TheResult_CarriesTheSampleRateOfTheFile()
    {
        AudioJobResult result = new AudioAddonJob().Transcribe(MakeClicks(ShortSeconds), AudioKind.Drums, new RecordingProgress([]), CancellationToken.None);
        AudioJobResult lowRate = new AudioAddonJob().Transcribe(MakeTones(ShortSeconds, 8000), AudioKind.Drums, new RecordingProgress([]), CancellationToken.None);

        Assert.Equal(FileRate, result.SourceSampleRate);
        Assert.Equal(8000, lowRate.SourceSampleRate);
    }

    [Fact]
    public void ASoftMainsHumInThePauses_BecomesNoNote_AndTheTuningStaysStandard()
    {
        int[] line = [45, 50, 55, 59, 64, 57, 52, 45];
        float[] music = Line(line.Select(pitch => (pitch, -12.0)));
        double humPeak = Math.Pow(10, -50 / 20.0) * Math.Sqrt(2);
        float[] samples = [.. music.Select((sample, index) => sample + (float)(humPeak * Math.Sin(2 * Math.PI * 50 * index / FileRate)))];

        AudioJobResult result = new AudioAddonJob().Transcribe(WriteWav(samples, FileRate), AudioKind.Guitar, new RecordingProgress([]), CancellationToken.None);

        Assert.All(result.Notes, note => Assert.Contains(note.Pitch, line));
        var tuning = AudioSongBuilder.Build(result, AudioKind.Guitar).Score.Tracks[0].Staves[0].Tuning;
        Assert.Equal([64, 59, 55, 50, 45, 40], tuning.Select(pitch => (int)pitch));
    }

    [Theory]
    [InlineData(-12)]
    [InlineData(-36)]
    public void ALowNoteOfAGuitarTunedDown_Stays_AlsoWhenPlayedSoftly(double lowNoteDecibels)
    {
        (int, double)[] line = [(45, -12), (33, lowNoteDecibels), (50, -12), (38, lowNoteDecibels), (55, -12)];

        AudioJobResult result = new AudioAddonJob().Transcribe(WriteWav(Line(line), FileRate), AudioKind.Guitar, new RecordingProgress([]), CancellationToken.None);

        Assert.Contains(result.Notes, note => note.Pitch == 33);
        Assert.Contains(result.Notes, note => note.Pitch == 38);
    }

    [Fact]
    public void TheLowBOfAFiveStringBass_IsFoundAtItsOwnPitch()
    {
        float[] silence = new float[FileRate / 2];
        float[] lowB = Sine(30.87, FileRate, 1);
        string path = WriteWav([.. silence, .. lowB, .. silence, .. lowB, .. silence], FileRate);

        AudioJobResult result = new AudioAddonJob().Transcribe(path, AudioKind.Bass, new RecordingProgress([]), CancellationToken.None);

        Assert.Equal([23, 23], result.Notes.Select(note => note.Pitch));
    }

    [Fact]
    public void LowNotesOfABass_AreFoundAtTheirPitch_AndSomeAreSure()
    {
        int[] line = [23, 28, 26, 31, 29, 33];

        AudioJobResult result = new AudioAddonJob().Transcribe(WriteWav(Line(line.Select(pitch => (pitch, -12.0))), FileRate), AudioKind.Bass, new RecordingProgress([]), CancellationToken.None);

        Assert.Equal(line, result.Notes.Select(note => note.Pitch));
        Assert.Contains(result.Notes, note => note.Sure);
    }

    // Plucked notes (a tone with two overtones that dies away) one after the other, each at its loudness in decibels, then a pause.
    private static float[] Line(IEnumerable<(int Midi, double Decibels)> notes)
    {
        const double pluckSeconds = 0.4;
        const double pauseSeconds = 2;
        var samples = new List<float>();
        foreach (var (midi, decibels) in notes)
        {
            double peak = Math.Pow(10, decibels / 20) * Math.Sqrt(2);
            double hertz = PitchRange.MidiToHertz(midi);
            samples.AddRange(Enumerable.Range(0, (int)(pluckSeconds * FileRate)).Select(index =>
            {
                double phase = 2 * Math.PI * hertz * index / FileRate;
                double wave = Math.Sin(phase) + (0.5 * Math.Sin(2 * phase)) + (0.25 * Math.Sin(3 * phase));
                return (float)(peak * wave * Math.Exp(-index / (pluckSeconds * FileRate)));
            }));
        }

        samples.AddRange(new float[(int)(pauseSeconds * FileRate)]);
        return [.. samples];
    }

    // A sequence of notes of a steady pitch each, rising and falling, written as a mono WAV file.
    private string MakeTones(double seconds, int rate)
    {
        float[] samples = new float[(int)(seconds * rate)];
        int perNote = (int)(NoteSeconds * rate);
        for (int index = 0; index < samples.Length; index++)
        {
            double hertz = 110 * Math.Pow(2, (index / perNote % 12) / 12.0);
            samples[index] = (float)(Amplitude * Math.Sin(2 * Math.PI * hertz * index / rate));
        }

        return WriteWav(samples, rate);
    }

    // A C major triad (C4, E4, G4) from half a second in, as a mono WAV file.
    private string MakeChord(double seconds)
    {
        const double leadSeconds = 0.5;
        int[] pitches = [60, 64, 67];
        float[] samples = new float[(int)(seconds * FileRate)];
        for (int index = (int)(leadSeconds * FileRate); index < samples.Length; index++)
        {
            double sum = pitches.Sum(pitch => Math.Sin(2 * Math.PI * 440 * Math.Pow(2, (pitch - 69) / 12.0) * index / FileRate));
            samples[index] = (float)(Amplitude * sum / pitches.Length);
        }

        return WriteWav(samples, FileRate);
    }

    // Short bursts of noise at a steady beat, as stand-in drum hits.
    private string MakeClicks(double seconds)
    {
        float[] samples = new float[(int)(seconds * FileRate)];
        int perHit = (int)(HitSeconds * FileRate);
        var random = new Random(1);
        for (int index = 0; index < samples.Length; index++)
        {
            int into = index % perHit;
            double fade = Math.Exp(-into / (0.01 * FileRate));
            samples[index] = (float)(Amplitude * fade * ((random.NextDouble() * 2) - 1));
        }

        return WriteWav(samples, FileRate);
    }

    private string WriteWav(float[] samples, int rate)
    {
        string path = Path.Combine(folder, $"sound-{Guid.NewGuid():N}.wav");
        using var writer = new WaveFileWriter(path, new WaveFormat(rate, 16, 1));
        writer.WriteSamples(samples, 0, samples.Length);
        return path;
    }

    private static float[] Sine(double hertz, int rate, double seconds)
    {
        float[] samples = new float[(int)(seconds * rate)];
        for (int index = 0; index < samples.Length; index++)
        {
            samples[index] = (float)(Amplitude * Math.Sin(2 * Math.PI * hertz * index / rate));
        }

        return samples;
    }

    // Progress<T> posts to another thread; this one records at once, in order.
    private sealed class RecordingProgress(List<AudioStep> steps, Action<AudioStep>? onStep = null) : IProgress<AudioStep>
    {
        public void Report(AudioStep value)
        {
            steps.Add(value);
            onStep?.Invoke(value);
        }
    }

    [ModelFact]
    public void AnUnexpectedError_KeepsItsCauseInside()
    {
        static OnnxModel Breaks() => throw new InvalidOperationException("the cause");

        var error = Assert.Throws<InvalidDataException>(() =>
            new AudioAddonJob(Breaks).Transcribe(MakeTones(ShortSeconds, FileRate), AudioKind.Guitar, new RecordingProgress([]), CancellationToken.None));

        Assert.Equal(AudioFailures.Unexpected, error.Message);
        Assert.Equal("the cause", Assert.IsType<InvalidOperationException>(error.InnerException).Message);
    }

    [ModelFact]
    public void RunningOutOfMemory_KeepsItsCauseInside()
    {
        static OnnxModel Breaks() => throw Activator.CreateInstance<OutOfMemoryException>();

        var error = Assert.Throws<InvalidDataException>(() =>
            new AudioAddonJob(Breaks).Transcribe(MakeTones(ShortSeconds, FileRate), AudioKind.Guitar, new RecordingProgress([]), CancellationToken.None));

        Assert.Equal(AudioFailures.OutOfMemory, error.Message);
        Assert.IsType<OutOfMemoryException>(error.InnerException);
    }

    [Fact]
    public void ThePage_WritesAProblemLog_ForTheUnexpectedSentenceOnly()
    {
        string code = Editing.AppSource.File("ViewModels", "AudioViewModel.Job.cs").ReplaceLineEndings("\n");

        // A planned refusal (too long, damaged) has another sentence, so it writes none.
        Assert.Matches(@"if \(error\.Message == AudioFailures\.Unexpected\)\s*\{\s*CrashLog\.Write\(error, ""Audio job""\);\s*\}", code);
    }
}
