using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class EditorMenuTests
{
    // Two guitars; the first has a bar of three quarter notes (room for a dot or a rest) and a bar with a repeat end.
    private const string TwoGuitars =
        "\\title \"Menu\" . \\track \"Lead\" :4 2.6 3.6 3.6 | \\ro :4 0.6 2.5 2.4 3.5 | \\rc 2 :4 0.6 2.5 2.4 3.5 | \\track \"Bass\" :4 3.6 3.6 3.6 | :4 0.6 2.5 2.4 3.5 | :4 0.6 2.5 2.4 3.5 |";

    private static (EditorScreen Screen, EditorMenu Menu) Open(Func<EndingWindowState, int?>? askEnding = null)
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(TwoGuitars), "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        var toolbar = new EditorToolbar(screen);
        return (screen, new EditorMenu(screen, toolbar, new EditorKeyActions(screen, toolbar), askEnding: askEnding));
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
    public void TrackMenu_ResetMixerGivesTheTrackTheSongsOwnVolumeAndPan_AsOneUndoStep_AndSaysWhenThereIsNothingToReset()
    {
        var (screen, menu) = Open();
        var resetLine = () => Find(menu.Items(MenuTarget.Track), EditorMenuBar.ResetMixLine);
        var track = screen.Score.Tracks[0].PlaybackInfo;
        double ownVolume = track.Volume;
        double ownBalance = track.Balance;

        Assert.False(resetLine().Run!().Success);
        screen.Mixer.SetVolume(0, 25);
        screen.Mixer.SetPan(0, -50);
        Assert.NotEqual((ownVolume, ownBalance), (track.Volume, track.Balance));

        Assert.True(resetLine().Run!().Success);

        Assert.Equal((ownVolume, ownBalance), (track.Volume, track.Balance));
        Assert.Equal(1, screen.History.UndoSteps);
    }

    [Fact]
    public void Select_ANoteAnEmptySpotOfABeatAndARestGiveTheNoteMenu_AStaffTheTrackMenu_ElseNoMenu()
    {
        var (screen, menu) = Open();
        var beat = BeatAt(screen, 0, 1);

        Assert.Equal(MenuTarget.Note, menu.Select(HitOn(beat), 0));
        Assert.Equal((0, 1), (screen.Cursor.Bar, screen.Cursor.Beat));
        Assert.Single(screen.Selection.Items);

        screen.Selection.Clear();
        Assert.Equal(MenuTarget.Note, menu.Select(new Hit(0, StaffKind.Tab, beat, null, 3, null), 0));
        Assert.True(screen.Selection.IsEmpty);

        screen.Cursor.GoToBar(0);
        Assert.True(Find(menu.Items(MenuTarget.Note), "Rest").Run!().Success);
        screen.Selection.Clear();
        var rest = BeatAt(screen, 0, 0);
        Assert.Equal(MenuTarget.Note, menu.Select(new Hit(0, StaffKind.Tab, rest, null, 3, null), 0));
        Assert.Equal([new SelectedItem(BeatPosition.Of(rest), null)], screen.Selection.Items);

        Assert.Equal(MenuTarget.Track, menu.Select(null, 1));
        Assert.Equal(1, screen.Cursor.Track);
        Assert.Null(menu.Select(null, null));
    }

    private const string TwoVoices = "\\title \"Voices\" . :4 1.6 2.6 3.6 4.6 | 1.6 2.6 3.6 4.6 | \\voice 5.5 6.5 7.5 8.5 | r r r r |";

    private static (EditorScreen Screen, EditorMenu Menu, EditorKeyActions Keys) OpenTwoVoices()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(TwoVoices), "", SongPlace.New, [], []));
        var toolbar = new EditorToolbar(screen);
        var keys = new EditorKeyActions(screen, toolbar);
        return (screen, new EditorMenu(screen, toolbar, keys), keys);
    }

    private static Beat VoiceBeat(EditorScreen screen, int bar, int voice, int beat) => screen.Score.Tracks[0].Staves[0].Bars[bar].Voices[voice].Beats[beat];

    [Fact]
    public void Select_ANoteOfAnotherVoice_PutsTheCursorInThatVoice()
    {
        var (screen, menu, _) = OpenTwoVoices();

        menu.Select(HitOn(VoiceBeat(screen, 0, 1, 2)), 0);

        Assert.Equal(new BeatPosition(0, 0, 0, 1, 2), screen.Cursor.Position);

        menu.Select(HitOn(VoiceBeat(screen, 0, 0, 3)), 0);

        Assert.Equal(new BeatPosition(0, 0, 0, 0, 3), screen.Cursor.Position);
    }

    [Fact]
    public void Select_ARestOfVoice2_ThenPaste_PutsTheCopiedNoteThere()
    {
        var (screen, menu, keys) = OpenTwoVoices();
        screen.Selection.SelectBeat(VoiceBeat(screen, 0, 0, 0));
        Assert.True(keys.Do(EditorAction.Copy).Success);
        screen.Selection.Clear();

        menu.Select(new Hit(1, StaffKind.Tab, VoiceBeat(screen, 1, 1, 2), null, 5, null), 0);
        screen.Selection.Clear();
        Assert.True(keys.Do(EditorAction.Paste).Success);

        Assert.Equal(1, (int)Assert.Single(VoiceBeat(screen, 1, 1, 2).Notes).Fret);
        Assert.Equal(1, (int)VoiceBeat(screen, 0, 0, 0).Notes[0].Fret);
    }

    [Fact]
    public void MoveTo_AsPlayingDoes_LeavesTheActiveVoiceAsItWas()
    {
        var (screen, _, _) = OpenTwoVoices();
        screen.Cursor.SetVoice(2);

        screen.Cursor.MoveTo(VoiceBeat(screen, 1, 0, 0), StaffKind.Tab, null, null);

        Assert.Equal(1, screen.Cursor.ActiveVoice);
    }

    [Fact]
    public void Select_ANoteThatIsAlreadySelectedKeepsTheWholeSelection()
    {
        var (screen, menu) = Open();
        screen.Selection.SelectRange(BeatAt(screen, 0, 0), BeatAt(screen, 0, 2));

        menu.Select(HitOn(BeatAt(screen, 0, 1)), 0);

        Assert.Equal(3, screen.Selection.Items.Count);

        menu.Select(new Hit(0, StaffKind.Tab, BeatAt(screen, 0, 1), null, 3, null), 0);

        Assert.Equal(3, screen.Selection.Items.Count);
    }

    [Fact]
    public void TargetAtCursor_IsTheNoteMenuOnAnyBeat_AndTheTrackMenuAtTheEnd_AndItHasTheLinesOfARightClick()
    {
        var (screen, menu) = Open();
        Assert.Equal(MenuTarget.Note, menu.TargetAtCursor());
        Assert.Equal(Labels(menu.Items(menu.Select(HitOn(BeatAt(screen, 0, 0)), 0)!.Value)), Labels(menu.Items(menu.TargetAtCursor())));

        screen.Cursor.StringUp();
        Assert.Equal(MenuTarget.Note, menu.TargetAtCursor());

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
    public void NoteMenu_HasEveryNoteActionWithItsKey_AndTheBarAndTrackSubmenus()
    {
        var (_, menu) = Open();
        var items = menu.Items(MenuTarget.Note);

        Assert.Equal(
            ["Cut", "Copy", "Paste", "Delete", "Select all", "Shorter note", "Longer note", "Rest", "Tie", "Dot", "Triplet", "Lengths", "Insert mode", "Accidental", "Loop these bars", "Clear the loop", "Bar", "Track"],
            items.Select(item => item.Label));
        Assert.Equal(["Spell sharp", "Spell flat", "Spell natural", "Spell automatic"], Find(items, "Accidental").Children!.Select(item => item.Label));
        Assert.Equal(["Select bar", "Insert bar before", "Insert bar after…", "Delete bar", "Clear bar", "Ending…", "Time signature…", "Key signature…", "Tempo…", "Repeat…"], Find(items, "Bar").Children!.Select(item => item.Label));
        Assert.Contains("Rename track…", Find(items, "Track").Children!.Select(item => item.Label));
        Assert.All(items.Where(item => item.Action is not null), item => Assert.Equal(EditorKeys.ShortcutOf(item.Action!.Value), item.Shortcut));
        Assert.Equal("Ctrl+X", Find(items, "Cut").Shortcut);
        Assert.Equal("T", Find(items, "Triplet").Shortcut);
    }

    [Fact]
    public void MenuLines_SaySameWordsAsTheMenuBar_ForEveryActionTheyShare()
    {
        var (_, menu) = Open();
        var barLabels = EditorMenuBar.Menus.SelectMany(barMenu => barMenu.Lines).Where(item => item.Action is not null).GroupBy(item => item.Action!.Value).ToDictionary(group => group.Key, group => group.First().Label);
        var lines = Flat(menu.Items(MenuTarget.Note)).Where(entry => entry.Action is not null).ToList();

        Assert.NotEmpty(lines);
        Assert.All(lines, entry => Assert.Equal(barLabels[entry.Action!.Value], entry.Label));
    }

    private static IEnumerable<MenuEntry> Flat(IReadOnlyList<MenuEntry> items) =>
        items.SelectMany(item => new[] { item }.Concat(Flat(item.Children ?? [])));

    [Theory]
    [InlineData(0, "Cut")]
    [InlineData(0, "Delete")]
    [InlineData(0, "Rest")]
    [InlineData(2, "Tie")]
    [InlineData(0, "Dot")]
    [InlineData(0, "Triplet")]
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

    /// <summary>A sign that says what the key says anyway leaves the note's name in the saved file as it was, so the note itself is looked at.</summary>
    [Theory]
    [InlineData("Spell sharp", NoteAccidentalMode.ForceSharp)]
    [InlineData("Spell flat", NoteAccidentalMode.ForceFlat)]
    [InlineData("Spell natural", NoteAccidentalMode.ForceNatural)]
    public void SpellLine_FixesTheSignOfTheNoteInOneStep_AndUndoRestoresIt(string label, NoteAccidentalMode sign)
    {
        var (screen, menu) = Open();
        var before = EditTestHelper.SavedContent(screen.Score);

        var result = Find(menu.Items(MenuTarget.Note), "Accidental", label).Run!();

        Assert.True(result.Success, result.Message);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.Equal(sign, Assert.Single(BeatAt(screen, 0, 0).Notes).AccidentalMode);
        Assert.True(screen.Undo().Success);
        Assert.Equal(NoteAccidentalMode.Default, Assert.Single(BeatAt(screen, 0, 0).Notes).AccidentalMode);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void Spell_OnABarSelectionSpellsEveryNoteOfTheBar_NotOnlyTheCursorsNote()
    {
        var (screen, menu) = Open();
        screen.Selection.SelectBars(screen.Score, 0, 0, 1, 1);
        var barNotes = Enumerable.Range(0, 4).SelectMany(beat => BeatAt(screen, 1, beat).Notes).ToList();
        // The bar holds natural notes only: under Spell sharp each of them loses the flat sign it was given.
        barNotes.ForEach(note => note.AccidentalMode = NoteAccidentalMode.ForceFlat);
        var before = EditTestHelper.SavedContent(screen.Score);

        var result = Find(menu.Items(MenuTarget.Note), "Accidental", "Spell sharp").Run!();

        Assert.True(result.Success, result.Message);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.NotEqual(before, EditTestHelper.SavedContent(screen.Score));
        Assert.Equal(4, barNotes.Count);
        Assert.All(barNotes, note => Assert.Equal(NoteAccidentalMode.Default, note.AccidentalMode));
    }

    [Fact]
    public void NoteMenu_ATiedNoteOffersUntie_AndATripletOffersRemove()
    {
        var (screen, menu) = Open();
        screen.Cursor.NextBeat();
        screen.Cursor.NextBeat();
        Find(menu.Items(MenuTarget.Note), "Tie").Run!();
        Assert.Equal("Untie", Find(menu.Items(MenuTarget.Note), "Untie").Label);
        Assert.True(Find(menu.Items(MenuTarget.Note), "Untie").Run!().Success);
        Assert.Equal("Tie", Find(menu.Items(MenuTarget.Note), "Tie").Label);

        (screen, menu) = Open();
        Find(menu.Items(MenuTarget.Note), "Triplet").Run!();
        Assert.True(Find(menu.Items(MenuTarget.Note), "Remove triplet").Run!().Success);
    }

    [Fact]
    public void BarMenu_AddOpensTheSidePanelFieldsAndEndingAsksForTheTicks()
    {
        var (screen, menu) = Open(_ => 1);
        screen.Cursor.GoToBar(1);
        var items = menu.Items(MenuTarget.Bar);

        Assert.Equal(PanelField.TimeSignature, Find(items, "Time signature…").Opens);
        Assert.Equal(PanelField.Key, Find(items, "Key signature…").Opens);
        Assert.Equal(PanelField.Tempo, Find(items, "Tempo…").Opens);
        Assert.Equal(PanelField.Repeat, Find(items, "Repeat…").Opens);

        var before = EditTestHelper.SavedContent(screen.Score);
        Assert.True(Find(items, "Ending…").Run!().Success);
        Assert.Equal(1, screen.Score.MasterBars[1].AlternateEndings);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void BarMenu_EndingPutsTheTicksOnEverySelectedBar_AndCancelChangesNothing()
    {
        int? answer = null;
        var (screen, menu) = Open(_ => answer);
        screen.Selection.SelectBars(screen.Score, 0, 0, 1, 2);
        Assert.True(Find(menu.Items(MenuTarget.Bar), "Ending…").Run!().Success);
        Assert.Equal(0, screen.History.UndoSteps);

        answer = 1;
        Assert.True(Find(menu.Items(MenuTarget.Bar), "Ending…").Run!().Success);

        Assert.Equal([0, 1, 1], screen.Score.MasterBars.Select(masterBar => (int)masterBar.AlternateEndings));
        Assert.Equal(1, screen.History.UndoSteps);
    }

    [Theory]
    [InlineData("Insert bar before", 4)]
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
    public void BarMenu_InsertBarAfterAsksHowManyAndPutsThatManyEmptyBarsAfterTheCursorsBarInEveryTrack_InOneUndoStep()
    {
        var (screen, _) = Open();
        var toolbar = new EditorToolbar(screen);
        var menu = new EditorMenu(screen, toolbar, new EditorKeyActions(screen, toolbar), askBarCount: () => 2);
        screen.Cursor.GoToBar(0);
        var before = EditTestHelper.SavedContent(screen.Score);
        int steps = screen.History.UndoSteps;
        var line = Find(menu.Items(MenuTarget.Bar), "Insert bar after…");

        Assert.Equal("Alt+Insert", line.Shortcut);
        Assert.True(line.Run!().Success);

        Assert.Equal(5, screen.Score.MasterBars.Count);
        Assert.Equal(steps + 1, screen.History.UndoSteps);
        Assert.All(screen.Score.Tracks, track =>
        {
            Assert.Equal(5, track.Staves[0].Bars.Count);
            Assert.Contains(track.Staves[0].Bars[0].Voices[0].Beats, beat => beat.Notes.Count > 0);
            Assert.All(track.Staves[0].Bars[1].Voices[0].Beats, beat => Assert.True(beat.IsRest));
            Assert.All(track.Staves[0].Bars[2].Voices[0].Beats, beat => Assert.True(beat.IsRest));
            Assert.Contains(track.Staves[0].Bars[3].Voices[0].Beats, beat => beat.Notes.Count > 0);
        });
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void BarMenu_InsertBarAfterTheLastBarAddsAtTheEnd_AndCancellingTheBoxChangesNothing()
    {
        var (screen, _) = Open();
        var toolbar = new EditorToolbar(screen);
        int? answer = null;
        var menu = new EditorMenu(screen, toolbar, new EditorKeyActions(screen, toolbar), askBarCount: () => answer);
        screen.Cursor.GoToBar(2);
        var before = EditTestHelper.SavedContent(screen.Score);
        int steps = screen.History.UndoSteps;

        Assert.True(Find(menu.Items(MenuTarget.Bar), "Insert bar after…").Run!().Success);
        Assert.Equal(3, screen.Score.MasterBars.Count);
        Assert.Equal(steps, screen.History.UndoSteps);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));

        answer = 1;
        Assert.True(Find(menu.Items(MenuTarget.Bar), "Insert bar after…").Run!().Success);
        Assert.Equal(4, screen.Score.MasterBars.Count);
        Assert.Equal(steps + 1, screen.History.UndoSteps);
    }

    [Theory]
    [InlineData("1", "")]
    [InlineData(" 12 ", "")]
    [InlineData("999", "")]
    [InlineData("0", "Type a number from 1 to 999.")]
    [InlineData("-3", "Type a number from 1 to 999.")]
    [InlineData("1000", "Type a number from 1 to 999.")]
    [InlineData("two", "Type a number from 1 to 999.")]
    [InlineData("", "Type a number from 1 to 999.")]
    public void CheckBarCount_AcceptsOneToNinetyNineHundredNinetyNine(string text, string expected)
    {
        Assert.Equal(expected, EditorMenu.CheckBarCount(text));
    }

    [Fact]
    public void BarMenu_DeleteBarOnEveryBarSelectedClearsTheFirstBarWithoutAMessage_InOneUndoStep()
    {
        var (screen, menu) = Open();
        screen.Selection.SelectBars(screen.Score, 0, 1, 0, 2);
        var before = EditTestHelper.SavedContent(screen.Score);

        var result = Find(menu.Items(MenuTarget.Bar), "Delete bar").Run!();

        Assert.True(result.Success);
        Assert.Equal("", result.Message);
        Assert.Single(screen.Score.MasterBars);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Score.Tracks.SelectMany(track => track.Staves[0].Bars[0].Voices[0].Beats).All(beat => beat.IsRest));
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void BarMenu_DeleteBarOnASelectionTakesOutEveryBarFromItsFirstToItsLast_InOneUndoStep()
    {
        var (screen, menu) = Open();
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 1);
        var before = EditTestHelper.SavedContent(screen.Score);

        Assert.True(Find(menu.Items(MenuTarget.Bar), "Delete bar").Run!().Success);

        Assert.Single(screen.Score.MasterBars);
        Assert.Equal(1, screen.History.UndoSteps);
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
    [InlineData("Delete track…")]
    [InlineData("Duplicate track")]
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
    public void TrackMenu_MuteAndSolo_SwitchTheMixer_WithoutAnUndoStep()
    {
        var (screen, menu) = Open();

        Assert.True(Find(menu.Items(MenuTarget.Track), "Mute track").Run!().Success);
        Assert.True(screen.Mixer.IsMuted(screen.Cursor.Track));
        Assert.True(Find(menu.Items(MenuTarget.Track), "Unmute track").Run!().Success);
        Assert.True(Find(menu.Items(MenuTarget.Track), "Solo track").Run!().Success);

        Assert.False(screen.Mixer.IsMuted(screen.Cursor.Track));
        Assert.True(screen.Mixer.IsSoloed(screen.Cursor.Track));
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void TrackMenu_DeleteTrackAsksOnceByName_AndNoDeletesNothing()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(TwoGuitars), "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        var toolbar = new EditorToolbar(screen);
        var questions = new List<string>();
        bool answer = false;
        var menu = new EditorMenu(screen, toolbar, new EditorKeyActions(screen, toolbar), question =>
        {
            questions.Add(question);
            return answer;
        });
        var delete = Find(menu.Items(MenuTarget.Track), "Delete track…");

        Assert.True(delete.Run!().Success);
        Assert.Equal(2, screen.Score.Tracks.Count);
        Assert.Equal(["Delete the track Lead? Undo also brings it back."], questions);

        answer = true;
        Assert.True(delete.Run!().Success);
        Assert.Equal(["Bass"], screen.Score.Tracks.Select(track => track.Name));
        Assert.Equal(2, questions.Count);
    }

    [Fact]
    public void TrackMenu_RenameTuningAndCapoOpenTheirFields()
    {
        var (_, menu) = Open();
        var items = menu.Items(MenuTarget.Track);

        Assert.Equal(PanelField.TrackName, Find(items, "Rename track…").Opens);
        Assert.Equal(PanelField.Tuning, Find(items, "Tuning…").Opens);
        Assert.Equal(PanelField.Capo, Find(items, "Capo").Opens);
    }

    [Fact]
    public void ContextMenuKeys_AreTheMenuKeyAndShiftF10()
    {
        Assert.Equal(EditorAction.ContextMenu, EditorKeys.Find("Apps", false, false)?.Action);
        Assert.Equal(EditorAction.ContextMenu, EditorKeys.Find("F10", false, true)?.Action);
        Assert.Null(EditorKeys.Find("F10", false, false));
    }

    // Ten bars of four quarter notes at 120 beats per minute (2000 ms a bar); the frets of a bar are its number.
    private static readonly string TenBars =
        "\\title \"Ten\" . \\tempo 120 :4 " + string.Join(" | ", Enumerable.Range(1, 10).Select(bar => $"{bar}.6 {bar}.6 {bar}.6 {bar}.6")) + " |";

    private const double InBarNine = 8 * 2000 + 10;

    private static EditorScreen OpenTenBars()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(TenBars), "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        return screen;
    }

    /// <summary>A right-click in bar 3 beside the note heads: the cursor goes there and nothing is selected.</summary>
    private static Hit BesideTheNotesOfBarThree(EditorScreen screen) => new(0, StaffKind.Tab, BeatAt(screen, 2, 0), null, 1, 43);

    private static List<double> FirstFrets(EditorScreen screen) =>
        [.. screen.Score.Tracks[0].Staves[0].Bars.Select(bar => bar.Voices[0].Beats[0].Notes[0].Fret)];

    [Fact]
    public void DeleteBar_DeletesTheClickedBar_AlsoAfterTheCursorWentOn()
    {
        var screen = OpenTenBars();
        var toolbar = new EditorToolbar(screen);
        var menu = new EditorMenu(screen, toolbar, new EditorKeyActions(screen, toolbar));
        var items = menu.Items(menu.Select(BesideTheNotesOfBarThree(screen), 0)!.Value);
        screen.Cursor.GoToBar(8);

        Assert.True(Find(items, "Bar", "Delete bar").Run!().Success);

        Assert.Equal([1d, 2d, 4d, 5d, 6d, 7d, 8d, 9d, 10d], FirstFrets(screen));
    }

    [Fact]
    public void TheTempoWindow_OpensForTheClickedBar_WhileTheSongPlaysAndTheCursorIsHeld()
    {
        using var folder = new TempFolder("menuhold");
        var screen = OpenTenBars();
        using var transport = new EditorTransport(screen);
        var toolbar = new EditorToolbar(screen);
        string asked = "";
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request =>
        {
            asked = request.Preview(request.Values);
            return null;
        });
        var menu = new EditorMenu(screen, toolbar, new EditorKeyActions(screen, toolbar), null, runner);
        transport.Begin();

        using var hold = transport.HoldCursor();
        var items = menu.Items(menu.Select(BesideTheNotesOfBarThree(screen), 0)!.Value);
        transport.Tick(InBarNine);
        Assert.True(Find(items, "Bar", "Tempo…").Run!().Success);

        Assert.StartsWith("Bar 3:", asked);
    }

    [Fact]
    public void ToolsSubmenu_ListsTheToolsByGroupWithTheirKeys_AndRunsOneAsOneUndoStep()
    {
        using var folder = new TempFolder("tools");
        var (screen, plain) = Open();
        var toolbar = new EditorToolbar(screen);
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values);
        var menu = new EditorMenu(screen, toolbar, new EditorKeyActions(screen, toolbar), null, runner, ToolTestSamples.Registry());
        int bars = screen.Score.MasterBars.Count;

        var insert = Find(menu.Items(MenuTarget.Note), "Tools", "Bars", "Insert bar…");
        Assert.Equal("F5", insert.Shortcut);
        Assert.Equal("Mark", Find(menu.Items(MenuTarget.Note), "Tools", "Marks", "Mark").Label);
        Assert.False(insert.Run!().Success);
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        Assert.True(insert.Run!().Success);

        Assert.Equal(bars + 1, screen.Score.MasterBars.Count);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.DoesNotContain("Tools", Labels(plain.Items(MenuTarget.Note)));
    }

    [Theory]
    [InlineData(SelectionMode.New, "2")]
    [InlineData(SelectionMode.Add, "1,2")]
    [InlineData(SelectionMode.Subtract, "1")]
    public void SelectBar_JoinsTheSelectionAsTheSwitchSays(SelectionMode mode, string expected)
    {
        var (screen, menu) = Open();
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, mode == SelectionMode.Subtract ? 1 : 0);
        screen.Selection.Mode = mode;
        screen.Cursor.GoToBar(1);

        Assert.True(Find(menu.Items(MenuTarget.Bar), "Select bar").Run!().Success);

        var bars = screen.Selection.Items.Select(item => item.Position.Bar + 1).Distinct().Order();
        Assert.Equal(expected, string.Join(",", bars));
    }

    [Fact]
    public void RightClickOnANote_OffersTextBeforeTheChordNameLines()
    {
        using var folder = new TempFolder("menutext");
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(TwoGuitars), "", SongPlace.New, [], []));
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values);
        var menu = new EditorMenu(screen, new EditorToolbar(screen), new EditorKeyActions(screen, new EditorToolbar(screen)), null, runner);

        var labels = menu.Items(MenuTarget.Note).Select(item => item.Label).ToList();

        int text = labels.IndexOf("Text…");
        Assert.True(text >= 0, string.Join(", ", labels));
        Assert.Equal(["Text…", "Chord name…", "Chord box…", "Lyrics…"], labels.Skip(text).Take(4));
    }
}
