using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using static GuitarProWizard.Tests.Editing.Stage2.Stage2MarkHelper;

namespace GuitarProWizard.Tests.Editing.Stage2;

/// <summary>The existing Hammer-on/pull-off tool as a line of the Technique menu: the menu lists it, a save keeps its link, undo puts the file back, and running it again takes it off.</summary>
public class HammerOnMenuTests
{
    private const string TwoBars = "\\title \"T\" . \\track \"G\" :4 5.6 7.6 5.6 7.6 | 5.6 r r r |";

    private static string Links(Score score) =>
        string.Join(",", score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).Select(beat => beat.Notes.Count == 0 ? "r" : beat.Notes[0].IsHammerPullOrigin ? "h" : "-"));

    private static EditorScreen Open(string alphaTex) => new(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], []));

    private static EditResult Run(EditorScreen screen)
    {
        var tool = EditorTools.Registry.ForId("hammer-pull-off")!;
        return tool.Run(screen, ToolValues.Defaults(tool.Fields));
    }

    [Fact]
    public void TheTechniqueMenu_ListsTheTool_AndTheRightClickMenuToo()
    {
        var line = EditorMenuBar.Menus.Single(menu => menu.Title == "Note").Items.Single(item => item.Label == TechniqueMenu.Title)
            .Children!.SelectMany(group => group.Children!).Single(child => child.Action == EditorAction.HammerPullOff);

        Assert.Equal("Hammer-on/pull-off", line.Label);
        Assert.Contains(TechniqueMenu.GroupsIn(EditorTools.Registry), found => found.Tools.Any(tool => tool.Id == "hammer-pull-off"));
    }

    [Fact]
    public void ALink_IsKeptByASave_AndUndoPutsTheFileBack()
    {
        var score = Song();

        string applied = AssertKeptByASaveAndUndoneByUndo(score, new RollTechniqueCommand(Beats(GuitarTrack, 0, 2), RollTechnique.HammerOnPullOff, true),
            song => string.Join(",", Enumerable.Range(0, 4).Select(beat => NoteAt(song, GuitarTrack, beat).IsHammerPullOrigin ? "h" : "-")));

        Assert.Equal("h,-,h,-", applied);
    }

    [Fact]
    public void RunningTheLineAgainOnALinkedRun_TakesItOff_AndEachRunIsOneUndoStep()
    {
        var screen = Open(TwoBars);
        screen.Selection.SelectNotes([.. screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Take(3).Select(beat => beat.Notes[0])]);

        Assert.True(Run(screen).Success);
        Assert.Equal("h,h,-,-,-,r,r,r", Links(screen.Score));
        Assert.True(Run(screen).Success);
        Assert.Equal("-,-,-,-,-,r,r,r", Links(screen.Score));
        Assert.Equal(2, screen.History.UndoSteps);
    }

    [Fact]
    public void ALinkAcrossABarLine_GoesToTheNextBarsNoteOnTheSameString()
    {
        var screen = Open(TwoBars);
        screen.Selection.SelectNote(screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[3].Notes[0]);

        var result = Run(screen);

        Assert.True(result.Success, result.Message);
        Assert.Equal("-,-,-,h,-,r,r,r", Links(screen.Score));
    }

    [Fact]
    public void AChordWhereAStringHasNoNextNote_IsRefused_AndNamed()
    {
        var screen = Open("\\title \"T\" . \\track \"G\" :4 (5.6 5.5) 7.6 r r |");
        screen.Selection.SelectNotes(screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes);

        var result = Run(screen);

        Assert.False(result.Success);
        Assert.Contains("bar 1, beat 1", result.Message);
        Assert.Equal(0, screen.History.UndoSteps);
    }
}
