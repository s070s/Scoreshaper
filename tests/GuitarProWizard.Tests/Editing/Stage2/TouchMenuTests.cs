using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Editing.Stage2.Stage2MarkHelper;

namespace GuitarProWizard.Tests.Editing.Stage2;

/// <summary>The four touch marks as lines of the Technique menu: the lines are there, a mixed selection gets the mark on every note, a fully marked one loses it, and a save keeps it.</summary>
[Collection(AlphaTabCollection.Name)]
public class TouchMenuTests
{
    public static TheoryData<string, string> Lines => new()
    {
        { "palm-mute", "Palm mute" },
        { "let-ring", "Let ring" },
        { "dead-note", "Dead note" },
        { "ghost-note", "Ghost note" },
    };

    private static EditorScreen Open() => new(new EditorSong(Song(), "", SongPlace.New, [], []));

    private static EditResult Run(EditorScreen screen, string toolId) => EditorTools.Registry.ForId(toolId)!.Run(screen, ToolValues.Defaults([]));

    private static string Marks(Score score, string markName) =>
        string.Join(",", Enumerable.Range(0, 4).Select(beat => NoteFlag.All.First(mark => mark.Name == markName).Has(NoteAt(score, GuitarTrack, beat)) ? "x" : "-"));

    [Fact]
    public void TheTouchGroup_ListsTheFourLines_InTheMenu()
    {
        var menu = EditorMenuBar.Menus.Single(bar => bar.Title == "Note").Items.Single(item => item.Label == TechniqueMenu.Title)
            .Children!.Single(group => group.Label == "Touch").Children!.Select(line => line.Label).ToList();

        Assert.Contains("Palm mute", menu);
        Assert.Contains("Let ring", menu);
        Assert.Contains("Dead note", menu);
        Assert.Contains("Ghost note", menu);
    }

    [Theory]
    [MemberData(nameof(Lines))]
    public void AMixedSelection_GetsTheMarkOnAll_ThenAFullyMarkedOneLosesIt_EachRunOneUndoStep(string toolId, string markName)
    {
        var screen = Open();
        NoteFlag.All.First(mark => mark.Name == markName).Set(NoteAt(screen.Score, GuitarTrack, 0), true);
        screen.Selection.SelectNotes([NoteAt(screen.Score, GuitarTrack, 0), NoteAt(screen.Score, GuitarTrack, 1)]);

        Assert.True(Run(screen, toolId).Success);
        Assert.Equal("x,x,-,-", Marks(screen.Score, markName));
        Assert.Equal("x,x,-,-", Marks(TestSongs.RoundTrip(screen.Score), markName));
        Assert.True(Run(screen, toolId).Success);
        Assert.Equal("-,-,-,-", Marks(screen.Score, markName));
        Assert.Equal(2, screen.History.UndoSteps);
    }

    [Theory]
    [InlineData("palm-mute")]
    [InlineData("let-ring")]
    [InlineData("dead-note")]
    public void OnADrumTrack_TheGuitarMarks_AreRefused_AndGhostNoteIsAllowed(string toolId)
    {
        var screen = Open();
        screen.ActiveTrack = DrumTrack;
        screen.Selection.SelectNote(NoteAt(screen.Score, DrumTrack, 0));

        Assert.False(Run(screen, toolId).Success);
        Assert.Equal(0, screen.History.UndoSteps);
        Assert.True(Run(screen, "ghost-note").Success);
    }
}
