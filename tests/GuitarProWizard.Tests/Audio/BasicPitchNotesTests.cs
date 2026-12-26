using GuitarProWizard.AudioAddon;
using GuitarProWizard.Core.Audio;

namespace GuitarProWizard.Tests.Audio;

/// <summary>SS-AU2-BP-NOTES: Basic Pitch's note creation ported to C#, on hand-made model output and on a few known sounds through the model.</summary>
public sealed class BasicPitchNotesTests
{
    private const int Bins = BasicPitchInput.NoteBins;
    private const int A4Bin = 69 - BasicPitchInput.LowestMidi;
    private const int Rate = BasicPitchInput.ModelSampleRate;
    private const double FrameSeconds = (double)BasicPitchInput.FrameSamples / Rate;

    // Model output with the given notes: each (bin, first frame, end frame, strength, start likelihood) holds the strength for its frames.
    private static BasicPitchFrames Frames(int frameCount, params (int Bin, int From, int To, float Strength, float Onset)[] parts)
    {
        float[] notes = new float[frameCount * Bins];
        float[] onsets = new float[frameCount * Bins];
        foreach ((int bin, int from, int to, float strength, float onset) in parts)
        {
            for (int frame = from; frame < to; frame++)
            {
                notes[(frame * Bins) + bin] = strength;
            }

            onsets[(from * Bins) + bin] = onset;
        }

        return new BasicPitchFrames(notes, onsets, frameCount);
    }

    [Fact]
    public void Defaults_AreBasicPitchsOwn_WithTheResearchsShortestNote()
    {
        Assert.Equal(0.5f, BasicPitchNotes.OnsetThreshold);
        Assert.Equal(0.3f, BasicPitchNotes.FrameThreshold);
        Assert.Equal(11, BasicPitchNotes.EnergyTolerance);
        Assert.Equal(5, BasicPitchNotes.MinNoteFrames); // 58 ms at 86 frames a second; Basic Pitch's own 127.7 ms would be 11
    }

    [Fact]
    public void ClearStart_GivesItsKnownNote_WithPitchTimesAndVelocity()
    {
        BasicPitchNote note = Assert.Single(BasicPitchNotes.Create(Frames(120, (A4Bin, 20, 60, 0.8f, 0.9f))));

        Assert.Equal(69, note.Pitch);
        Assert.Equal(20 * FrameSeconds, note.StartSeconds, precision: 9);
        Assert.Equal(60 * FrameSeconds, note.EndSeconds, precision: 9);
        Assert.Equal(0.8, note.Amplitude, precision: 5);
        Assert.Equal(102, note.Velocity); // 127 * 0.8, rounded
    }

    [Fact]
    public void LoudAndSoftNotes_GetDifferentVelocities()
    {
        BasicPitchFrames frames = Frames(200, (A4Bin, 20, 60, 0.9f, 0.9f), (A4Bin + 2, 100, 140, 0.4f, 0.9f));

        IReadOnlyList<BasicPitchNote> notes = BasicPitchNotes.Create(frames);

        Assert.Equal([114, 51], notes.Select(note => note.Velocity));
        Assert.All(notes, note => Assert.InRange(note.Velocity, 1, 127));
    }

    [Fact]
    public void NoteShorterThanTheShortest_IsLeftOut()
    {
        // 5 frames long is the shortest that is not kept: Basic Pitch drops a note of at most MinNoteFrames frames.
        Assert.Empty(BasicPitchNotes.Create(Frames(100, (A4Bin, 20, 25, 0.8f, 0.9f))));
        Assert.Single(BasicPitchNotes.Create(Frames(100, (A4Bin, 20, 26, 0.8f, 0.9f))));
    }

    [Fact]
    public void WeakStart_IsNotANote_UntilTheMelodiaTrickFindsTheStrength()
    {
        // The start (0.4) is under the 0.5 threshold, but the strength (0.6) is clearly there: the melodia trick makes the note.
        BasicPitchNote note = Assert.Single(BasicPitchNotes.Create(Frames(120, (A4Bin, 10, 40, 0.6f, 0.4f))));

        Assert.Equal(69, note.Pitch);
        Assert.Equal(10 * FrameSeconds, note.StartSeconds, precision: 9);
        Assert.Equal(39 * FrameSeconds, note.EndSeconds, precision: 9); // Basic Pitch's melodia notes end one frame before the first quiet one
    }

    [Fact]
    public void WeakStrength_UnderTheFrameThreshold_IsNoNote()
    {
        Assert.Empty(BasicPitchNotes.Create(Frames(120, (A4Bin, 10, 40, 0.25f, 0.4f))));
    }

    [Fact]
    public void StrengthLeakedIntoTheNextNote_IsNotANoteOfItsOwn()
    {
        BasicPitchFrames frames = Frames(120, (A4Bin, 20, 60, 0.8f, 0.9f), (A4Bin + 1, 20, 60, 0.35f, 0.2f));

        BasicPitchNote note = Assert.Single(BasicPitchNotes.Create(frames));

        Assert.Equal(69, note.Pitch);
    }

    // A note of strength 0.4 with a dip to 0.25 (under the 0.3 threshold) from frame 60 for the given number of frames, then 0.4 again to frame 120.
    // The strength stays low so that the rise after the dip is too small to be a new start.
    private static BasicPitchFrames NoteWithDip(int dipFrames)
    {
        BasicPitchFrames frames = Frames(200, (A4Bin, 20, 120, 0.4f, 0.9f));
        for (int frame = 60; frame < 60 + dipFrames; frame++)
        {
            frames.Notes[(frame * Bins) + A4Bin] = 0.25f;
        }

        return frames;
    }

    [Fact]
    public void ShortDipInsideANote_DoesNotEndIt()
    {
        // 5 frames under the threshold is less than the 11 frames of tolerance.
        BasicPitchNote note = Assert.Single(BasicPitchNotes.Create(NoteWithDip(5)));

        Assert.Equal(120 * FrameSeconds, note.EndSeconds, precision: 9);
    }

    [Fact]
    public void LongDipInsideANote_EndsIt_AtTheFirstQuietFrame()
    {
        IReadOnlyList<BasicPitchNote> notes = BasicPitchNotes.Create(NoteWithDip(20));

        Assert.Equal(60 * FrameSeconds, notes[0].EndSeconds, precision: 9);
    }

    [Fact]
    public void Silence_GivesNoNotes()
    {
        Assert.Empty(BasicPitchNotes.Create(Frames(300)));
        Assert.Empty(BasicPitchNotes.Create(new BasicPitchFrames([], [], 0)));
    }

    [Fact]
    public void NotesAreByStartTime_ThenPitch()
    {
        BasicPitchFrames frames = Frames(200, (A4Bin + 3, 100, 140, 0.8f, 0.9f), (A4Bin, 20, 60, 0.8f, 0.9f), (A4Bin - 5, 100, 140, 0.8f, 0.9f));

        IReadOnlyList<BasicPitchNote> notes = BasicPitchNotes.Create(frames);

        Assert.Equal([69, 64, 72], notes.Select(note => note.Pitch));
    }

    [Fact]
    public void BasicPitchAlone_IsAlwaysUnsure_AndBendsAreNotUsed()
    {
        IReadOnlyList<BasicPitchNote> notes = BasicPitchNotes.Create(Frames(120, (A4Bin, 20, 60, 0.8f, 0.9f)));

        FoundNote found = Assert.Single(BasicPitchNotes.ToFoundNotes(notes));

        Assert.False(found.Sure);
        Assert.False(found.AfterBend);
        Assert.Equal(69, found.Pitch);
        Assert.Equal(69, found.HeardAsPitch);
        Assert.Equal(notes[0].StartSeconds, found.StartSeconds);
    }

    [Fact]
    public void NoNotesSentence_IsOnePlainSentence()
    {
        Assert.Equal("No notes were found in this sound file. Try another file.", AudioFailures.NoNotes);
    }

    [Fact]
    public void ToFoundNotes_KeepsTheLoudnessOfEachNote()
    {
        BasicPitchNote[] notes = [new(60, 0, 1, Amplitude: 0.8, Velocity: 102), new(64, 0, 1, Amplitude: 0.4, Velocity: 51)];

        Assert.Equal([102, 51], BasicPitchNotes.ToFoundNotes(notes).Select(note => note.Velocity));
    }

    [ModelFact]
    public void TinySound_GivesItsKnownNotes_ThroughTheModel()
    {
        using OnnxModel model = OnnxModel.Open(Path.Combine(OnnxModel.ModelsFolder, ModelFiles.BasicPitchName), ModelFiles.BasicPitchSha256);
        int[] pitches = [60, 64, 67];
        const double toneSeconds = 0.6;
        const double leadSeconds = 0.3;
        float[] tones = [.. pitches.SelectMany(pitch => Enumerable.Range(0, (int)(toneSeconds * Rate)).Select(index =>
            (float)(0.5 * Math.Sin(2 * Math.PI * 440 * Math.Pow(2, (pitch - 69) / 12.0) * index / Rate))))];
        float[] samples = [.. new float[(int)(leadSeconds * Rate)], .. tones, .. new float[Rate / 2]];

        IReadOnlyList<BasicPitchNote> notes = BasicPitchNotes.Create(BasicPitchInput.Run(model, new AudioSamples(samples, Rate)));

        Assert.Equal(pitches, notes.Select(note => note.Pitch));
        for (int index = 0; index < pitches.Length; index++)
        {
            Assert.InRange(notes[index].StartSeconds, leadSeconds + (index * toneSeconds) - 0.03, leadSeconds + (index * toneSeconds) + 0.03);
        }
    }

    [ModelFact]
    public void SilentSound_GivesNoNotes_ThroughTheModel()
    {
        using OnnxModel model = OnnxModel.Open(Path.Combine(OnnxModel.ModelsFolder, ModelFiles.BasicPitchName), ModelFiles.BasicPitchSha256);

        BasicPitchFrames frames = BasicPitchInput.Run(model, new AudioSamples(new float[4 * Rate], Rate));

        Assert.Empty(BasicPitchNotes.Create(frames));
    }
}
