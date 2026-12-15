using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Editing.Stage2.Stage2MarkHelper;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Chord names move with the music: the Transpose tool, Paste and the batch runs; Chord progression reads the names above the beats.</summary>
[Collection(AlphaTabCollection.Name)]
public class ChordNameLinksTests
{
    // Bar 1: four notes (frets 5 to 8 on string 6), bar 2: four notes.
    private const string Notes = "\\title \"T\" . \\track \"G\" :4 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 |";

    private static Beat BeatOf(Score score, int bar, int beat) => score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[beat];

    private static SelectedItem Item(Score score, int bar, int beat) => new(BeatPosition.Of(BeatOf(score, bar, beat)), null);

    private static Score Named(params (int Bar, int Beat, string Name)[] names)
    {
        var score = TestSongs.FromAlphaTex(Notes);
        foreach (var (bar, beat, name) in names)
        {
            Assert.True(new SetChordNameCommand([Item(score, bar, beat)], name).Apply(score).Success);
        }

        return score;
    }

    private static string NamesOf(Score score) => string.Join(";", score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats)
        .Where(beat => !string.IsNullOrEmpty(beat.Chord?.Name)).Select(beat => $"{beat.Voice.Bar.Index + 1}.{beat.Index + 1}={beat.Chord!.Name}"));

    [Fact]
    public void TheTransposeTool_MovesTheNameOfABeatWithTheNotes_IsKeptByASave_AndUndoneByUndo()
    {
        var score = Named((0, 0, "Am7/G"), (0, 1, "C"));

        string applied = AssertKeptByASaveAndUndoneByUndo(score, new TransposeNotesCommand([Item(score, 0, 0), Item(score, 0, 1)], 2), NamesOf);

        Assert.Equal("1.1=Bm7/A;1.2=D", applied);
        Assert.Equal("1.1=Am7/G;1.2=C", NamesOf(score));
    }

    [Fact]
    public void TheTransposeTool_LeavesTheNamesOfBeatsThatAreNotSelected_AndOfAnOctaveMove()
    {
        var score = Named((0, 0, "Am"), (0, 1, "C"));

        Assert.True(new TransposeNotesCommand([Item(score, 0, 0)], 12).Apply(score).Success);
        Assert.True(new TransposeNotesCommand([Item(score, 0, 1)], 1).Apply(score).Success);

        Assert.Equal("1.1=Am;1.2=C#", NamesOf(score));
    }

    [Fact]
    public void TheTransposeTool_MovesTheNameOfAWholeBeatOnly_NotWhenOneNoteOfAChordIsSelected()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 (5.6 5.5) 6.6 7.6 8.6 |");
        Assert.True(new SetChordNameCommand([Item(score, 0, 0)], "A").Apply(score).Success);
        var oneNote = new SelectedItem(BeatPosition.Of(BeatOf(score, 0, 0)), (int)BeatOf(score, 0, 0).Notes[0].String);

        Assert.True(new TransposeNotesCommand([oneNote], 2).Apply(score).Success);

        Assert.Equal("1.1=A", NamesOf(score));
    }

    [Fact]
    public void ADiagramOnAMovedBeat_StaysAsAHiddenDrawing_WithTheMovedName()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\chord \"G\" 3 0 0 0 2 3 :4 3.6{ch \"G\"} 5.6 7.6 8.6 |");

        Assert.True(new TransposeNotesCommand([Item(score, 0, 0)], 2).Apply(score).Success);

        var chord = BeatOf(score, 0, 0).Chord!;
        Assert.Equal("A", chord.Name);
        Assert.False(chord.ShowDiagram);
        Assert.Equal([3, 0, 0, 0, 2, 3], chord.Strings.Select(fret => (int)fret));
    }

    [Fact]
    public void Paste_TakesTheChordNameWithTheBeat_IsKeptByASave_AndUndoneByUndo()
    {
        var score = Named((0, 0, "Dm"));
        var copied = ClipboardContent.Copy(score, [Item(score, 0, 0)], out string problem);
        Assert.Equal("", problem);
        var paste = new PasteCommand(copied!, BeatPosition.Of(BeatOf(score, 1, 2)));

        string applied = AssertKeptByASaveAndUndoneByUndo(score, paste, NamesOf);

        Assert.Equal("1.1=Dm;2.3=Dm", applied);
        Assert.Equal("1.1=Dm", NamesOf(score));
    }

    [Fact]
    public void TheBatchRuns_MoveTheChordNamesWithTheNotes()
    {
        var score = Named((0, 0, "Am"), (1, 0, "F#m7b5"));
        Repitcher.Apply(score, new PitchPlan { Semitones = 3 });

        Assert.Equal("1.1=Cm;2.1=Am7b5", NamesOf(TestSongs.RoundTrip(score)));
    }

    [Fact]
    public void ChordProgression_ReadsTheNamesAboveTheBeats_AfterTheyMoved()
    {
        var score = Named((0, 0, "Am"), (1, 0, "G"));
        Assert.True(new TransposeNotesCommand([Item(score, 0, 0), Item(score, 1, 0)], 2).Apply(score).Success);
        var unknown = new List<string>();

        var chords = BarChords.Read(score, score.Tracks[0].Staves[0], 0, 2, "", unknown);

        Assert.Empty(unknown);
        Assert.Equal(["Bm", "A"], chords.Select(chord => ChordLabel.Name(chord!, false)));
    }
}
