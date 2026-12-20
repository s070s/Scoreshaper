using GuitarProWizard.AudioAddon;

namespace GuitarProWizard.Tests.Audio;

/// <summary>SS-AU2-BP-INPUT: the model's windows of 2 seconds with about 1 second of overlap, joined into one picture of the sound.</summary>
public sealed class BasicPitchInputTests
{
    private const int Rate = BasicPitchInput.ModelSampleRate;
    private const double Amplitude = 0.5;
    private const double ToneSeconds = 0.8;
    private const double GapSeconds = 0.2;
    private const int FirstPitch = 60;
    private const int ToneCount = 12;
    private const double ShiftSeconds = 0.5;
    private const double StartToleranceSeconds = 0.03;
    private const double CountToleranceShare = 0.01;

    private static BasicPitchNote[] NotesOf(OnnxModel model, float[] samples, int rate = Rate) =>
        [.. BasicPitchNotes.Create(BasicPitchInput.Run(model, new AudioSamples(samples, rate)))];

    private static OnnxModel OpenModel() => OnnxModel.Open(Path.Combine(OnnxModel.ModelsFolder, ModelFiles.BasicPitchName), ModelFiles.BasicPitchSha256);

    private static float[] Tone(int pitch, double seconds)
    {
        double hertz = 440 * Math.Pow(2, (pitch - 69) / 12.0);
        float[] samples = new float[(int)(seconds * Rate)];
        for (int index = 0; index < samples.Length; index++)
        {
            samples[index] = (float)(Amplitude * Math.Sin(2 * Math.PI * hertz * index / Rate));
        }

        return samples;
    }

    private static float[] Silence(double seconds) => new float[(int)(seconds * Rate)];

    // Twelve tones one after the other (C4 up to B4), each 0.8 s with 0.2 s of silence, so every window join falls in some tone or gap.
    private static float[] Melody() =>
        [.. Enumerable.Range(0, ToneCount).SelectMany(step => Tone(FirstPitch + step, ToneSeconds).Concat(Silence(GapSeconds)))];

    [Theory]
    [InlineData(1, 1)]
    [InlineData(255, 1)]
    [InlineData(BasicPitchInput.KeptFrames * BasicPitchInput.FrameSamples, 1)]
    [InlineData((BasicPitchInput.KeptFrames * BasicPitchInput.FrameSamples) + BasicPitchInput.FrameSamples, 2)]
    [InlineData(5 * 60 * Rate, 304)]
    public void WindowCount_IsOneWindowPerKeptStretch(int sampleCount, int expectedWindows)
    {
        Assert.Equal(expectedWindows, BasicPitchInput.WindowCount(sampleCount));
    }

    [Fact]
    public void Windows_OverlapByAboutOneSecond_AndFitTheModelInput()
    {
        Assert.Equal(1.0, BasicPitchInput.OverlapSeconds, precision: 2);
        Assert.Equal(BasicPitchInput.WindowFrames, (2 * BasicPitchInput.EdgeFrames) + BasicPitchInput.KeptFrames + 1);
        Assert.Equal(43844, BasicPitchInput.WindowSamples);
    }

    [ModelFact]
    public void Run_GivesOneRowPerFrame_ForEveryWindowAndReportsProgress()
    {
        using OnnxModel model = OpenModel();
        float[] samples = Silence(3.5);
        var progress = new List<(int Done, int All)>();

        BasicPitchFrames frames = BasicPitchInput.Run(model, new AudioSamples(samples, Rate), (done, all) => progress.Add((done, all)));

        Assert.Equal(samples.Length / BasicPitchInput.FrameSamples, frames.FrameCount);
        Assert.Equal(frames.FrameCount * BasicPitchInput.NoteBins, frames.Notes.Length);
        Assert.Equal(frames.Notes.Length, frames.Onsets.Length);
        Assert.Equal(BasicPitchInput.WindowCount(samples.Length), progress.Count);
        Assert.Equal(Enumerable.Range(1, progress.Count), progress.Select(step => step.Done));
        Assert.All(progress, step => Assert.Equal(progress.Count, step.All));
    }

    [ModelFact]
    public void ANoteAcrossSeveralJoins_IsOneNote()
    {
        using OnnxModel model = OpenModel();
        const double startSeconds = 0.3;
        const double toneSeconds = 3.5; // crosses the joins at about 1.0, 2.0 and 3.0 s
        float[] samples = [.. Silence(startSeconds), .. Tone(69, toneSeconds), .. Silence(1)];

        BasicPitchNote[] notes = NotesOf(model, samples);

        BasicPitchNote note = Assert.Single(notes, found => found.Pitch == 69);
        Assert.InRange(note.StartSeconds, startSeconds - StartToleranceSeconds, startSeconds + StartToleranceSeconds);
        Assert.InRange(note.EndSeconds, startSeconds + toneSeconds - 0.15, startSeconds + toneSeconds + 0.15);
    }

    [ModelFact]
    public void LongSound_SplitAtOtherPlaces_GivesTheSameNotes()
    {
        using OnnxModel model = OpenModel();
        float[] melody = Melody();

        BasicPitchNote[] plain = NotesOf(model, melody);
        BasicPitchNote[] shifted = NotesOf(model, [.. Silence(ShiftSeconds), .. melody]); // every join lands elsewhere in the melody

        Assert.Equal(Enumerable.Range(FirstPitch, ToneCount), plain.Select(note => note.Pitch));
        Assert.InRange(Math.Abs(plain.Length - shifted.Length), 0, plain.Length * CountToleranceShare);
        Assert.Equal(plain.Select(note => note.Pitch), shifted.Select(note => note.Pitch));
        for (int index = 0; index < plain.Length; index++)
        {
            Assert.InRange(Math.Abs(plain[index].StartSeconds + ShiftSeconds - shifted[index].StartSeconds), 0, StartToleranceSeconds);
        }
    }

    [ModelFact]
    public void ShortSound_InOneWindow_GivesTheSameNotesAsTheStartOfALongOne()
    {
        using OnnxModel model = OpenModel();
        float[] melody = Melody();
        int oneWindowSamples = BasicPitchInput.KeptFrames * BasicPitchInput.FrameSamples; // 0.98 s: one window

        BasicPitchNote[] oneWindow = NotesOf(model, melody[..oneWindowSamples]);
        BasicPitchNote[] inLongSound = NotesOf(model, melody).Where(note => note.StartSeconds < 0.7).ToArray();

        Assert.Equal(1, BasicPitchInput.WindowCount(oneWindowSamples));
        BasicPitchNote first = Assert.Single(oneWindow);
        BasicPitchNote reference = Assert.Single(inLongSound);
        Assert.Equal(reference.Pitch, first.Pitch);
        Assert.InRange(Math.Abs(first.StartSeconds - reference.StartSeconds), 0, StartToleranceSeconds);
    }

    [ModelFact]
    public void OtherSampleRate_IsResampledToTheModelRate()
    {
        using OnnxModel model = OpenModel();
        const int highRate = 44100;
        float[] samples = new float[(int)(2 * highRate)];
        for (int index = 0; index < samples.Length; index++)
        {
            samples[index] = (float)(Amplitude * Math.Sin(2 * Math.PI * 440 * index / highRate));
        }

        BasicPitchNote[] notes = NotesOf(model, samples, highRate);

        Assert.Contains(notes, note => note.Pitch == 69);
    }

    [ModelFact]
    public void Stop_BetweenWindows_EndsTheRunAtOnce()
    {
        using OnnxModel model = OpenModel();
        using var cancellation = new CancellationTokenSource();
        int windowsRun = 0;

        Assert.Throws<OperationCanceledException>(() => BasicPitchInput.Run(
            model,
            new AudioSamples(Silence(30), Rate),
            (done, all) =>
            {
                windowsRun = done;
                cancellation.Cancel();
            },
            cancellation.Token));

        Assert.Equal(1, windowsRun); // no second window was started
    }
}
