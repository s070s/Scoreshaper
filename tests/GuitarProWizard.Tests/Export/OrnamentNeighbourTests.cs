using AlphaTab.Model;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Export;

/// <summary>Turns and mordents play the next notes of the key above and below.</summary>
[Collection(AlphaTabCollection.Name)]
public class OrnamentNeighbourTests
{
    private static List<int> Played(string alphaTex, NoteOrnament ornament)
    {
        var score = TestSongs.FromAlphaTex(alphaTex);
        score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0].Ornament = ornament;
        return [.. MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetNotes().OrderBy(note => note.Time).Select(note => (int)note.NoteNumber)];
    }

    // G is fret 3 of the first string, F sharp fret 2, E fret 0, B fret 7.
    [Theory]
    [InlineData("C", "3.1", NoteOrnament.Turn, "69,67,65,67")]
    [InlineData("C", "3.1", NoteOrnament.InvertedTurn, "65,67,69,67")]
    [InlineData("C", "3.1", NoteOrnament.UpperMordent, "67,69,67")]
    [InlineData("C", "3.1", NoteOrnament.LowerMordent, "67,65,67")]
    [InlineData("G", "2.1", NoteOrnament.Turn, "67,66,64,66")]
    [InlineData("G", "2.1", NoteOrnament.LowerMordent, "66,64,66")]
    [InlineData("D", "0.1", NoteOrnament.Turn, "66,64,62,64")]
    [InlineData("C", "7.1", NoteOrnament.Turn, "72,71,69,71")]
    public void AnOrnament_PlaysTheNeighboursOfTheKey(string key, string note, NoteOrnament ornament, string expected)
    {
        var played = Played($"\\track \"G\" \\ks {key} :4 {note} r r r |", ornament);

        Assert.Equal(expected, string.Join(",", played));
    }

    [Fact]
    public void ARepeatedBar_HasTheRightNotesBothTimes()
    {
        var played = Played("\\track \"G\" \\ro \\rc 2 :4 3.1 r r r |", NoteOrnament.Turn);

        Assert.Equal("69,67,65,67,69,67,65,67", string.Join(",", played));
    }
}
