using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>The Editor's keys that menus show also work while the piano roll has the keyboard (SS-QB-C14-B17).</summary>
[Collection(AlphaTabCollection.Name)]
public class RollEditorKeysTests
{
    // Actions of the menu bar that the roll does not take: it has no tab and staff, Page Up and Page Down get rows of its own, Ctrl+Up and
    // Ctrl+Down move notes by an octave there, the main window runs Open and Save, and the octave keys of the staff only move its cursor.
    private static readonly HashSet<EditorAction> NotInTheRoll =
    [
        EditorAction.SwitchStaff, EditorAction.PageUp, EditorAction.PageDown, EditorAction.PreviousTrack, EditorAction.NextTrack,
        EditorAction.OpenSong, EditorAction.Save, EditorAction.OctaveUp, EditorAction.OctaveDown,
    ];

    private static bool HasRollRow(EditorKey row) => EditorKeys.Defaults.Any(other =>
        other.Scope == EditorKeyScope.Roll && other.Keys == row.Keys && other.Ctrl == row.Ctrl && other.Shift == row.Shift && other.Alt == row.Alt);

    private static bool WorksInTheRoll(EditorKey row) =>
        RollEditorKeys.PassesOn(row.Action) || EditorKeys.IsRunByWindow(row.Action) || RollEditorKeys.HasOwnControlKey(row.Action) || HasRollRow(row);

    [Fact]
    public void EveryKeyOfAMenuLine_WorksInTheRoll_OrIsTheRollsOwnKey()
    {
        var inMenus = EditorMenuBar.Menus.SelectMany(menu => menu.Lines).Select(line => line.Action).OfType<EditorAction>().ToHashSet();
        var rows = EditorKeys.Defaults.Where(row => row.Scope == EditorKeyScope.Editor && EditorKeys.HasKey(row)
            && inMenus.Contains(row.Action) && !NotInTheRoll.Contains(row.Action));

        var dead = rows.Where(row => !WorksInTheRoll(row)).Select(row => row.Action.ToString()).Distinct().ToList();

        Assert.Empty(dead);
    }

    [Fact]
    public void TheRollsOwnActions_FollowTheOwnKeys_AlsoOneWithoutCtrl()
    {
        var rows = EditorKeyOverrides.Apply(EditorKeys.Defaults, new Dictionary<string, string> { ["Copy"] = "Ctrl+Alt+K", ["ZoomIn"] = "K" });

        Assert.Equal(EditorAction.Copy, RollEditorKeys.OwnActionOf(rows, "K", ctrl: true, shift: false, alt: true));
        Assert.Null(RollEditorKeys.OwnActionOf(rows, "C", ctrl: true, shift: false, alt: false));
        Assert.Equal(EditorAction.ZoomIn, RollEditorKeys.OwnActionOf(rows, "K", ctrl: false, shift: false, alt: false));
        Assert.Equal(EditorAction.ZoomOut, RollEditorKeys.OwnActionOf(rows, "OemMinus", ctrl: true, shift: false, alt: false));
        Assert.Null(RollEditorKeys.OwnActionOf(rows, "S", ctrl: true, shift: false, alt: false));
    }

    [Fact]
    public void TheShortcutsOfTheRollsOwnActions_SayTheOwnKeys()
    {
        var rows = EditorKeyOverrides.Apply(EditorKeys.Defaults, new Dictionary<string, string> { ["Copy"] = "Ctrl+Alt+K" });

        var captions = RollHelp.CtrlKeyRowsOf(rows).Select(line => line.Caption).ToList();

        Assert.Equal(["Ctrl+A", "Ctrl+Alt+K", "Ctrl+X", "Ctrl+V", "Ctrl+Up", "Ctrl+Down", "Ctrl+Plus", "Ctrl+Minus"], captions);
    }

    [Theory]
    [InlineData(EditorAction.GoToBar)]
    [InlineData(EditorAction.SongEnd)]
    [InlineData(EditorAction.ActiveVoice)]
    [InlineData(EditorAction.ClearBar)]
    [InlineData(EditorAction.RenameSong)]
    [InlineData(EditorAction.SelectionMode)]
    public void TheKeysOfTheFinding_ArePassedOn(EditorAction action) => Assert.True(RollEditorKeys.PassesOn(action));

    [Theory]
    [InlineData(EditorAction.BarStart, true)]
    [InlineData(EditorAction.SongEnd, true)]
    [InlineData(EditorAction.NextSection, true)]
    [InlineData(EditorAction.PreviousBar, true)]
    [InlineData(EditorAction.Dot, false)]
    [InlineData(EditorAction.Undo, false)]
    public void TheRollScrollsToTheCursor_AfterAMoveOnly(EditorAction action, bool expected) => Assert.Equal(expected, RollEditorKeys.MovesCursor(action));

    [Theory]
    [InlineData(".", EditorAction.Dot)]
    [InlineData("H", EditorAction.HalveLengths)]
    public void ALengthKeyPassedOn_ChangesTheNote_AsOneUndoStep(string key, EditorAction action)
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex("\\title \"Keys\" . \\track \"Guitar\" :4 3.6 r r r"), "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        var keys = new EditorKeyActions(screen, new EditorToolbar(screen));
        Beat First() => screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];

        Assert.True(RollEditorKeys.PassesOn(action));
        Assert.True(keys.Do(EditorKeys.Find(key, false, false)!, key).Success);
        Assert.True(action == EditorAction.Dot ? First().Dots == 1 : First().Duration == Duration.Eighth);
        screen.Undo();

        Assert.Equal((Duration.Quarter, 0), (First().Duration, (int)First().Dots));
    }

    [Theory]
    [InlineData("Prior", EditorAction.RollScrollBack)]
    [InlineData("Next", EditorAction.RollScrollOn)]
    public void PageUpAndPageDown_HaveRowsOfTheRoll_AndAreNotPassedOn(string key, EditorAction expected)
    {
        Assert.Equal(expected, EditorKeys.Find(key, false, false, EditorKeyScope.Roll)?.Action);
        Assert.False(RollEditorKeys.PassesOn(EditorKeys.Find(key, false, false)!.Action));
    }

    [Fact]
    public void ScrollByShownWidth_MovesOneScreenOnAndBack()
    {
        string bars = string.Concat(Enumerable.Repeat("r r r r | ", 40));
        var model = RollModel.Build(TestSongs.FromAlphaTex("\\title \"T\" . :4 0.6 2.6 3.6 0.6 | " + bars), 0, 0);
        var view = new RollViewport { Width = 848, Height = RollViewport.RulerHeight + 400 };
        view.SetSong(model.Time);
        long shown = view.VisibleTicks.To - view.VisibleTicks.From;

        view.ScrollByShownWidth(1);
        Assert.Equal(shown, view.ScrollTick);
        view.ScrollByShownWidth(-1);

        Assert.Equal(0, view.ScrollTick);
    }

    [Fact]
    public void AnOwnKeyOnPageUp_WinsOverTheScrollRow_WhichThenHasNoKey_UntilReset()
    {
        var overrides = new Dictionary<string, string> { ["RollZoomFit"] = "PageUp" };

        var rows = EditorKeyOverrides.Apply(EditorKeys.Defaults, overrides);
        EditorKey Row(EditorAction action) => rows.First(row => row.Action == action);

        Assert.Equal("PageUp", Row(EditorAction.RollZoomFit).Keys);
        Assert.False(EditorKeys.HasKey(Row(EditorAction.RollScrollBack)));
        Assert.Equal("PageDown", Row(EditorAction.RollScrollOn).Keys);

        new EditorKeyBindings(overrides).Reset(EditorAction.RollZoomFit);
        rows = EditorKeyOverrides.Apply(EditorKeys.Defaults, overrides);

        Assert.Equal("PageUp", Row(EditorAction.RollScrollBack).Keys);
    }

    [Fact]
    public void PageUpChosenOnTheSettingsPage_IsRefusedAsEveryTakenKey()
    {
        var bindings = new EditorKeyBindings([]);

        string? refusal = bindings.TrySet(EditorAction.RollZoomFit, KeyChord.Of("PageUp", false, false, false));

        Assert.Contains("Roll scroll back", refusal);
    }

    [Fact]
    public void TheRollsView_PassesOnByTheSharedList_AltToo_AndRenameIsRunForEveryKeyRow()
    {
        string roll = AppSource.Method(AppSource.File("PianoRollView.xaml.cs"), "private static bool HandleEditorKey(");

        Assert.Contains("RollEditorKeys.PassesOn(", roll);
        Assert.Contains("ModifierKeys.Alt", roll);
        Assert.Contains("RenameOpenSong();", AppSource.Method(AppSource.File("ViewModels", "EditorViewModel.cs"), "private bool RunKeyRow("));
    }

    // ----- Shift in the roll (SS-QB15-C08-B01) -----

    [Theory]
    [InlineData("OemPlus", EditorAction.ZoomIn)]
    [InlineData("OemMinus", EditorAction.ZoomOut)]
    [InlineData("Add", EditorAction.ZoomIn)]
    [InlineData("Subtract", EditorAction.ZoomOut)]
    public void CtrlShiftAndASign_ZoomTheRoll(string key, EditorAction expected) =>
        Assert.Equal(expected, RollEditorKeys.OwnActionOf(EditorKeys.Defaults, key, ctrl: true, shift: true, alt: false));

    [Theory]
    [InlineData("A")]
    [InlineData("C")]
    [InlineData("X")]
    [InlineData("V")]
    public void CtrlShiftAndALetter_DoesNotSelectCopyCutOrPaste(string key)
    {
        // Also after the Editor's own key there was moved away.
        EditorKey[] withoutTheKey = [.. EditorKeys.Defaults.Where(row => !(row.Ctrl && row.Shift && row.Keys == key))];

        Assert.Null(RollEditorKeys.OwnActionOf(EditorKeys.Defaults, key, ctrl: true, shift: true, alt: false));
        Assert.Null(RollEditorKeys.OwnActionOf(withoutTheKey, key, ctrl: true, shift: true, alt: false));
    }

    [Theory]
    [InlineData("OemPlus", EditorAction.RollOctaveUp)]
    [InlineData("OemMinus", EditorAction.RollOctaveDown)]
    public void ShiftAndASign_WithKeyboardPianoOn_MovesTheOctave(string key, EditorAction expected) =>
        Assert.Equal(expected, RollEditorKeys.RollRowOf(EditorKeys.Defaults, key, shift: true, isKeyboardPiano: true)?.Action);

    [Fact]
    public void ShiftAndEquals_WithKeyboardPianoOff_StaysShorterNote()
    {
        Assert.Null(RollEditorKeys.RollRowOf(EditorKeys.Defaults, "OemPlus", shift: true, isKeyboardPiano: false));
        Assert.Equal(EditorAction.ShorterNote, EditorKeys.Find(EditorKeys.Defaults, "OemPlus", ctrl: false, shift: true)?.Action);
    }

    [Theory]
    [InlineData("B")]
    [InlineData("S")]
    public void ShiftAndALetter_DoesNotChangeTheTool(string key) =>
        Assert.Null(RollEditorKeys.RollRowOf(EditorKeys.Defaults, key, shift: true, isKeyboardPiano: true));

    [Fact]
    public void AnOwnKeyWithCtrlShiftAndASign_WinsOverTheZoom()
    {
        IReadOnlyList<EditorKey> rows = [.. EditorKeys.Defaults, new EditorKey("+", true, true, EditorAction.ToggleLoop, "Play", "Loop")];

        Assert.Null(RollEditorKeys.OwnActionOf(rows, "OemPlus", ctrl: true, shift: true, alt: false));
        Assert.Equal(EditorAction.ToggleLoop, EditorKeys.Find(rows, "OemPlus", ctrl: true, shift: true)?.Action);
    }
}
