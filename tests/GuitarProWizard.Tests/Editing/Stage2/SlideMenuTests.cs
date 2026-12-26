using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using static GuitarProWizard.Tests.Editing.Stage2.Stage2MarkHelper;

namespace GuitarProWizard.Tests.Editing.Stage2;

/// <summary>The Slides tool as lines of the Technique menu: each kind runs at once, is kept by a save, and is undone by undo; doit and fall are named as the slide outs.</summary>
public class SlideMenuTests
{
    private static readonly string[] Lines =
        ["Shift slide", "Legato slide", "Slide in from below", "Slide in from above", "Slide out down", "Slide out up", "No slide"];

    public static TheoryData<string, SlideKind> Kinds => new()
    {
        { "slide-shift", SlideKind.Shift },
        { "slide-legato", SlideKind.Legato },
        { "slide-in-from-below", SlideKind.InFromBelow },
        { "slide-in-from-above", SlideKind.InFromAbove },
        { "slide-out-down", SlideKind.OutDown },
        { "slide-out-up", SlideKind.OutUp },
    };

    private static string Slides(Score score) =>
        string.Join(",", Enumerable.Range(0, 4).Select(beat =>
        {
            var note = NoteAt(score, GuitarTrack, beat);
            return $"{note.SlideInType}/{note.SlideOutType}/{(note.SlideTarget is null ? "-" : "to")}";
        }));

    private static EditorScreen Open(string alphaTex = GuitarAndDrums) => new(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], []));

    private static EditResult Run(EditorScreen screen, string toolId) => EditorTools.Registry.ForId(toolId)!.Run(screen, ToolValues.Defaults([]));

    private static IEnumerable<EditorTool> TechniqueTools(string groupTitle) =>
        TechniqueMenu.GroupsIn(EditorTools.Registry).Single(found => found.Group.Title == groupTitle).Tools;

    [Fact]
    public void TheSlidesGroup_HasTheSevenKindsInOrder_EachRunningAtOnceWithNoDialog()
    {
        var tools = TechniqueTools("Slides");

        Assert.Equal(Lines, tools.Select(tool => tool.Label));
        Assert.All(tools, tool => Assert.Empty(tool.Fields));
        var menu = EditorMenuBar.Menus.Single(bar => bar.Title == "Note").Items.Single(item => item.Label == TechniqueMenu.Title)
            .Children!.Single(group => group.Label == "Slides").Children!;
        Assert.Equal(Lines, menu.Select(line => line.Label));
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void EachKind_IsKeptByASave_AndUndoPutsTheFileBack(string toolId, SlideKind kind)
    {
        var score = Song();
        var command = new SlideCommand(Beats(GuitarTrack, 0, 1), kind);

        string applied = AssertKeptByASaveAndUndoneByUndo(score, command, Slides);

        Assert.NotEqual(Slides(Song()), applied);
        Assert.NotNull(EditorTools.Registry.ForId(toolId));
    }

    [Fact]
    public void TheLine_RunsTheKindOnTheSelection_AsOneUndoStep_AndNoSlideTakesItOff()
    {
        var screen = Open();
        screen.Selection.SelectNote(NoteAt(screen.Score, GuitarTrack, 0));

        Assert.True(Run(screen, "slide-out-up").Success);
        Assert.Equal(SlideOutType.OutUp, NoteAt(screen.Score, GuitarTrack, 0).SlideOutType);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(Run(screen, "slide-none").Success);
        Assert.Equal(SlideOutType.None, NoteAt(screen.Score, GuitarTrack, 0).SlideOutType);
    }

    [Fact]
    public void AShiftOrLegatoSlide_OnTheLastNote_IsRefusedAndNamed_ButASlideOutIsAllowed()
    {
        var screen = Open();
        screen.Selection.SelectNote(NoteAt(screen.Score, GuitarTrack, 3));

        var refused = Run(screen, "slide-shift");
        Assert.False(refused.Success);
        Assert.Contains("bar 1, beat 4", refused.Message);
        Assert.True(Run(screen, "slide-out-down").Success);
    }

    [Fact]
    public void ASlideToAnotherString_IsRefused_BecauseASlideStaysOnOneString()
    {
        var screen = Open("\\title \"T\" . \\track \"G\" :4 5.6 7.5 r r |");
        screen.Selection.SelectNote(NoteAt(screen.Score, GuitarTrack, 0));

        var result = Run(screen, "slide-legato");

        Assert.False(result.Success);
        Assert.Contains("no next note on the same string", result.Message);
    }

    [Fact]
    public void ASlideToTheNextBarsNote_OnTheSameString_Works()
    {
        var screen = Open("\\title \"T\" . \\track \"G\" :4 5.6 r r r | 7.6 r r r |");
        screen.Selection.SelectNote(NoteAt(screen.Score, GuitarTrack, 0));

        var result = Run(screen, "slide-shift");

        Assert.True(result.Success, result.Message);
        Assert.NotNull(NoteAt(screen.Score, GuitarTrack, 0).SlideTarget);
    }

    [Fact]
    public void ADoitIsSlideOutUp_AndAFallIsSlideOutDown_FoundByTheirOwnNames_AndKeptBySave()
    {
        var up = EditorTools.Registry.ForId("slide-out-up")!;
        var down = EditorTools.Registry.ForId("slide-out-down")!;

        Assert.Contains("doit", up.Key.Words);
        Assert.Contains("fall", down.Key.Words);
        Assert.Contains(ToolSearch.Find(EditorTools.Registry, "doit"), tool => tool.Id == up.Id);
        Assert.Contains(ToolSearch.Find(EditorTools.Registry, "fall"), tool => tool.Id == down.Id);

        var score = Song();
        AssertKeptByASaveAndUndoneByUndo(score, new SlideCommand(Beats(GuitarTrack, 0), SlideKind.OutUp), Slides);
        AssertKeptByASaveAndUndoneByUndo(score, new SlideCommand(Beats(GuitarTrack, 0), SlideKind.OutDown), Slides);
    }
}
