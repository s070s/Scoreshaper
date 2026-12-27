using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Editing.Stage3;

/// <summary>Tremolo picking and trills under a fermata keep their speed and go on for the longer time.</summary>
[Collection(AlphaTabCollection.Name)]
public class Stage3FermataStrokeTests
{
    private static List<double> SecondsOf(Score score, params int[] keys)
    {
        var midi = MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score)));
        var tempoMap = midi.GetTempoMap();
        return midi.GetNotes()
            .Where(note => keys.Contains((int)note.NoteNumber))
            .Select(note => note.TimeAs<MetricTimeSpan>(tempoMap).TotalSeconds)
            .Order()
            .ToList();
    }

    private static void Hold(Score score, FermataType type)
    {
        var item = new SelectedItem(new BeatPosition(0, 0, 0, 0, 0), null);
        Assert.True(new FermataCommand([item], type).Apply(score).Success);
    }

    [Theory]
    // The second and third key are the two notes of the trill; no other note of the bar has one of them.
    [InlineData(":4 5.6{tp 32} 6.6 9.6 8.6 |", FermataType.Medium, 16, 0.0625)]
    [InlineData(":4 5.6{tp 32} 6.6 9.6 8.6 |", FermataType.Long, 24, 0.0625)]
    [InlineData(":4 5.6{tr 7 16} 6.6 9.6 8.6 |", FermataType.Medium, 8, 0.125)]
    public void TheStrokes_KeepTheirSpeed(string bar, FermataType type, int strokes, double gap)
    {
        var score = TestSongs.FromAlphaTex("\\tempo 120 . " + bar);
        // 5th and 7th fret of the low E string.
        int[] keys = [45, 47];
        var note = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0];
        var trillSpeed = note.TrillSpeed;
        var picking = note.Beat.TremoloPicking?.Marks;
        double nextPlain = SecondsOf(score, 46)[0];

        Hold(score, type);
        var seconds = SecondsOf(score, keys);

        Assert.Equal(strokes, seconds.Count);
        Assert.All(seconds.Zip(seconds.Skip(1)), pair => Assert.Equal(gap, pair.Second - pair.First, 3));
        double held = type == FermataType.Long ? 1.0 : 0.5;
        Assert.Equal(nextPlain + held, SecondsOf(score, 46)[0], 3);
        Assert.Equal(trillSpeed, note.TrillSpeed);
        Assert.Equal(picking, note.Beat.TremoloPicking?.Marks);
    }
}
