using GuitarProWizard.AudioAddon;
using GuitarProWizard.Core.Audio;

namespace GuitarProWizard.Tests.Audio;

/// <summary>SS-AU-SPECTRUM: the constant-Q transform and the spectrum note finder, on tones made in code.</summary>
public sealed class SpectrumNotesTests
{
    private const int SampleRate = AudioFile.SampleRate;
    private const double Amplitude = 0.5;
    private const double ToneSeconds = 0.5;
    private const double FadeSeconds = 0.03; // a soft start and end, so no click of its own is mistaken for a note start
    private const double GapSeconds = 0.3;
    private const double StartToleranceSeconds = 0.06;
    private const double LowNoteSeconds = 0.7;
    private const double LowGapSeconds = 0.5; // a low note is measured over up to 0.6 s
    private const double PluckDecaySeconds = 0.4;

    private static float[] Tone(int midi, double seconds)
    {
        float[] samples = new float[(int)(seconds * SampleRate)];
        double hertz = PitchRange.MidiToHertz(midi);
        for (int index = 0; index < samples.Length; index++)
        {
            double fade = Math.Min(1, Math.Min(index, samples.Length - index) / (FadeSeconds * SampleRate));
            samples[index] = (float)(fade * Amplitude * Math.Sin(2 * Math.PI * hertz * index / SampleRate));
        }

        return samples;
    }

    private static float[] Silence(double seconds) => new float[(int)(seconds * SampleRate)];

    [Theory]
    [InlineData(40)]
    [InlineData(57)]
    [InlineData(69)]
    [InlineData(88)]
    public void Cqt_SineTonePeaksInItsOwnBin(int midi)
    {
        double[][] magnitudes = Cqt.Magnitudes(Tone(midi, 1.0), SampleRate, SpectrumNotes.HopLength, PitchRange.MidiToHertz(SpectrumNotes.LowestMidi), SpectrumNotes.BinCount, SpectrumNotes.BinsPerOctave);

        int middleFrame = magnitudes[0].Length / 2;
        int loudestBin = Enumerable.Range(0, magnitudes.Length).MaxBy(bin => magnitudes[bin][middleFrame]);
        Assert.Equal(midi - SpectrumNotes.LowestMidi, loudestBin);
    }

    [Fact]
    public void Transcribe_ThreeTonesGiveThreeNotesWithTheirPitches()
    {
        int[] pitches = [60, 67, 74];
        float[] samples = [.. Silence(GapSeconds), .. pitches.SelectMany(pitch => Tone(pitch, ToneSeconds).Concat(Silence(GapSeconds)))];

        IReadOnlyList<FoundNote> notes = SpectrumNotes.Transcribe(samples, SampleRate);

        Assert.Equal(pitches, notes.Select(note => note.Pitch));
        for (int index = 0; index < pitches.Length; index++)
        {
            double expectedStart = GapSeconds + (index * (ToneSeconds + GapSeconds));
            Assert.InRange(notes[index].StartSeconds, expectedStart - StartToleranceSeconds, expectedStart + StartToleranceSeconds);
        }
    }

    [Fact]
    public void Transcribe_SilenceGivesNoNotes()
    {
        Assert.Empty(SpectrumNotes.Transcribe(Silence(2.0), SampleRate));
    }

    // A plucked string: it starts at once and dies away.
    private static float[] Pluck(int midi, double seconds) =>
        [.. Tone(midi, seconds).Select((sample, index) => sample * (float)Math.Exp(-index / (PluckDecaySeconds * SampleRate)))];

    [Fact]
    public void Transcribe_PluckedLowNotesBetweenSilencesAreFoundAtTheirPitch()
    {
        int[] pitches = [28, 29, 31, 33, 35];
        float[] samples = [.. Silence(LowGapSeconds), .. pitches.SelectMany(pitch => Pluck(pitch, LowNoteSeconds).Concat(Silence(LowGapSeconds)))];

        IReadOnlyList<FoundNote> notes = SpectrumNotes.Transcribe(samples, SampleRate);

        Assert.Equal(pitches, notes.Select(note => note.Pitch));
    }

    [Theory]
    [InlineData(28, 47)]
    [InlineData(33, 47)]
    public void Transcribe_AHeldLowNoteIsNotFoundAgainWhenAnotherNoteStarts(int heldPitch, int otherPitch)
    {
        IReadOnlyList<FoundNote> notes = SpectrumNotes.Transcribe(HeldNoteWithAnother(heldPitch, otherPitch), SampleRate);

        Assert.Equal([heldPitch, otherPitch], notes.Select(note => note.Pitch));
    }

    // Two low notes this close can give a third pitch between them for a moment; the held note itself is still found once.
    [Fact]
    public void Transcribe_AHeldLowNoteIsFoundOnceWhenANoteCloseAboveItStarts()
    {
        IReadOnlyList<FoundNote> notes = SpectrumNotes.Transcribe(HeldNoteWithAnother(28, 35), SampleRate);

        Assert.Single(notes, note => note.Pitch == 28);
        Assert.Single(notes, note => note.Pitch == 35);
    }

    private static float[] HeldNoteWithAnother(int heldPitch, int otherPitch)
    {
        float[] samples = [.. Silence(LowGapSeconds), .. Tone(heldPitch, 4 * LowNoteSeconds), .. Silence(LowGapSeconds)];
        float[] other = Pluck(otherPitch, LowNoteSeconds);
        int otherStart = (int)((LowGapSeconds + LowNoteSeconds) * SampleRate);
        for (int index = 0; index < other.Length; index++)
        {
            samples[otherStart + index] += other[index];
        }

        return samples;
    }

    [Fact]
    public void Transcribe_FromNote23FindsTheLowBOfAFiveStringBass()
    {
        float[] samples = [.. Silence(LowGapSeconds), .. Pluck(23, LowNoteSeconds), .. Silence(LowGapSeconds)];

        IReadOnlyList<FoundNote> notes = SpectrumNotes.Transcribe(samples, SampleRate, lowestMidi: 23);

        Assert.Equal([23], notes.Select(note => note.Pitch));
    }
}
