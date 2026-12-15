using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using static GuitarProWizard.Tests.Editing.Stage2.Stage2MarkHelper;

namespace GuitarProWizard.Tests.Editing.Stage2;

/// <summary>The marks of the Touch group that sit on the shared base: let ring, dead note and ghost note (palm mute is proved in <see cref="NoteMarkCommandTests"/>).</summary>
public class TouchMarkTests
{
    public static TheoryData<string> MarkNames => [.. NoteFlag.All.Select(mark => mark.Name)];

    private static NoteMarkCommand Make(string markName, IReadOnlyList<SelectedItem> items, bool isOn = true) =>
        NoteMarkCommands.For(NoteFlag.All.First(mark => mark.Name == markName), items, isOn);

    private static NoteFlag FlagOf(string markName) => NoteFlag.All.First(mark => mark.Name == markName);

    private static string Marks(Score score, string markName) =>
        string.Join(",", Enumerable.Range(0, 4).Select(beat => FlagOf(markName).Has(NoteAt(score, GuitarTrack, beat)) ? "x" : "-"));

    [Theory]
    [MemberData(nameof(MarkNames))]
    public void EachMark_IsKeptByASave_AndUndoPutsTheFileBack(string markName)
    {
        var score = Song();

        string applied = AssertKeptByASaveAndUndoneByUndo(score, Make(markName, Beats(GuitarTrack, 0, 2)), song => Marks(song, markName));

        Assert.Equal("x,-,x,-", applied);
    }

    [Theory]
    [InlineData("Let ring", "Add let ring", "Remove let ring")]
    [InlineData("Dead note", "Add dead note", "Remove dead note")]
    [InlineData("Ghost note", "Add ghost note", "Remove ghost note")]
    public void ASelection_IsOneUndoStep_NamedInPlainWords(string markName, string addName, string removeName)
    {
        var score = Song();
        var history = new EditHistory(score);

        Assert.True(history.Do(Make(markName, Beats(GuitarTrack, 0, 1, 2, 3))).Success);
        Assert.Equal("x,x,x,x", Marks(score, markName));
        Assert.Equal($"Undo {addName}", history.UndoText);
        Assert.Equal(removeName, Make(markName, Beats(GuitarTrack, 0), isOn: false).Description);
        history.Undo();
        Assert.Equal("-,-,-,-", Marks(score, markName));
        Assert.Equal(0, history.UndoSteps);
    }

    [Theory]
    [InlineData("Let ring", "Let ring does not apply to a drum track.")]
    [InlineData("Dead note", "Dead note does not apply to a drum track.")]
    public void OnlyDrumHits_AreRefused_NamingTheTrackKind(string markName, string sentence)
    {
        var score = Song();

        var result = Make(markName, Beats(DrumTrack, 0, 1)).Apply(score);

        Assert.False(result.Success);
        Assert.Equal(sentence, result.Message);
    }

    [Fact]
    public void GhostNote_AppliesToDrumHits()
    {
        var score = Song();

        var result = new GhostNoteCommand(Beats(DrumTrack, 1)).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.True(NoteAt(score, DrumTrack, 1).IsGhost);
    }
}
