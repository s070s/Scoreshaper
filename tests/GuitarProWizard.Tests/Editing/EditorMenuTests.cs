using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class EditorMenuTests
{
    // Two guitars; the first has a bar of three quarter notes (room for a dot or a rest) and a bar with a repeat end.
    private const string TwoGuitars =
        "\\title \"Menu\" . \\track \"Lead\" :4 2.6 3.6 3.6 | \\ro :4 0.6 2.5 2.4 3.5 | \\rc 2 :4 0.6 2.5 2.4 3.5 | \\track \"Bass\" :4 3.6 3.6 3.6 | :4 0.6 2.5 2.4 3.5 | :4 0.6 2.5 2.4 3.5 |";

    private static (EditorScreen Screen, EditorMenu Menu) Open()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(TwoGuitars), "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        var toolbar = new EditorToolbar(screen);
        return (screen, new EditorMenu(screen, toolbar, new EditorKeyActions(screen, toolbar)));
    }

    private static MenuEntry Find(IReadOnlyList<MenuEntry> items, params string[] path)
    {
        var entry = items.Single(item => item.Label == path[0]);
        return path.Length == 1 ? entry : Find(entry.Children!, path[1..]);
    }

    private static IEnumerable<string> Labels(IReadOnlyList<MenuEntry> items) =>
        items.SelectMany(item => new[] { item.Label }.Concat(Labels(item.Children ?? [])));

    private static Beat BeatAt(EditorScreen screen, int bar, int beat) => screen.Score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[beat];

    private static Hit HitOn(Beat beat) => new(0, StaffKind.Tab, beat, beat.Notes[0], (int)beat.Notes[0].String, (int)beat.Notes[0].RealValue);

    [Fact]
    public void Select_ANoteGivesTheNoteMenu_AnEmptySpotTheBarMenu_AStaffTheTrackMenu_ElseNoMenu()
    {
        var (screen, menu) = Open();
        var beat = BeatAt(screen, 0, 1);

        Assert.Equal(MenuTarget.Note, menu.Select(HitOn(beat), 0));
        Assert.Equal((0, 1), (screen.Cursor.Bar, screen.Cursor.Beat));
        Assert.Single(screen.Selection.Items);

        Assert.Equal(MenuTarget.Bar, menu.Select(new Hit(0, StaffKind.Tab, beat, null, 3, null), 0));
        Assert.True(screen.Selection.IsEmpty);

        Assert.Equal(MenuTarget.Track, menu.Select(null, 1));
        Assert.Equal(1, screen.Cursor.Track);
        Assert.Null(menu.Select(null, null));
    }

    [Fact]
    public void Select_ANoteThatIsAlreadySelectedKeepsTheWholeSelection()
    {
        var (screen, menu) = Open();
        screen.Selection.SelectRange(BeatAt(screen, 0, 0), BeatAt(screen, 0, 2));

        menu.Select(HitOn(BeatAt(screen, 0, 1)), 0);

        Assert.Equal(3, screen.Selection.Items.Count);
    }

    [Fact]
    public void TargetAtCursor_IsTheNoteOrRestTheBarWhenTheCursorIsOnAnEmptyStringAndTheTrackAtTheEnd()
    {
        var (screen, menu) = Open();
        Assert.Equal(MenuTarget.Note, menu.TargetAtCursor());

        screen.Cursor.StringUp();
        Assert.Equal(MenuTarget.Bar, menu.TargetAtCursor());

        screen.Selection.SelectBeat(BeatAt(screen, 0, 0));
        Assert.Equal(MenuTarget.Note, menu.TargetAtCursor());

        screen.Selection.Clear();
        screen.Cursor.LastItem();
        screen.Cursor.NextBeat();
        Assert.Equal(MenuTarget.Track, menu.TargetAtCursor());
    }

    [Fact]
    public void EveryLabelIsOneToThreePlainWords_WithNoAccessKeyUnderscore()
    {
        var (_, menu) = Open();

        foreach (var target in Enum.GetValues<MenuTarget>())
        {
            Assert.All(Labels(menu.Items(target)), label =>
            {
                Assert.DoesNotContain('_', label);
                Assert.InRange(label.Split(' ').Length, 1, 3);
            });
        }
    }

    [Fact]
    public void NoteMenu_HasItsActionsAndAnAddSubmenuWithRestTieDotTupletAndAccidental()
    {
        var (_, menu) = Open();
        var items = menu.Items(MenuTarget.Note);

        Assert.Equal(["Cut", "Copy", "Paste", "Delete", "Add"], items.Select(item => item.Label));
        Assert.Equal(["Rest", "Tie", "Dot", "Tuplet", "Accidental"], Find(items, "Add").Children!.Select(item => item.Label));
        Assert.Equal(["Sharp", "Flat", "Natural", "Automatic"], Find(items, "Add", "Accidental").Children!.Select(item => item.Label));
        Assert.Equal("Ctrl+X", Find(items, "Cut").Shortcut);
        Assert.Equal("T", Find(items, "Add", "Tuplet").Shortcut);
    }

    [Theory]
    [InlineData(0, "Cut")]
    [InlineData(0, "Delete")]
    [InlineData(0, "Add", "Rest")]
    [InlineData(2, "Add", "Tie")]
    [InlineData(0, "Add", "Dot")]
    [InlineData(0, "Add", "Tuplet")]
    [InlineData(2, "Add", "Accidental", "Sharp")]
    [InlineData(2, "Add", "Accidental", "Flat")]
    [InlineData(0, "Add", "Accidental", "Natural")]
    public void NoteMenuLine_EditsTheSongInOneStep_AndUndoRestoresIt(int beat, params string[] path)
    {
        var (screen, menu) = Open();
        for (int moved = 0; moved < beat; moved++)
        {
            screen.Cursor.NextBeat();
        }

        var before = EditTestHelper.SavedContent(screen.Score);
        var result = Find(menu.Items(MenuTarget.Note), path).Run!();

        Assert.True(result.Success, result.Message);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.NotEqual(before, EditTestHelper.SavedContent(screen.Score));
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void NoteMenu_ATiedNoteOffersUntie_AndATupletOffersRemove()
    {
        var (screen, menu) = Open();
        screen.Cursor.NextBeat();
        screen.Cursor.NextBeat();
        Find(menu.Items(MenuTarget.Note), "Add", "Tie").Run!();
        Assert.Equal("Untie", Find(menu.Items(MenuTarget.Note), "Add", "Untie").Label);
        Assert.True(Find(menu.Items(MenuTarget.Note), "Add", "Untie").Run!().Success);
        Assert.Equal("Tie", Find(menu.Items(MenuTarget.Note), "Add", "Tie").Label);

        (screen, menu) = Open();
        Find(menu.Items(MenuTarget.Note), "Add", "Tuplet").Run!();
        Assert.True(Find(menu.Items(MenuTarget.Note), "Add", "Remove tuplet").Run!().Success);
    }

    [Fact]
    public void BarMenu_AddOpensTheSidePanelFieldsAndEndingMakesAnEnding()
    {
        var (screen, menu) = Open();
        screen.Cursor.GoToBar(1);
        var items = menu.Items(MenuTarget.Bar);

        Assert.Equal(["Time", "Key", "Tempo", "Repeat", "Ending"], Find(items, "Add").Children!.Select(item => item.Label));
        Assert.Equal(
            [PanelField.TimeSignature, PanelField.Key, PanelField.Tempo, PanelField.Repeat],
            Find(items, "Add").Children!.Take(4).Select(item => item.Opens!.Value));

        var before = EditTestHelper.SavedContent(screen.Score);
        Assert.True(Find(items, "Add", "Ending").Run!().Success);
        Assert.Equal(1, screen.Score.MasterBars[1].AlternateEndings);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void BarMenu_ABarWithAnEndingSaysRemoveEnding_AndRemovesItInOneUndoStep()
    {
        var (screen, menu) = Open();
        screen.Cursor.GoToBar(1);
        var plain = EditTestHelper.SavedContent(screen.Score);
        Assert.True(Find(menu.Items(MenuTarget.Bar), "Add", "Ending").Run!().Success);
        var withEnding = EditTestHelper.SavedContent(screen.Score);
        int steps = screen.History.UndoSteps;

        var items = menu.Items(MenuTarget.Bar);
        Assert.Equal(["Time", "Key", "Tempo", "Repeat", "Remove ending"], Find(items, "Add").Children!.Select(item => item.Label));
        Assert.True(Find(items, "Add", "Remove ending").Run!().Success);

        Assert.Equal(0, screen.Score.MasterBars[1].AlternateEndings);
        Assert.Equal(plain, EditTestHelper.SavedContent(screen.Score));
        Assert.Equal(steps + 1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.Equal(1, screen.Score.MasterBars[1].AlternateEndings);
        Assert.Equal(withEnding, EditTestHelper.SavedContent(screen.Score));
    }

    [Theory]
    [InlineData("Insert bar", 4)]
    [InlineData("Delete bar", 2)]
    public void BarMenu_InsertAndDeleteChangeTheBarCount_AndUndoRestoresIt(string label, int expectedBars)
    {
        var (screen, menu) = Open();
        screen.Cursor.GoToBar(1);
        var before = EditTestHelper.SavedContent(screen.Score);

        Assert.True(Find(menu.Items(MenuTarget.Bar), label).Run!().Success);

        Assert.Equal(expectedBars, screen.Score.MasterBars.Count);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void BarMenu_SelectBarSelectsItsBeats()
    {
        var (screen, menu) = Open();
        screen.Cursor.GoToBar(1);

        Assert.True(Find(menu.Items(MenuTarget.Bar), "Select bar").Run!().Success);

        Assert.Equal(4, screen.Selection.Items.Count);
    }

    [Fact]
    public void TrackMenu_HidesOneStaffOfTheTrack_AndUndoShowsItAgain()
    {
        var (screen, menu) = Open();
        screen.Cursor.SwitchStaff();
        var staff = screen.Score.Tracks[0].Staves[0];
        var items = menu.Items(MenuTarget.Track);
        Assert.Equal(["Staff only", "Tab only", "Staff and tab"], Find(items, "Show").Children!.Select(item => item.Label));
        var before = EditTestHelper.SavedContent(screen.Score);

        Assert.True(Find(items, "Show", "Tab only").Run!().Success);

        Assert.Equal((false, true), (staff.ShowStandardNotation, staff.ShowTablature));
        Assert.Equal(StaffKind.Tab, screen.Cursor.Kind);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.Equal((true, true), (staff.ShowStandardNotation, staff.ShowTablature));
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Theory]
    [InlineData("Move down")]
    [InlineData("Delete track")]
    public void TrackMenu_MovesAndDeletesTheTrack_AndUndoRestoresIt(string label)
    {
        var (screen, menu) = Open();
        var before = EditTestHelper.SavedContent(screen.Score);

        Assert.True(Find(menu.Items(MenuTarget.Track), label).Run!().Success);

        Assert.NotEqual(before, EditTestHelper.SavedContent(screen.Score));
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void TrackMenu_RenameTuningAndCapoOpenTheirFields()
    {
        var (_, menu) = Open();
        var items = menu.Items(MenuTarget.Track);

        Assert.Equal(PanelField.TrackName, Find(items, "Rename").Opens);
        Assert.Equal(PanelField.Tuning, Find(items, "Tuning").Opens);
        Assert.Equal(PanelField.Capo, Find(items, "Capo").Opens);
    }

    [Fact]
    public void ContextMenuKeys_AreTheMenuKeyAndShiftF10()
    {
        Assert.Equal(EditorAction.ContextMenu, EditorKeys.Find("Apps", false, false)?.Action);
        Assert.Equal(EditorAction.ContextMenu, EditorKeys.Find("F10", false, true)?.Action);
        Assert.Null(EditorKeys.Find("F10", false, false));
    }
}
