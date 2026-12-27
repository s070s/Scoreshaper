using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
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

    private static IReadOnlyList<FoundItem> Found(string text) =>
        ToolSearch.FindItems(EditorTools.Registry, text, new EditorMenuState(true, true, true, true, true, true, true, true, true, HasSelection: true), []);

    [Fact]
    public void ADoitIsSlideOutUp_AndAFallIsSlideOutDown_FoundByTheirOwnNames_AndKeptBySave()
    {
        var up = EditorTools.Registry.ForId("slide-out-up")!;
        var down = EditorTools.Registry.ForId("slide-out-down")!;

        Assert.Contains("doit", up.Key.Words);
        Assert.Contains("fall", down.Key.Words);
        Assert.Contains(Found("doit"), item => item.Line.Action == up.Action);
        Assert.Contains(Found("fall"), item => item.Line.Action == down.Action);

        var score = Song();
        AssertKeptByASaveAndUndoneByUndo(score, new SlideCommand(Beats(GuitarTrack, 0), SlideKind.OutUp), Slides);
        AssertKeptByASaveAndUndoneByUndo(score, new SlideCommand(Beats(GuitarTrack, 0), SlideKind.OutDown), Slides);
    }

    // Fret 7 and fret 12 on the same string.
    private const string TwoFrets = "\\title \"T\" . \\track \"G\" :4 7.6 12.6 r r |";

    private static RollTechniqueCommand HammerOn() => new(Beats(GuitarTrack, 0), RollTechnique.HammerOnPullOff, true);

    private static SlideCommand Slide(SlideKind kind) => new(Beats(GuitarTrack, 0), kind);

    private static string Marks(Score score)
    {
        var first = NoteAt(score, GuitarTrack, 0);
        var second = NoteAt(score, GuitarTrack, 1);
        return $"{first.IsHammerPullOrigin}/{first.SlideInType}/{first.SlideOutType}/{second.HammerPullOrigin is not null}/{second.SlideOrigin is not null}";
    }

    private static int[] Loudness(Score score)
    {
        using var stream = new MemoryStream(GuitarProWizard.Core.Export.MidiWriter.ToBytes(score));
        return [.. Melanchall.DryWetMidi.Core.MidiFile.Read(stream).Chunks.OfType<Melanchall.DryWetMidi.Core.TrackChunk>().SelectMany(chunk => chunk.Events)
            .OfType<Melanchall.DryWetMidi.Core.NoteOnEvent>().Where(on => on.Velocity > 0).Select(on => (int)on.Velocity)];
    }

    [Fact]
    public void AShiftSlideOnAHammerOn_ReplacesIt_SaysTheCount_AndOneUndoBringsBackOnlyTheHammerOn()
    {
        var screen = Open(TwoFrets);
        Assert.True(screen.Apply(HammerOn()).Success);

        var result = screen.Apply(Slide(SlideKind.Shift));

        Assert.Equal("The slide replaced the hammer-on or pull-off on 1 note.", result.Message);
        Assert.Equal("False/None/Shift/False/True", Marks(screen.Score));
        Assert.Equal("False/None/Shift/False/True", Marks(TestSongs.RoundTrip(screen.Score)));
        int[] loudness = Loudness(screen.Score);
        Assert.Equal(2, loudness.Length);
        Assert.Equal(loudness[0], loudness[1]);
        screen.Undo();
        Assert.Equal("True/None/None/True/False", Marks(screen.Score));
    }

    [Fact]
    public void AHammerOnOnALegatoSlide_ReplacesIt_SaysSo_AndUndoBringsTheSlideBack()
    {
        var screen = Open(TwoFrets);
        Assert.True(screen.Apply(Slide(SlideKind.Legato)).Success);

        var result = screen.Apply(HammerOn());

        Assert.Equal("The hammer-on or pull-off replaced the slide on 1 note.", result.Message);
        Assert.Equal("True/None/None/True/False", Marks(screen.Score));
        screen.Undo();
        Assert.Equal("False/None/Legato/False/True", Marks(screen.Score));
    }

    [Fact]
    public void ASlideIntoTheNote_GoesTogetherWithAHammerOn_SetBeforeOrAfter()
    {
        var screen = Open(TwoFrets);
        Assert.True(screen.Apply(HammerOn()).Success);
        Assert.Equal("", screen.Apply(Slide(SlideKind.InFromBelow)).Message);
        Assert.Equal("True/IntoFromBelow/None/True/False", Marks(screen.Score));

        var other = Open(TwoFrets);
        Assert.True(other.Apply(Slide(SlideKind.InFromBelow)).Success);
        Assert.Equal("", other.Apply(HammerOn()).Message);
        Assert.Equal("True/IntoFromBelow/None/True/False", Marks(other.Score));
    }

    [Fact]
    public void ANoteWithBothMarks_IsRepairedByChoosingTheSlideAgain_AndASecondChoiceStillSaysItIsThere()
    {
        var screen = Open("\\title \"T\" . \\track \"G\" :4 7.6{h ss} 12.6 r r |");

        Assert.True(screen.Apply(Slide(SlideKind.Shift)).Success);

        Assert.Equal("False/None/Shift/False/True", Marks(screen.Score));
        Assert.Equal("The selected notes have this slide already.", screen.Apply(Slide(SlideKind.Shift)).Message);
        Assert.True(screen.Apply(HammerOn()).Success);
        Assert.Equal("The selected notes have hammer-on or pull-off already.", screen.Apply(HammerOn()).Message);
    }

    [Fact]
    public void ASlideOnATiedNote_TakesTheHammerOnOffEveryPart()
    {
        var screen = Open("\\title \"T\" . \\track \"G\" :4 7.6 -.6 12.6 r |");
        Assert.True(screen.Apply(HammerOn()).Success);
        Assert.True(NoteAt(screen.Score, GuitarTrack, 1).IsHammerPullOrigin);

        Assert.True(screen.Apply(Slide(SlideKind.OutDown)).Success);

        Assert.False(NoteAt(screen.Score, GuitarTrack, 0).IsHammerPullOrigin);
        Assert.False(NoteAt(screen.Score, GuitarTrack, 1).IsHammerPullOrigin);
    }

    [Fact]
    public void ANoteWithBothMarks_IsRepairedByChoosingTheHammerOnAgain()
    {
        var screen = Open("\\title \"T\" . \\track \"G\" :4 7.6{h ss} 12.6 r r |");

        Assert.True(screen.Apply(HammerOn()).Success);

        var note = NoteAt(screen.Score, GuitarTrack, 0);
        Assert.True(note.IsHammerPullOrigin);
        Assert.Equal(SlideOutType.None, note.SlideOutType);
        Assert.Equal("The selected notes have hammer-on or pull-off already.", screen.Apply(HammerOn()).Message);
    }
}
