using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Help;

namespace GuitarProWizard.Tests.Editing;

public class EditorKeysTests
{
    // One guitar: a bar of three quarter notes (room for a fourth) and a full bar.
    private const string OneGuitar =
        "\\title \"Keys\" . \\track \"Guitar\" :4 3.6 3.6 3.6 | :4 0.6 2.5 2.4 3.5 | :4 0.6 2.5 2.4 3.5 |";

    private static (EditorScreen Screen, EditorKeyActions Keys) Open()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(OneGuitar), "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        return (screen, new EditorKeyActions(screen, new EditorToolbar(screen)));
    }

    private static EditResult Press(EditorKeyActions keys, string key, bool ctrl = false, bool shift = false)
    {
        var row = EditorKeys.Find(key, ctrl, shift);
        Assert.NotNull(row);
        return keys.Do(row, key);
    }

    private static Beat BeatAt(EditorScreen screen, int bar, int beat) => screen.Score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[beat];

    [Theory]
    [InlineData("OemPlus", true, true, EditorAction.ZoomIn)]
    [InlineData("Add", true, false, EditorAction.ZoomIn)]
    [InlineData("OemMinus", true, true, EditorAction.ZoomOut)]
    [InlineData("OemMinus", true, false, EditorAction.ZoomOut)]
    [InlineData("PageDown", true, true, EditorAction.SlowerPlay)]
    [InlineData("PageUp", true, true, EditorAction.FasterPlay)]
    [InlineData("PageDown", true, false, EditorAction.NextBar)]
    public void Find_CtrlPlusAndMinusZoomWithOrWithoutShift_AndSpeedHasItsOwnKeys(string key, bool ctrl, bool shift, EditorAction expected)
    {
        Assert.Equal(expected, EditorKeys.Find(key, ctrl, shift)?.Action);
    }

    [Fact]
    public void ARowWithoutAKey_ShowsNoWords_AndIsLeftOutOfTheHelpText()
    {
        Assert.Equal("", EditorKeys.ShortcutOf(EditorAction.SplitPianoRoll));
        Assert.Equal("Piano roll under the score", EditorKeys.WithKey("Piano roll under the score", EditorAction.SplitPianoRoll));
        Assert.DoesNotContain("No key", EditorTestParts.KeyListText());
        Assert.DoesNotContain("Piano roll under the score (split view)", EditorTestParts.KeyListText());
    }

    [Fact]
    public void KeyList_UsesNoKeyTwice_InEachScope()
    {
        foreach (var scope in Enum.GetValues<EditorKeyScope>())
        {
            var used = EditorKeys.All.Where(row => row.Scope == scope)
                .SelectMany(row => EditorKeys.KeysOf(row).Select(key => (key, row.Ctrl, row.Shift, row.Alt))).ToList();

            Assert.Equal(used.Count, used.Distinct().Count());
        }
    }

    [Fact]
    public void RollKeys_TakeNoCtrlKeyAndNoFKeyThatTheEditorUses()
    {
        var editorKeys = EditorKeys.All.Where(row => row.Scope == EditorKeyScope.Editor)
            .SelectMany(row => EditorKeys.KeysOf(row).Select(key => (key, row.Ctrl, row.Shift))).ToList();

        foreach (var row in EditorKeys.All.Where(row => row.Scope == EditorKeyScope.Roll))
        {
            bool isFunctionKey = row.Keys.Length > 1 && row.Keys[0] == 'F' && char.IsDigit(row.Keys[1]);
            if (!row.Ctrl && !isFunctionKey)
            {
                continue;
            }

            Assert.DoesNotContain(EditorKeys.KeysOf(row), key => editorKeys.Contains((key, row.Ctrl, row.Shift)));
        }
    }

    [Fact]
    public void RollKeys_LeaveTheCtrlKeysToTheEditor()
    {
        Assert.All(EditorKeys.All.Where(row => row.Scope == EditorKeyScope.Roll), row => Assert.False(row.Ctrl, $"{row.Action} uses Ctrl."));
    }

    [Fact]
    public void RollKeys_AreFoundInTheirOwnScopeOnly_AndWinInTheRoll()
    {
        Assert.Equal(EditorAction.RollPencil, EditorKeys.Find("V", false, false, EditorKeyScope.Roll)?.Action);
        Assert.Equal(EditorAction.RollSelect, EditorKeys.Find("E", false, false, EditorKeyScope.Roll)?.Action);
        Assert.Equal(EditorAction.RollErase, EditorKeys.Find("X", false, false, EditorKeyScope.Roll)?.Action);
        Assert.Equal(EditorAction.RollStamp, EditorKeys.Find("S", false, false, EditorKeyScope.Roll)?.Action);
        Assert.Equal(EditorAction.RollStampPlace, EditorKeys.Find("Return", false, false, EditorKeyScope.Roll)?.Action);
        Assert.Equal(EditorAction.SplitNote, EditorKeys.Find("S", false, false)?.Action);
        Assert.Equal(EditorAction.RollZoomFit, EditorKeys.Find("Z", false, false, EditorKeyScope.Roll)?.Action);
        Assert.Equal(EditorAction.RollBeatLeft, EditorKeys.Find("Left", false, true, EditorKeyScope.Roll)?.Action);
        Assert.Equal(EditorAction.RollLeft, EditorKeys.Find("Left", false, false, EditorKeyScope.Roll)?.Action);
        Assert.Equal(EditorAction.RollDelete, EditorKeys.Find("Delete", false, false, EditorKeyScope.Roll)?.Action);
        Assert.Equal(EditorAction.Delete, EditorKeys.Find("Delete", false, false)?.Action);
        Assert.Equal(EditorAction.PreviousBeat, EditorKeys.Find("Left", false, false)?.Action);
        Assert.Null(EditorKeys.Find("V", false, false));
        Assert.Null(EditorKeys.Find("Left", true, false, EditorKeyScope.Roll));
    }

    [Fact]
    public void RollKeys_ShowUnderAPianoRollHeading_InTheHelpText()
    {
        string help = EditorTestParts.KeyListText();

        Assert.Contains("\n\nPiano roll\nV  Pencil tool", help);
        Assert.Contains("X  Erase tool while the key is held", help);
        Assert.Equal("Z", EditorKeys.ShortcutOf(EditorAction.RollZoomFit));
    }

    [Fact]
    public void KeyList_HasAKeyForEveryAction_AndFindGivesItsRowBack()
    {
        // The A-G note row is kept out of the list on purpose (it works only on a track without strings): FindInScore gives it.
        Assert.All(Enum.GetValues<EditorAction>().Where(action => action != EditorAction.Letter), action => Assert.Contains(EditorKeys.All, row => row.Action == action));
        foreach (var row in EditorKeys.All)
        {
            Assert.All(EditorKeys.KeysOf(row), key => Assert.Equal(row, EditorKeys.Find(key, row.Ctrl, row.Shift, row.Scope, row.Alt)));
        }
    }

    [Fact]
    public void EveryKey_RunsItsCommandWithoutFailing()
    {
        foreach (var row in EditorKeys.All.Where(row => row.Action != EditorAction.OpenSong))
        {
            var (_, keys) = Open();
            var result = keys.Do(row, EditorKeys.KeysOf(row).First());
            Assert.True(result.Success || result.Message.Length > 0, $"{row.Action} gave no answer");
        }
    }

    [Fact]
    public void HelpText_GivesATool_ItsMenuNameBeforeItsWords()
    {
        string help = EditorTestParts.KeyListText();

        Assert.Contains("Ctrl+Shift+0  Quantize: move the notes onto a grid", help);
        Assert.Contains("Ctrl+Shift+J  Transpose: move the notes up or down, higher or lower, by semitones and octaves", help);
        Assert.Contains("Ctrl+Z  Undo", help);
    }

    [Fact]
    public void HelpText_ListsEveryKeyFromTheTable()
    {
        string help = EditorTestParts.KeyListText();

        Assert.All(EditorKeys.All.Where(EditorKeys.HasKey), row => Assert.Contains(EditorKeys.LineWords(row), help));
        Assert.Contains("Ctrl+Z  Undo", help);
        Assert.Equal("Ctrl+Z", EditorKeys.ShortcutOf(EditorAction.Undo));
        Assert.Equal("0-9", EditorKeys.ShortcutOf(EditorAction.Fret));
    }

    [Fact]
    public void Find_TreatsNumberPadAndMainKeysAlike_AndLeavesUnlistedKeysToWindows()
    {
        Assert.Equal(EditorAction.Fret, EditorKeys.Find("NumPad5", false, false)?.Action);
        Assert.Equal(EditorAction.ShorterNote, EditorKeys.Find("Add", false, false)?.Action);
        Assert.Equal(EditorAction.LongerNote, EditorKeys.Find("OemMinus", false, false)?.Action);
        Assert.Equal(EditorAction.ShorterNote, EditorKeys.Find("OemPlus", false, true)?.Action);
        Assert.Equal(EditorAction.Dot, EditorKeys.Find("OemPeriod", false, false)?.Action);
        Assert.Equal(EditorAction.OctaveUp, EditorKeys.Find("Up", true, true)?.Action);
        Assert.Equal(EditorAction.PreviousTrack, EditorKeys.Find("Up", true, false)?.Action);
        Assert.Null(EditorKeys.Find("Left", true, false));
        Assert.Null(EditorKeys.Find("U", false, false));
    }

    [Fact]
    public void Digits_TypeTheFretOnTheCursorsStringAndStayOnTheBeat()
    {
        var (screen, keys) = Open();

        Assert.True(Press(keys, "D7").Success);

        Assert.Equal(7, BeatAt(screen, 0, 0).Notes[0].Fret);
        Assert.Equal(0, screen.Cursor.Beat);
    }

    [Fact]
    public void Typing_EndsTheSelection_SoTheNextDotGoesToTheBeatUnderTheCursor()
    {
        var (screen, keys) = Open();
        Press(keys, "Right");
        Press(keys, "Right", shift: true);
        Assert.False(screen.Selection.IsEmpty);

        Press(keys, "D7");
        Assert.True(screen.Selection.IsEmpty);

        Press(keys, "OemPeriod");
        Assert.Equal((0, 1), ((int)BeatAt(screen, 0, 1).Dots, (int)BeatAt(screen, 0, 2).Dots));
    }

    [Fact]
    public void Digits_OnTheStaffWriteThatFretOnTheStringNearestTheCursorsLine()
    {
        var (screen, keys) = Open();
        Press(keys, "Tab");
        int cursorPitch = screen.Cursor.Pitch;
        var staff = screen.Score.Tracks[0].Staves[0];
        int expectedString = Enumerable.Range(1, staff.Tuning.Count)
            .MinBy(number => Math.Abs((int)staff.Tuning[staff.Tuning.Count - number] + (int)staff.Capo + 7 - (int)staff.TranspositionPitch - cursorPitch));

        var result = Press(keys, "D7");

        Assert.True(result.Success);
        var written = BeatAt(screen, 0, 0).Notes.Single(note => (int)note.Fret == 7);
        Assert.Equal(expectedString, (int)written.String);
        Assert.Equal(1, screen.History.UndoSteps);
    }

    [Fact]
    public void Enter_OnTheStaffWritesTheNoteAtTheCursorsLineOrSpace_AndUpAndDownMoveItOneStep()
    {
        var (screen, keys) = Open();
        Press(keys, "Tab");
        Press(keys, "Up");
        Press(keys, "Up");
        int pitch = screen.Cursor.Pitch;

        var result = Press(keys, "Return");

        Assert.True(result.Success);
        var first = BeatAt(screen, 0, 0);
        Assert.Equal(pitch, (int)first.Notes.Single().RealValue);
        Assert.Equal(Duration.Quarter, first.Duration);
        Assert.Equal(1, screen.Cursor.Beat);
        Assert.Equal(1, screen.History.UndoSteps);
    }

    [Fact]
    public void Enter_OnTheTab_SaysWhereToTypeAndChangesNothing()
    {
        var (screen, keys) = Open();
        var before = EditTestHelper.SavedContent(screen.Score);

        var result = Press(keys, "Return");

        Assert.False(result.Success);
        Assert.Equal("Press Tab to type on the staff, or type a fret.", result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void Enter_IsAScoreKey_AndTheRollKeepsItsOwnEnter()
    {
        Assert.Equal(EditorAction.EnterNote, EditorKeys.Find("Return", false, false)?.Action);
        Assert.Equal(EditorAction.EnterNote, EditorKeys.Find("Enter", false, false)?.Action);
        Assert.Contains(EditorKeys.All, row => row.Action == EditorAction.RollStampPlace && row.Scope == EditorKeyScope.Roll);
    }

    [Fact]
    public void Arrows_MoveByBeatAndString_AndTabSwitchesToTheStaffWhereTheyStepThePitch()
    {
        var (screen, keys) = Open();
        Press(keys, "Right");
        Press(keys, "Up");
        Assert.Equal((1, 2), (screen.Cursor.Beat, screen.Cursor.StringNumber));
        Press(keys, "Left");
        Press(keys, "Down");
        Assert.Equal((0, 1), (screen.Cursor.Beat, screen.Cursor.StringNumber));

        Press(keys, "Tab");
        int pitch = screen.Cursor.Pitch;
        Press(keys, "Up");
        Press(keys, "Up", ctrl: true, shift: true);
        Assert.Equal(StaffKind.Standard, screen.Cursor.Kind);
        Assert.True(screen.Cursor.Pitch > pitch + 12);
    }

    [Fact]
    public void HomeEndAndPages_MoveToTheBarAndSongEnds()
    {
        var (screen, keys) = Open();
        Press(keys, "End");
        Assert.Equal((0, 2), (screen.Cursor.Bar, screen.Cursor.Beat));
        Press(keys, "End", ctrl: true);
        Assert.Equal((2, 3), (screen.Cursor.Bar, screen.Cursor.Beat));
        Press(keys, "Home");
        Assert.Equal((2, 0), (screen.Cursor.Bar, screen.Cursor.Beat));
        Press(keys, "Home", ctrl: true);
        Assert.Equal((0, 0), (screen.Cursor.Bar, screen.Cursor.Beat));
        Assert.True(Press(keys, "PageDown").Success);
        Assert.True(Press(keys, "PageUp").Success);
    }

    [Theory]
    [InlineData("PageDown", false, EditorAction.PageDown)]
    [InlineData("Next", false, EditorAction.PageDown)]
    [InlineData("PageUp", false, EditorAction.PageUp)]
    [InlineData("Prior", false, EditorAction.PageUp)]
    [InlineData("PageDown", true, EditorAction.NextBar)]
    [InlineData("Next", true, EditorAction.NextBar)]
    [InlineData("PageUp", true, EditorAction.PreviousBar)]
    [InlineData("Prior", true, EditorAction.PreviousBar)]
    public void PageKeys_AreFoundUnderBothWpfNames(string keyName, bool ctrl, EditorAction expected)
    {
        Assert.Equal(expected, EditorKeys.Find(keyName, ctrl, false)?.Action);
    }

    [Theory]
    [InlineData("N", true, false, EditorAction.NewSong)]
    [InlineData("S", true, false, EditorAction.Save)]
    [InlineData("S", true, true, EditorAction.SaveAs)]
    [InlineData("W", true, false, EditorAction.CloseSong)]
    [InlineData("Insert", false, false, EditorAction.InsertMode)]
    [InlineData("Insert", true, false, EditorAction.InsertBar)]
    [InlineData("Delete", false, false, EditorAction.Delete)]
    [InlineData("Delete", true, false, EditorAction.DeleteBar)]
    [InlineData("OemPlus", true, false, EditorAction.ZoomIn)]
    [InlineData("Subtract", true, false, EditorAction.ZoomOut)]
    [InlineData("D9", true, false, EditorAction.SpellSharp)]
    [InlineData("F8", false, true, EditorAction.PreviousToCheck)]
    [InlineData("F9", true, false, EditorAction.AcceptAllUnsure)]
    public void NewKeys_FindTheirActions_AndKeepTheOldOnes(string keyName, bool ctrl, bool shift, EditorAction expected)
    {
        Assert.Equal(expected, EditorKeys.Find(keyName, ctrl, shift)?.Action);
    }

    [Fact]
    public void EscapeInTheScore_ClearsTheSelection_AndTheRollKeepsItsOwnEscape()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex("\\title \"T\" . :4 3.6 3.6 3.6 3.6 |"), "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        var keys = new EditorKeyActions(screen, new EditorToolbar(screen));
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);

        var result = keys.Do(EditorKeys.Find("Escape", false, false)!, "Escape");

        Assert.True(result.Success);
        Assert.True(screen.Selection.IsEmpty);
        Assert.Equal(EditorAction.RollCancel, EditorKeys.Find("Escape", false, false, EditorKeyScope.Roll)?.Action);
    }

    [Fact]
    public void NextToCheck_IsRunByTheWindow_LikeItsPreviousAndKeepKeys()
    {
        Assert.True(EditorKeys.IsRunByWindow(EditorAction.NextToCheck));
        Assert.True(EditorKeys.IsRunByWindow(EditorAction.PreviousToCheck));
    }

    [Fact]
    public void LengthKeys_WithASelection_ChangeEachBeatFromItsOwnLength()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex("\\title \"T\" . :4 3.6 :8 3.6 3.6 :2 3.6 |"), "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        var keys = new EditorKeyActions(screen, new EditorToolbar(screen));
        var beats = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        var firstTwo = new[] { beats[0], beats[1] };
        screen.Selection.SelectRange(beats[0], beats[1]);

        var result = keys.Do(EditorKeys.Find("OemPlus", false, false)!, "OemPlus");

        Assert.True(result.Success, result.Message);
        Assert.Equal([Duration.Eighth, Duration.Sixteenth], firstTwo.Select(beat => beat.Duration)); // the freed time becomes rests
    }

    [Fact]
    public void WindowKeys_DoNotTakeAKeyOfTheMainWindow()
    {
        var everywhere = AppKeys.All.Where(key => key.Group == AppKeys.EverywhereGroup);

        Assert.All(everywhere, key => Assert.Null(EditorKeys.Find(key.KeyName, key.Ctrl, false)));
        Assert.All(EditorKeys.All.Where(row => EditorKeys.IsRunByWindow(row.Action)), row => Assert.Equal(row, EditorKeys.Find(EditorKeys.KeysOf(row).First(), row.Ctrl, row.Shift, alt: row.Alt)));
    }

    [Fact]
    public void KeyNames_AreWrittenAsPeopleSayThem()
    {
        Assert.Equal("Page Up", EditorKeys.ShortcutOf(EditorAction.PageUp));
        Assert.Equal("Ctrl+Page Down", EditorKeys.ShortcutOf(EditorAction.NextBar));
        Assert.Equal("Menu key", EditorKeys.ShortcutOf(EditorAction.ContextMenu));
        Assert.Equal("Esc", EditorKeys.ShortcutOf(EditorAction.RollCancel));
        Assert.Equal("Ctrl+Plus", EditorKeys.ShortcutOf(EditorAction.ZoomIn));
        Assert.Equal("-", EditorKeys.ShortcutOf(EditorAction.LongerNote));
        Assert.Equal("+ shorter, - longer", EditorKeys.LengthKeys());
    }

    [Fact]
    public void ShortcutGroups_HaveAFileGroupAndACheckGroup()
    {
        var groupOf = EditorKeys.All.GroupBy(row => row.Action).ToDictionary(group => group.Key, group => group.First().Group);

        Assert.All(new[] { EditorAction.OpenSong, EditorAction.Save, EditorAction.RenameSong, EditorAction.SaveAs, EditorAction.CloseSong }, action => Assert.Equal("File", groupOf[action]));
        Assert.All(new[] { EditorAction.NextToCheck, EditorAction.PreviousToCheck, EditorAction.KeepUnsure, EditorAction.AcceptAllUnsure }, action => Assert.Equal("Check", groupOf[action]));
        Assert.Contains("\n\nFile\nCtrl+O  Open a song", EditorTestParts.KeyListText());
    }

    [Fact]
    public void BarAndSpellingKeys_EachHaveALineInTheMenu_ThatShowsTheKey()
    {
        var (screen, keys) = Open();
        var menu = new EditorMenu(screen, new EditorToolbar(screen), keys);
        var actions = new[]
        {
            EditorAction.SelectBar, EditorAction.InsertBar, EditorAction.InsertBarAfter, EditorAction.DeleteBar, EditorAction.Ending, EditorAction.TimeSignature, EditorAction.KeySignature,
            EditorAction.Tempo, EditorAction.Repeat, EditorAction.SpellSharp, EditorAction.SpellFlat, EditorAction.SpellNatural, EditorAction.SpellAutomatic,
        };

        Assert.All(actions, action => Assert.Equal(EditorKeys.ShortcutOf(action), menu.EntryFor(action)?.Shortcut));
        Assert.True(menu.EntryFor(EditorAction.InsertBar)!.Run!().Success);
        Assert.Equal(4, screen.Score.MasterBars.Count);
        Assert.True(menu.EntryFor(EditorAction.InsertBarAfter)!.Run!().Success);
        Assert.Equal(5, screen.Score.MasterBars.Count);
    }

    [Fact]
    public void AltInsert_InsertsBarsAfterTheBar_AndCtrlInsertStaysInsertBefore()
    {
        var row = EditorKeys.Find("Insert", false, false, alt: true);

        Assert.Equal(EditorAction.InsertBarAfter, row?.Action);
        Assert.Equal("Alt+Insert", EditorKeys.ShortcutOf(EditorAction.InsertBarAfter));
        Assert.Contains("Alt+Insert  Insert bars after this one", EditorTestParts.KeyListText());
        Assert.Equal(EditorAction.InsertBar, EditorKeys.Find("Insert", true, false)?.Action);
        Assert.Equal("Insert a bar before this one", EditorKeys.All.Single(key => key.Action == EditorAction.InsertBar).Words);
        Assert.True(EditorKeys.IsRunByWindow(EditorAction.InsertBarAfter));
    }

    [Fact]
    public void ShiftTab_SwitchesTheStaffLikeTab()
    {
        var (screen, keys) = Open();
        var before = screen.Cursor.Kind;

        Press(keys, "Tab", shift: true);
        Assert.NotEqual(before, screen.Cursor.Kind);
        Press(keys, "Tab");
        Assert.Equal(before, screen.Cursor.Kind);
        Assert.Equal(EditorAction.SwitchStaff, EditorKeys.Find("Tab", false, true)?.Action);
    }

    [Fact]
    public void ShiftArrowsGrowTheSelection_AndAPlainArrowEndsIt()
    {
        var (screen, keys) = Open();

        Press(keys, "Right", shift: true);
        Press(keys, "Right", shift: true);
        Assert.Equal(3, screen.Selection.Items.Count);
        Press(keys, "Left", shift: true);
        Assert.Equal(2, screen.Selection.Items.Count);
        Press(keys, "Right");
        Assert.True(screen.Selection.IsEmpty);

        Press(keys, "A", ctrl: true);
        Assert.Equal(11, screen.Selection.Items.Count);
    }

    [Fact]
    public void LengthDotRestTripletAndTie_WorkFromTheKeyboard_AndTheirKeysToggle()
    {
        var (screen, keys) = Open();
        Press(keys, "OemMinus");
        Assert.Equal(Duration.Half, BeatAt(screen, 0, 0).Duration);

        (screen, keys) = Open();
        Press(keys, "Add");
        Assert.Equal(Duration.Eighth, BeatAt(screen, 0, 0).Duration);

        (screen, keys) = Open();
        Press(keys, "OemPeriod");
        Assert.True(BeatAt(screen, 0, 0).Dots > 0);
        Press(keys, "OemPeriod");
        Assert.Equal(0, (int)BeatAt(screen, 0, 0).Dots);

        (screen, keys) = Open();
        Press(keys, "R");
        Assert.Empty(BeatAt(screen, 0, 0).Notes);

        (screen, keys) = Open();
        Press(keys, "Right");
        Press(keys, "L");
        Assert.True(BeatAt(screen, 0, 1).Notes[0].IsTieDestination);
        Press(keys, "L");
        Assert.False(BeatAt(screen, 0, 1).Notes[0].IsTieDestination);

        (screen, keys) = Open();
        screen.Cursor.NextBar();
        Press(keys, "T");
        Assert.Equal(3, (int)BeatAt(screen, 1, 0).TupletNumerator);
        Press(keys, "T");
        Assert.False(BeatAt(screen, 1, 0).HasTuplet);
    }

    [Fact]
    public void LengthActions_SplitJoinHalveDoubleDoubleDotAndClearBar_WorkFromTheKeyboard()
    {
        var (screen, keys) = Open();
        var lengths = () => screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Select(beat => (beat.Duration, (int)beat.Dots)).ToList();

        Assert.True(Press(keys, "S").Success);
        Assert.Equal([(Duration.Eighth, 0), (Duration.Eighth, 0), (Duration.Quarter, 0), (Duration.Quarter, 0)], lengths());

        Assert.True(Press(keys, "J").Success);
        Assert.Equal([(Duration.Quarter, 0), (Duration.Quarter, 0), (Duration.Quarter, 0)], lengths());

        Assert.True(Press(keys, "H").Success);
        Assert.Equal((Duration.Eighth, 0), lengths()[0]);
        Assert.True(Press(keys, "H", shift: true).Success);
        Assert.Equal([(Duration.Quarter, 0), (Duration.Quarter, 0), (Duration.Quarter, 0)], lengths());

        Assert.True(Press(keys, "OemPeriod", ctrl: true).Success);
        Assert.Equal((Duration.Quarter, 2), lengths()[0]);
        Assert.True(Press(keys, "OemPeriod", ctrl: true).Success);
        Assert.Equal((Duration.Quarter, 0), lengths()[0]);

        Assert.True(Press(keys, "Delete", shift: true).Success);
        Assert.All(screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats, beat => Assert.Empty(beat.Notes));
        Assert.Equal(EditorAction.Quintuplet, EditorKeys.Find("D5", false, true)!.Action);
        Assert.Equal(EditorAction.Septuplet, EditorKeys.Find("D7", false, true)!.Action);
    }

    [Fact]
    public void Backspace_IsNoKey_AndDeleteStaysTheDeleteKey()
    {
        Assert.Null(EditorKeys.Find("Back", false, false));
        Assert.DoesNotContain(EditorKeys.All, row => row.Keys == "Back");
        Assert.Equal(EditorAction.Delete, EditorKeys.Find("Delete", false, false)?.Action);
    }

    [Fact]
    public void CtrlShiftZ_RedoesAsCtrlYDoes_AndCtrlYStaysTheShownKey()
    {
        var (screen, keys) = Open();
        Assert.True(Press(keys, "Delete").Success);
        Assert.True(Press(keys, "Z", ctrl: true).Success);

        Assert.True(Press(keys, "Z", ctrl: true, shift: true).Success);

        Assert.Empty(BeatAt(screen, 0, 0).Notes);
        Assert.Equal("Ctrl+Y", EditorKeys.ShortcutOf(EditorAction.Redo));
    }

    [Fact]
    public void CopyCutPasteDeleteUndoRedo_WorkFromTheKeyboard()
    {
        var (screen, keys) = Open();
        var start = EditTestHelper.SavedContent(screen.Score);

        Press(keys, "Right", shift: true);
        Assert.True(Press(keys, "C", ctrl: true).Success);
        Press(keys, "Delete");
        Assert.Empty(BeatAt(screen, 0, 0).Notes);
        Press(keys, "Home", ctrl: true);
        Assert.True(Press(keys, "V", ctrl: true).Success);
        Assert.NotEmpty(BeatAt(screen, 0, 0).Notes);

        Assert.True(Press(keys, "Z", ctrl: true).Success);
        Assert.Empty(BeatAt(screen, 0, 0).Notes);
        Assert.True(Press(keys, "Y", ctrl: true).Success);
        Assert.NotEmpty(BeatAt(screen, 0, 0).Notes);

        Press(keys, "Home", ctrl: true);
        Press(keys, "Right", shift: true);
        Assert.True(Press(keys, "X", ctrl: true).Success);
        Assert.NotNull(keys.Clipboard);
        while (screen.History.UndoSteps > 0)
        {
            screen.Undo();
        }

        Assert.True(start.SequenceEqual(EditTestHelper.SavedContent(screen.Score)));
    }

    [Fact]
    public void SelectionModeKey_StepsNewAddSubtractAndBackWithoutChangingTheSelection()
    {
        var (screen, keys) = Open();
        screen.Selection.SelectBeat(BeatAt(screen, 1, 0));

        var modes = new List<SelectionMode>();
        for (int press = 0; press < 4; press++)
        {
            Assert.True(Press(keys, "F7").Success);
            modes.Add(screen.Selection.Mode);
        }

        Assert.Equal([SelectionMode.Add, SelectionMode.Subtract, SelectionMode.New, SelectionMode.Add], modes);
        Assert.Single(screen.Selection.Items);
    }

    [Fact]
    public void InsertKey_SwitchesInsertMode_AndAPasteWithNothingCopiedSaysSo()
    {
        var (screen, keys) = Open();

        Press(keys, "Insert");
        Assert.True(screen.Entry.IsInsertMode);
        Press(keys, "Insert");
        Assert.False(screen.Entry.IsInsertMode);

        Assert.Equal("Copy or cut some music first.", Press(keys, "V", ctrl: true).Message);
    }

    private const string OnePiano = "\\title \"Keys\" . \\track \"Piano\" \\instrument piano :4 r r r r | r r r r |";
    private const string OneDrumKit = "\\title \"Keys\" . \\track \"Drums\" \\instrument percussion :4 36 42 38 42 |";

    private static (EditorScreen Screen, EditorKeyActions Keys) OpenSong(string alphaTex)
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        return (screen, new EditorKeyActions(screen, new EditorToolbar(screen)));
    }

    private static EditResult PressInScore(EditorScreen screen, EditorKeyActions keys, string key, bool ctrl = false, bool shift = false)
    {
        var row = EditorKeys.FindInScore(key, ctrl, shift, alt: false, screen.LettersWriteNotes);
        Assert.NotNull(row);
        return keys.Do(row, key);
    }

    [Theory]
    [InlineData("A", false, 57)]
    [InlineData("B", false, 59)]
    [InlineData("C", false, 60)]
    [InlineData("D", false, 62)]
    [InlineData("E", false, 64)]
    [InlineData("F", false, 65)]
    [InlineData("G", false, 67)]
    [InlineData("C", true, 60)]
    [InlineData("G", true, 67)]
    public void PianoTrack_LettersAToG_WriteTheNote_WithOrWithoutShift_InOneUndoStepAndHeard(string letter, bool shift, int pitch)
    {
        var (screen, keys) = OpenSong(OnePiano);
        Assert.True(screen.LettersWriteNotes);
        // The first note has no note before it, so the letter lands at the cursor's pitch octave; the second is nearest the first (C = 60).
        Assert.True(PressInScore(screen, keys, "C").Success);
        int stepsBefore = screen.History.UndoSteps;

        var result = PressInScore(screen, keys, letter, shift: shift);

        Assert.True(result.Success, result.Message);
        Assert.Equal(stepsBefore + 1, screen.History.UndoSteps);
        var notes = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.SelectMany(beat => beat.Notes).ToList();
        Assert.Equal(2, notes.Count);
        Assert.Equal(pitch % 12, (int)notes[1].RealValue % 12);
        Assert.Equal(EditorAction.Letter, EditorKeys.FindInScore(letter, false, shift, false, lettersWriteNotes: true)?.Action);
    }

    [Fact]
    public void PianoTrack_B_WritesTheNoteB_NotTheBendTool_AndCtrlAIsStillSelectAll()
    {
        Assert.Equal(EditorAction.Letter, EditorKeys.FindInScore("B", false, false, false, lettersWriteNotes: true)?.Action);
        Assert.Equal(EditorAction.SelectAll, EditorKeys.FindInScore("A", true, false, false, lettersWriteNotes: true)?.Action);
        Assert.Equal(EditorKeys.Find("A", true, false)?.Action, EditorKeys.FindInScore("A", true, false, false, lettersWriteNotes: true)?.Action);
        Assert.Equal(EditorKeys.Find("B", true, true)?.Action, EditorKeys.FindInScore("B", true, true, false, lettersWriteNotes: true)?.Action);
        Assert.Equal(EditorKeys.Find("C", false, false, alt: true)?.Action, EditorKeys.FindInScore("C", false, false, true, lettersWriteNotes: true)?.Action);
        Assert.Equal(EditorAction.Rest, EditorKeys.FindInScore("R", false, false, false, lettersWriteNotes: true)?.Action);
    }

    [Fact]
    public void GuitarAndDrumTracks_LettersKeepTheirOldMeaning_BIsBendAndTheOthersDoNothing()
    {
        var (guitar, _) = OpenSong(OneGuitar);
        var (drums, _) = OpenSong(OneDrumKit);
        Assert.False(guitar.LettersWriteNotes);
        Assert.False(drums.LettersWriteNotes);

        Assert.Equal(EditorAction.GuitarBend, EditorKeys.FindInScore("B", false, false, false, guitar.LettersWriteNotes)?.Action);
        Assert.Equal(EditorAction.GuitarBend, EditorKeys.FindInScore("B", false, false, false, drums.LettersWriteNotes)?.Action);
        Assert.Null(EditorKeys.FindInScore("C", false, false, false, guitar.LettersWriteNotes));
        Assert.Null(EditorKeys.FindInScore("C", false, false, false, drums.LettersWriteNotes));
    }

    [Fact]
    public void LetterRow_IsNotInTheRebindableKeyList_ButIsInTheShortcutsWindowWithWordsForTracksWithoutStrings()
    {
        Assert.DoesNotContain(EditorKeys.All, row => row.Action == EditorAction.Letter);
        var line = Assert.Single(AppKeys.Rows(), row => row.Caption == "A-G");
        Assert.Equal("Notes", line.Group);
        Assert.Contains("without strings", line.Words);
    }

    [Fact]
    public void LettersAToG_DoNotTypeNotes_OnATrackWithTab_AndTheStaffTakesUpDownAndEnter()
    {
        // A to G are no row of the key list; a letter may open a tool (B is Guitar Pro's Bend), never a note. Only a track without strings takes letters (FindInScore).
        Assert.All("ABCDEFG", letter => Assert.True(EditorKeys.Find(letter.ToString(), false, false) is not { } row || EditorTools.Registry.ForAction(row.Action) is not null, $"{letter} types a note."));
        Assert.Equal(EditorAction.GuitarBend, EditorKeys.Find("B", false, false)?.Action);
        Assert.DoesNotContain(EditorKeys.All, row => EditorKeys.KeysOf(row).Contains("A-G"));
    }

    [Fact]
    public void FretboardPaneToggle_IsCtrlF6_RunByTheWindow_HasAViewMenuLineThatNeedsASong_AndAKeyInTheShortcutsText()
    {
        var row = EditorKeys.Find("F6", true, false);

        Assert.Equal(EditorAction.ToggleFretboard, row?.Action);
        Assert.Equal("Ctrl+F6", EditorKeys.ShortcutOf(EditorAction.ToggleFretboard));
        Assert.True(EditorKeys.IsRunByWindow(EditorAction.ToggleFretboard));
        Assert.Contains("Ctrl+F6  Show or hide the fretboard and keyboard", EditorTestParts.KeyListText());
        var line = EditorMenuBar.Menus.Single(menu => menu.Title == "View").Items.Single(item => item.Action == EditorAction.ToggleFretboard);
        Assert.Equal("Ctrl+F6", line.KeyText);
        Assert.True(EditorMenuBar.IsEnabled(line, new EditorMenuState(true, false, false, false, false, false, false, false, true)));
        Assert.False(EditorMenuBar.IsEnabled(line, new EditorMenuState(false, false, false, false, false, false, false, false, false)));
    }

    [Fact]
    public void PercussionPaneToggle_IsCtrlZero_RunByTheWindow_HasAViewMenuLineThatNeedsASong_AndAKeyInTheShortcutsText()
    {
        var row = EditorKeys.Find("D0", true, false);

        Assert.Equal(EditorAction.TogglePercussion, row?.Action);
        Assert.Equal("Ctrl+0", EditorKeys.ShortcutOf(EditorAction.TogglePercussion));
        Assert.True(EditorKeys.IsRunByWindow(EditorAction.TogglePercussion));
        Assert.Contains("Ctrl+0  Show or hide the percussion pane", EditorTestParts.KeyListText());
        var line = EditorMenuBar.Menus.Single(menu => menu.Title == "View").Items.Single(item => item.Action == EditorAction.TogglePercussion);
        Assert.Equal("Ctrl+0", line.KeyText);
        Assert.True(EditorMenuBar.IsEnabled(line, new EditorMenuState(true, false, false, false, false, false, false, false, true)));
        Assert.False(EditorMenuBar.IsEnabled(line, new EditorMenuState(false, false, false, false, false, false, false, false, false)));
    }

    [Fact]
    public void MixerToggle_IsCtrlShiftB_RunByTheWindow_HasAViewMenuLineThatNeedsASong_AndAKeyInTheShortcutsText()
    {
        var row = EditorKeys.Find("B", true, true);

        Assert.Equal(EditorAction.ToggleMixer, row?.Action);
        Assert.Equal("Ctrl+Shift+B", EditorKeys.ShortcutOf(EditorAction.ToggleMixer));
        Assert.True(EditorKeys.IsRunByWindow(EditorAction.ToggleMixer));
        Assert.Contains("Ctrl+Shift+B  Show or hide the volume and pan sliders in the track strip", EditorTestParts.KeyListText());
        var line = EditorMenuBar.Menus.Single(menu => menu.Title == "View").Items.Single(item => item.Action == EditorAction.ToggleMixer);
        Assert.Equal("Mixer", line.Label);
        Assert.Equal("Ctrl+Shift+B", line.KeyText);
        Assert.True(EditorMenuBar.IsTickOnly(line.Setting));
        Assert.True(EditorMenuBar.IsEnabled(line, new EditorMenuState(true, false, false, false, false, false, false, false, true)));
        Assert.False(EditorMenuBar.IsEnabled(line, new EditorMenuState(false, false, false, false, false, false, false, false, false)));
    }

    [Fact]
    public void RegisteredTool_AddsItsKeyRowOnce_AndNoKeyIsUsedTwice()
    {
        var rows = EditorKeys.With(ToolTestSamples.Registry());

        Assert.Equal(EditorKeys.With(new ToolRegistry()).Count + 2, rows.Count);
        Assert.Contains(rows, row => row.Action == ToolTestSamples.Insert.Action && row.Group == EditorTools.KeyGroup && row.Keys == "F5");
        var used = rows.SelectMany(row => EditorKeys.KeysOf(row).Select(key => (key, row.Ctrl, row.Shift, row.Alt, row.Scope))).ToList();
        Assert.Equal(used.Count, used.Distinct().Count());
    }

    [Fact]
    public void Registry_RefusesAToolRegisteredTwice()
    {
        var registry = ToolTestSamples.Registry();

        Assert.Throws<InvalidOperationException>(() => registry.Register(ToolTestSamples.Mark));
    }

    [Theory]
    [InlineData("P", false, false, "palm-mute")]
    [InlineData("U", true, false, "let-ring")]
    [InlineData("H", true, false, "dead-note")]
    [InlineData("F1", true, true, "ghost-note")]
    public void MarkToggleKeys_FindTheirTool_AreRunByTheWindow_AndShowInTheKeyList(string key, bool ctrl, bool shift, string toolId)
    {
        var tool = EditorTools.Registry.ForId(toolId)!;
        var row = EditorKeys.Find(key, ctrl, shift);

        Assert.Equal(tool.Action, row?.Action);
        Assert.True(EditorKeys.IsRunByWindow(tool.Action));
        Assert.Contains($"{EditorKeys.ShortcutOf(tool.Action)}  {tool.Label}:", EditorTestParts.KeyListText());
    }

    [Theory]
    [InlineData("palm-mute")]
    [InlineData("let-ring")]
    [InlineData("dead-note")]
    [InlineData("ghost-note")]
    public void MarkToggleKeys_ASecondPress_SwitchesTheMarkOff(string toolId)
    {
        var (screen, _) = Open();
        var tool = EditorTools.Registry.ForId(toolId)!;
        screen.Selection.SelectNote(BeatAt(screen, 0, 0).Notes[0]);

        Assert.True(tool.Run(screen, ToolValues.Defaults(tool.Fields)).Success);
        var note = BeatAt(screen, 0, 0).Notes[0];
        Assert.True(note.IsPalmMute || note.IsLetRing || note.IsDead || note.IsGhost);

        screen.Selection.SelectNote(note);
        Assert.True(tool.Run(screen, ToolValues.Defaults(tool.Fields)).Success);
        Assert.False(note.IsPalmMute || note.IsLetRing || note.IsDead || note.IsGhost);
    }

    [Fact]
    public void PlainP_TogglesPalmMuteInTheScore_AndStillIsThePointToolInTheRoll()
    {
        var (screen, _) = Open();
        screen.Selection.SelectNote(BeatAt(screen, 0, 0).Notes[0]);
        var row = EditorKeys.Find("P", false, false);

        Assert.Equal(EditorAction.PalmMute, row?.Action);
        Assert.Equal(EditorAction.RollPoint, EditorKeys.Find("P", false, false, EditorKeyScope.Roll)?.Action);
        Assert.Equal("P", EditorKeys.ShortcutOf(EditorAction.PalmMute));

        var tool = EditorTools.Registry.ForAction(row!.Action)!;
        Assert.True(tool.Run(screen, ToolValues.Defaults(tool.Fields)).Success);
        Assert.True(BeatAt(screen, 0, 0).Notes[0].IsPalmMute);
    }

    /// <summary>The rows of docs/manual/keys-guitar-pro.md between its keys marks: the action and the key words of its new key (several keys are written with " or ").</summary>
    private static List<(string Action, string[] Keys)> ReadGuitarProTable()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "GuitarProWizard.sln")))
        {
            folder = folder.Parent;
        }

        Assert.NotNull(folder);
        string text = File.ReadAllText(Path.Combine(folder.FullName, "docs", "manual", "keys-guitar-pro.md")).Replace("\r\n", "\n");
        int start = text.IndexOf("<!-- keys:start -->", StringComparison.Ordinal);
        int end = text.IndexOf("<!-- keys:end -->", StringComparison.Ordinal);
        Assert.True(start >= 0 && end > start, "The table has no keys:start and keys:end marks.");

        return text[start..end].Split('\n').Where(line => line.StartsWith("| `", StringComparison.Ordinal))
            .Select(line => line.Trim('|').Split('|').Select(cell => cell.Trim()).ToArray())
            .Select(cells => (cells[0].Trim('`'), cells[2].Split(" or ").Select(key => key.Trim('`')).ToArray()))
            .ToList();
    }

    [Fact]
    public void GuitarProKeyTable_MatchesTheLiveKeyRows_OfEveryScoreAction()
    {
        var table = ReadGuitarProTable();
        var liveKeys = EditorKeys.Defaults.Where(row => row.Scope == EditorKeyScope.Editor && EditorKeys.HasKey(row) && EditorTools.Registry.ForAction(row.Action) is null)
            .GroupBy(row => row.Action).ToDictionary(group => group.Key.ToString(), group => group.Select(EditorKeys.ShortcutOf).ToArray());

        Assert.Equal(table.Count, table.Select(row => row.Action).Distinct().Count());
        Assert.Equal([.. liveKeys.Keys.Order()], [.. table.Select(row => row.Action).Order()]);
        Assert.All(table, row => Assert.Equal(liveKeys[row.Action], row.Keys));
    }

    [Fact]
    public void NoTwoScoreActions_ShareAKey_AndTheLettersAToGWriteNoNotes()
    {
        var shared = EditorKeys.Defaults.Where(row => row.Scope == EditorKeyScope.Editor && EditorKeys.HasKey(row))
            .SelectMany(row => EditorKeys.KeysOf(row).Select(key => (Key: EditorKeys.Normalize(key), row.Ctrl, row.Shift, row.Alt, row.Action)))
            .GroupBy(entry => (entry.Key, entry.Ctrl, entry.Shift, entry.Alt))
            .Where(group => group.Select(entry => entry.Action).Distinct().Count() > 1)
            .Select(group => $"{group.Key}: {string.Join(", ", group.Select(entry => entry.Action).Distinct())}").ToList();

        Assert.Empty(shared);
        Assert.All("ABCDEFG", letter => Assert.DoesNotContain(EditorKeys.Defaults, row => row.Scope == EditorKeyScope.Editor && !row.Ctrl && !row.Shift && !row.Alt && row.Keys == letter.ToString() && EditorTools.Registry.ForAction(row.Action) is null));
    }

    [Fact]
    public void FullScreen_HasAViewMenuLine_AndAltEnter_BecauseF11IsCountIn_AndTheWindowRunsIt()
    {
        var row = EditorKeys.Find("Enter", false, false, alt: true);

        Assert.Equal(EditorAction.ToggleFullScreen, row?.Action);
        Assert.Equal("Alt+Enter", EditorKeys.ShortcutOf(EditorAction.ToggleFullScreen));
        Assert.True(EditorKeys.IsRunByWindow(EditorAction.ToggleFullScreen));
        // Guitar Pro's F11 is Full Screen, but it is taken here by Count-in, so Full screen must not share it.
        Assert.Equal(EditorAction.ToggleCountIn, EditorKeys.Find("F11", false, false)?.Action);
        var line = EditorMenuBar.Menus.Single(menu => menu.Title == "View").Lines.Single(item => item.Action == EditorAction.ToggleFullScreen);
        Assert.Equal("Full screen", line.Label);
        Assert.Equal("Alt+Enter", line.KeyText);
        Assert.Equal(MenuSetting.FullScreen, line.Setting);
        Assert.True(EditorMenuBar.IsTickOnly(line.Setting));
    }

    [Fact]
    public void CtrlP_RunsPrint_AsAFileKeyTheWindowRuns_AndIsInTheKeyList()
    {
        var row = EditorKeys.Find("P", true, false);

        Assert.Equal(EditorAction.Print, row?.Action);
        Assert.True(EditorKeys.IsRunByWindow(EditorAction.Print));
        Assert.Equal("Ctrl+P", EditorKeys.ShortcutOf(EditorAction.Print));
        Assert.Contains("Ctrl+P  Print the song", EditorTestParts.KeyListText());
        Assert.Equal("Ctrl+P", EditorMenuBar.Menus.Single(menu => menu.Title == "File").Lines.Single(item => item.Label == EditorMenuBar.PrintLine).KeyText);
    }

    [Fact]
    public void CopiedMusic_HandedToAnotherSongsKeys_IsPastedThere()
    {
        var (first, firstKeys) = Open();
        first.Selection.SelectBars(first.Score, 0, 0, 1, 1);
        Assert.True(firstKeys.Do(EditorAction.Copy).Success);
        var (second, secondKeys) = Open();
        secondKeys.Clipboard = firstKeys.Clipboard;

        var result = secondKeys.Do(EditorAction.Paste);

        Assert.True(result.Success, result.Message);
        Assert.Equal(4, BeatAt(second, 0, 0).Voice.Beats.Count);
    }
}
