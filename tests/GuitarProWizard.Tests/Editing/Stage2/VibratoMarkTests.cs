using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using static GuitarProWizard.Tests.Editing.Stage2.Stage2MarkHelper;

namespace GuitarProWizard.Tests.Editing.Stage2;

public class VibratoMarkTests
{
    private static string Marks(Score score) =>
        string.Join(",", Enumerable.Range(0, 4).Select(beat => NoteAt(score, GuitarTrack, beat).Vibrato.ToString()));

    [Theory]
    [InlineData(VibratoType.Slight, "Slight,None,Slight,None")]
    [InlineData(VibratoType.Wide, "Wide,None,Wide,None")]
    public void EachKind_IsKeptByASave_AndUndoPutsTheFileBack(VibratoType kind, string expected)
    {
        var score = Song();

        string applied = AssertKeptByASaveAndUndoneByUndo(score, new VibratoMarkCommand(Beats(GuitarTrack, 0, 2), kind), Marks);

        Assert.Equal(expected, applied);
    }

    [Fact]
    public void RunningTheLineAgain_GoesSlightThenWideThenNone()
    {
        var score = Song();
        var notes = new List<Note> { NoteAt(score, GuitarTrack, 0) };

        var steps = new List<VibratoType>();
        for (int run = 0; run < 4; run++)
        {
            var next = VibratoMarkCommand.NextFor(notes);
            var result = new VibratoMarkCommand(Beats(GuitarTrack, 0), next).Apply(score);
            Assert.True(result.Success, result.Message);
            steps.Add(next);
        }

        Assert.Equal([VibratoType.Slight, VibratoType.Wide, VibratoType.None, VibratoType.Slight], steps);
    }

    [Fact]
    public void ASelection_IsOneUndoStep_NamedInPlainWords()
    {
        var score = Song();
        var history = new EditHistory(score);

        Assert.True(history.Do(new VibratoMarkCommand(Beats(GuitarTrack, 0, 1, 2, 3), VibratoType.Wide)).Success);
        Assert.Equal("Wide,Wide,Wide,Wide", Marks(score));
        Assert.Equal("Undo Add wide vibrato", history.UndoText);
        Assert.Equal("Remove vibrato", new VibratoMarkCommand(Beats(GuitarTrack, 0), VibratoType.None).Description);
        history.Undo();
        Assert.Equal("None,None,None,None", Marks(score));
        Assert.Equal(0, history.UndoSteps);
    }

    [Fact]
    public void AVibratoOnTheWholeBeat_StaysOnTheNotesThatAreNotSelected()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" :4 (5.6 5.5){v} 6.6 7.6 8.6 |");
        var chord = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];

        var result = new VibratoMarkCommand([new SelectedItem(new BeatPosition(0, 0, 0, 0, 0), 1)], VibratoType.None).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Single(chord.Notes, note => note.Vibrato == VibratoType.Slight);
    }

    [Fact]
    public void OnlyDrumHits_AreRefused_NamingTheTrackKind()
    {
        var result = new VibratoMarkCommand(Beats(DrumTrack, 0, 1), VibratoType.Slight).Apply(Song());

        Assert.False(result.Success);
        Assert.Equal("Vibrato does not apply to a drum track.", result.Message);
    }

    [Fact]
    public void NoneOnNotesWithoutVibrato_SaysSo()
    {
        var result = new VibratoMarkCommand(Beats(GuitarTrack, 0), VibratoType.None).Apply(Song());

        Assert.False(result.Success);
        Assert.Equal("The selected notes have no vibrato.", result.Message);
    }
}
