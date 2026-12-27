using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>The wheel over the lane and the ruler, Ctrl+click on a key, the selected count and the facts of a note, and the loop band's focus.</summary>
public class PianoRollSmallGestureTests
{
    private const int LowE = 40;

    private const string Song = "\\title \"T\" . :4 0.6{dy mf} 2.6 0.6 r | 0.6 r r r |";

    private static RollModel Model() => RollModel.Build(TestSongs.FromAlphaTex(Song), 0, 0, 0);

    private static RollViewport ViewFor(RollModel model, double laneHeight = 0)
    {
        var view = new RollViewport { Width = 848, Height = 424, LaneHeight = laneHeight };
        view.SetSong(model.Time);
        view.TopPitch = 60;
        return view;
    }

    [Fact]
    public void TheVelocityLane_IsNotTheNoteGrid()
    {
        var view = ViewFor(Model(), laneHeight: 100);

        Assert.True(view.IsInGrid(200, 200));
        Assert.False(view.IsInGrid(200, view.LaneTop + 20));
        Assert.False(view.IsInGrid(20, 200));
        Assert.False(view.IsInGrid(200, 10));
    }

    [Fact]
    public void TheStampsWheel_AndTheSelectionHandles_AskTheSameGrid()
    {
        Assert.Contains("View.IsInGrid(x, y)", AppSource.Method(AppSource.File("ViewModels", "PianoRollViewModel.Placing.cs"), "private bool ChangeStampByWheel("));
        Assert.Contains("View.IsInGrid(x, y)", AppSource.Method(AppSource.File("ViewModels", "PianoRollViewModel.Extras.cs"), "private bool StartBoxDrag("));
    }

    [Fact]
    public void TheWheelOverTheRuler_ZoomsInTime()
    {
        var view = ViewFor(Model());

        Assert.True(RollHitTest.ZoomsTimeByWheel(view, 200, 10, shift: false, ctrl: false, alt: false));
        Assert.True(RollHitTest.ZoomsTimeByWheel(view, 200, 200, shift: false, ctrl: true, alt: false));
        Assert.False(RollHitTest.ZoomsTimeByWheel(view, 200, 200, shift: false, ctrl: false, alt: false));
        Assert.False(RollHitTest.ZoomsTimeByWheel(view, 200, 10, shift: true, ctrl: false, alt: false));
        Assert.False(RollHitTest.ZoomsTimeByWheel(view, 200, 10, shift: false, ctrl: false, alt: true));
        Assert.Contains("RollHitTest.ZoomsTimeByWheel(View, x, y, shift, ctrl, alt)", AppSource.Method(AppSource.File("ViewModels", "PianoRollViewModel.cs"), "public void Wheel("));
    }

    [Fact]
    public void CtrlClickOnAKey_PicksEveryNoteOfThatPitch_APlainClickNone()
    {
        var model = Model();
        var key = new RollHit(RollHitKind.KeyColumn, 0, LowE, null);

        var picked = RollSelectionExtras.PickedByKey(model, key, RollButton.Left, RollModifiers.Ctrl, 1);
        var doubled = RollSelectionExtras.PickedByKey(model, key, RollButton.Left, RollModifiers.None, 2);

        Assert.Equal(3, picked!.Count);
        Assert.Equal(picked, doubled);
        Assert.Null(RollSelectionExtras.PickedByKey(model, key, RollButton.Left, RollModifiers.None, 1));
        Assert.Null(RollSelectionExtras.PickedByKey(model, key, RollButton.Right, RollModifiers.Ctrl, 1));
        Assert.Null(RollSelectionExtras.PickedByKey(model, new RollHit(RollHitKind.Empty, 0, LowE, null), RollButton.Left, RollModifiers.Ctrl, 1));
        Assert.Contains("PickPitchAt(x, y, button, modifiers, clickCount)", AppSource.Method(AppSource.File("ViewModels", "PianoRollViewModel.Mouse.cs"), "public bool MouseDown("));
    }

    [Theory]
    [InlineData(0, "Am   Wheel: up and down.")]
    [InlineData(1, "Am   1 note selected   Wheel: up and down.")]
    [InlineData(3, "Am   3 notes selected   Wheel: up and down.")]
    public void TheIdleStatusLine_SaysHowManyNotesAreSelected(int selected, string expected) =>
        Assert.Equal(expected, RollStatusWords.Idle("Am", selected, "Wheel: up and down."));

    [Fact]
    public void ANoteUnderTheMouse_IsDescribedByStringFretLengthAndVelocity()
    {
        var score = TestSongs.FromAlphaTex(":4 5.2 r r r |");
        var note = RollModel.Build(score, 0, 0, 0).NotesInBar(0).Single() with { Velocity = 95 };

        string facts = RollStatusWords.NoteFacts(note, RollStrings.ViewOf(score.Tracks[0].Staves[0]));

        Assert.Equal("string 2, fret 5, 1/4 long, velocity 95", facts);
        Assert.Equal("2.25 quarter notes long, velocity 95", RollStatusWords.NoteFacts(note with { WrittenTicks = 2160 }, null));
        Assert.Contains("RollStatusWords.NoteFacts(", AppSource.Method(AppSource.File("ViewModels", "PianoRollViewModel.cs"), "public void HoverAt("));
        Assert.Contains("RollStatusWords.Idle(", AppSource.Method(AppSource.File("ViewModels", "PianoRollViewModel.cs"), "private void ShowIdleStatus("));
    }

    [Theory]
    [InlineData(EditorAction.ClearSelection, true)]
    [InlineData(EditorAction.NextBeat, false)]
    [InlineData(EditorAction.Fret, false)]
    [InlineData(EditorAction.ExtendRight, false)]
    public void OnlyEsc_KeepsTheLoopBandChosen(EditorAction action, bool keeps)
    {
        Assert.Equal(keeps, EditorKeys.KeepsLoopBandFocus(action));
        Assert.Contains("!EditorKeys.KeepsLoopBandFocus(key.Action)", AppSource.Method(AppSource.File("ViewModels", "EditorViewModel.cs"), "private bool RunKeyRow("));
    }

    [Fact]
    public void TheSpeedKeys_SayThatTheyStepThroughTheSpeedList()
    {
        Assert.Equal("Play slower: the next lower speed of the speed list", EditorKeys.All.Single(row => row.Action == EditorAction.SlowerPlay).Words);
        Assert.Equal("Play faster: the next higher speed of the speed list", EditorKeys.All.Single(row => row.Action == EditorAction.FasterPlay).Words);
    }
}
