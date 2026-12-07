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
}
