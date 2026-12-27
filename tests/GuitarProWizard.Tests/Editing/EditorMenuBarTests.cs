using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.Tests.Editing;

public class EditorMenuBarTests
{
    private const string OneGuitar = "\\title \"Bar\" . \\track \"Lead\" :4 2.6 3.6 3.6 | :4 0.6 2.5 2.4 3.5 |";

    private static readonly EditorMenuState OpenSong = new(true, true, true, true, true, true, true, true, true);

    private static readonly string[] OffInTheDemo = ["Save", "Save as…", "Save a copy…", "Delete song…", "Rename file…", "Undo", "Next unsure note", "Keep note"];

    private static IEnumerable<MenuBarItem> AllItems() => EditorMenuBar.Menus.SelectMany(menu => menu.Lines);

    [Fact]
    public void TheViewMenu_SwitchesHideEmptyStaves()
    {
        var view = EditorMenuBar.Menus.Single(menu => menu.Title == "View");

        Assert.Contains(view.Items, item => item.Label == "Hide empty staves" && item.Setting == MenuSetting.HideEmptyStaves);
    }

    [Fact]
    public void Menus_HaveEveryActionOfTheKeyListOnce_AndEachShowsItsKey()
    {
        var actions = AllItems().Where(item => item.Action is not null).Select(item => item.Action!.Value).ToList();
        // The Technique submenu repeats lines of tools that are also in the Tools menu: those lines are checked in TechniqueMenuTests.
        var technique = EditorMenuBar.Menus.Single(menu => menu.Title == "Note").Items.Single(item => item.Label == TechniqueMenu.Title);
        technique.Children!.SelectMany(group => group.Children!).ToList().ForEach(line => actions.Remove(line.Action!.Value));
        // Clear techniques has a line in the Edit menu and, as a tool, one in the Tools menu.
        actions.Remove(EditorAction.ClearTechniques);
        // Song information has a line in the File menu and, as a tool, one in the Tools menu.
        actions.Remove(EditorAction.SongInformation);
        // Text has a line in the Note menu and, as a tool, one in the Tools menu.
        actions.Remove(EditorAction.BeatText);
        // Other tuplet has a line in the Note menu and, as a tool, one in the Tools menu.
        actions.Remove(EditorAction.OtherTuplet);
        // Section has a line in the Bar menu and, as a tool, one in the Tools menu.
        actions.Remove(EditorAction.Section);
        // Jump has a line in the Bar menu and, as a tool, one in the Tools menu.
        actions.Remove(EditorAction.Jump);
        // Track clef, Change clef at this bar, Pickup bar and Barline have a line in the Bar menu, Bar numbers one in the View menu and, as tools, one in the Tools menu.
        new[] { EditorAction.TrackClef, EditorAction.ChangeClef, EditorAction.PickupBar, EditorAction.Barline, EditorAction.BarNumbers, EditorAction.BarsPerLine, EditorAction.StaffNames }.ToList().ForEach(action => actions.Remove(action));
        // Make slashes and Back to notes have a line in the Bar menu and, as tools, one in the Tools menu.
        new[] { EditorAction.MakeSlashes, EditorAction.BackToNotes, EditorAction.CleanUp }.ToList().ForEach(action => actions.Remove(action));
        // Chord name has a line in the Note menu and, as a tool, one in the Tools menu.
        actions.Remove(EditorAction.ChordName);
        actions.Remove(EditorAction.NameFromNotes);
        actions.Remove(EditorAction.ChordBox);
        // Lyrics has a line in the Note menu and, as a tool, one in the Tools menu.
        actions.Remove(EditorAction.Lyrics);
        // Tempo has a line in the Bar menu and, as a tool, one in the Tools menu.
        actions.Remove(EditorAction.Tempo);
        // Duplicate section and Renumber markers have a line in the Bar menu and, as tools, one in the Tools menu.
        actions.Remove(EditorAction.DuplicateSection);
        actions.Remove(EditorAction.RenumberMarkers);
        // Add voice, Remove voice and Delete empty rests have a line in the Voice menu and, as tools, one in the Tools menu.
        actions.Remove(EditorAction.AddVoice);
        actions.Remove(EditorAction.RemoveVoice);
        actions.Remove(EditorAction.DeleteEmptyRests);
        // Split into voices has a line in the Voice menu and, as a tool, one in the Tools menu.
        actions.Remove(EditorAction.SplitIntoVoices);
        // Merge voices into chords and Merge tracks as voices have a line in the Voice menu, Split into tracks one in the Edit menu, and all three, as tools, one in the Tools menu.
        new[] { EditorAction.MergeVoices, EditorAction.MergeTracksAsVoices, EditorAction.SplitIntoTracks }.ToList().ForEach(action => actions.Remove(action));
        // Move to voice 1 to 4 and Copy voice to have a line in the Voice menu and, as tools, one in the Tools menu.
        new[] { EditorAction.MoveToVoice1, EditorAction.MoveToVoice2, EditorAction.MoveToVoice3, EditorAction.MoveToVoice4, EditorAction.CopyVoice }.ToList().ForEach(action => actions.Remove(action));
        // Move to track has a line in the Edit menu and, as a tool, one in the Tools menu.
        actions.Remove(EditorAction.MoveToTrack);
        // The piano roll's keys are not in the bar, but a tool with a roll key (Join notes: J) has its line in the Tools menu.
        var editorActions = EditorKeys.All.Where(row => row.Scope == EditorKeyScope.Editor).Select(row => row.Action);
        var expected = editorActions.Concat(EditorTools.Registry.All.Select(tool => tool.Action)).Distinct().Except(EditorMenuBar.NotInTheBar).ToList();

        Assert.Equal(expected.OrderBy(action => action), actions.OrderBy(action => action));
        Assert.All(AllItems().Where(item => item.Action is not null), item => Assert.Equal(EditorKeys.ShortcutOf(item.Action!.Value), item.KeyText));
        Assert.Equal("", AllItems().Single(item => item.Label == "Split view").KeyText);
    }

    [Fact]
    public void OffReason_SaysToOpenASongFirst_WithNoSong_AndToSelectMusic_WithASongOpen()
    {
        var line = new MenuBarItem("Quantize…", EditorAction.Quantize);
        var noSong = new EditorMenuState(false, false, false, false, false, false, false, false, false);

        Assert.Equal("Open a song first.", EditorMenuBar.OffReason(line, noSong));
        Assert.Equal("Select some music first.", EditorMenuBar.OffReason(line, OpenSong));
        Assert.Equal(RepeatLastTool.NoToolYet, EditorMenuBar.OffReason(new MenuBarItem("Repeat last tool", EditorAction.RepeatLast), OpenSong with { LastToolNeeds = null }));
    }

    [Fact]
    public void ViewMenu_EndsWithTheKeyboardShortcutsLine_ShowingItsKey()
    {
        var line = EditorMenuBar.Menus.Single(menu => menu.Title == "View").Items[^1];

        Assert.Equal("Keyboard shortcuts", line.Label);
        Assert.Equal(GuitarProWizard.Core.Help.AppKeys.CaptionOf(GuitarProWizard.Core.Help.AppKeyAction.Shortcuts), line.KeyText);
        Assert.True(EditorMenuBar.IsEnabled(line, OpenSong));
    }

    [Fact]
    public void Menus_HaveLabelsOfOneToFiveWords_NoUnderscore_AndTheSevenMenusOfTheAudit()
    {
        Assert.All(AllItems(), item =>
        {
            Assert.DoesNotContain('_', item.Label);
            Assert.InRange(item.Label.Split(' ').Length, 1, 5); // five: the two play switches that say plainly what they do
        });
        Assert.Equal(["File", "Edit", "Note", "Bar", "Voice", "Track", "View", "Play"], EditorMenuBar.Menus.Take(8).Select(menu => menu.Title));
    }

    [Fact]
    public void Menus_EachOpenWithAnAltLetterOfItsOwn_TrackWithRAndToolsWithT()
    {
        Assert.Equal(['F', 'E', 'N', 'B', 'O', 'R', 'V', 'P', 'C', 'T'], EditorMenuBar.Menus.Select(menu => menu.AccessLetter!.Value));
        Assert.All(EditorMenuBar.Menus, menu => Assert.DoesNotContain('_', menu.Title));
        var letters = EditorMenuBar.Menus.Select(menu => menu.AccessLetter).ToList();
        Assert.DoesNotContain(null, letters);
        Assert.Equal(letters.Count, letters.Distinct().Count());
        Assert.Null(new MenuBarMenu("Other", []).AccessLetter);
    }

    [Fact]
    public void VoiceMenu_HoldsVoice1To4WithTheirKeys_ThenEveryVoiceAction_EachOnceInOneTopMenu()
    {
        var voice = EditorMenuBar.Menus.Single(menu => menu.Title == EditorMenuBar.VoiceMenuTitle);
        var choices = voice.Lines.Where(line => line.Voice > 0).ToList();

        Assert.Equal(["Voice 1", "Voice 2", "Voice 3", "Voice 4"], choices.Select(line => line.Label));
        Assert.Equal(["Ctrl+Alt+1", "Ctrl+Alt+2", "Ctrl+Alt+3", "Ctrl+Alt+4"], choices.Select(line => line.KeyText));
        Assert.Equal(
            [EditorMenuBar.AddVoiceLine, EditorMenuBar.RemoveVoiceLine, EditorMenuBar.MoveToVoiceLine, EditorMenuBar.CopyVoiceLine, EditorMenuBar.SplitIntoVoicesLine,
             EditorMenuBar.MergeVoicesLine, EditorMenuBar.MergeTracksLine, EditorMenuBar.DeleteEmptyRestsLine],
            voice.Items.Where(line => !line.IsSeparator && line.Voice == 0).Select(line => line.Label));

        var voiceActions = new[]
        {
            EditorAction.AddVoice, EditorAction.RemoveVoice, EditorAction.MoveToVoice1, EditorAction.MoveToVoice2, EditorAction.MoveToVoice3, EditorAction.MoveToVoice4,
            EditorAction.CopyVoice, EditorAction.SplitIntoVoices, EditorAction.MergeVoices, EditorAction.MergeTracksAsVoices, EditorAction.DeleteEmptyRests,
        };
        var barMenus = EditorMenuBar.Menus.Where(menu => menu.Title != EditorMenuBar.ToolsMenuTitle).ToList();
        Assert.All(voiceActions, action => Assert.Equal(["Voice"], barMenus.Where(menu => menu.Lines.Any(line => line.Action == action)).Select(menu => menu.Title)));
    }

    [Fact]
    public void VoiceMenuChoices_AreOnOnlyWithASong_AndTheirKeyIsTheKeyListsVoiceRow()
    {
        var noSong = new EditorMenuState(false, false, false, false, false, false, false, false, false);
        var choices = EditorMenuBar.Menus.Single(menu => menu.Title == EditorMenuBar.VoiceMenuTitle).Lines.Where(line => line.Voice > 0).ToList();

        Assert.All(choices, line => Assert.False(EditorMenuBar.IsEnabled(line, noSong)));
        Assert.All(choices, line => Assert.True(EditorMenuBar.IsEnabled(line, OpenSong)));
        Assert.Equal("Ctrl+Alt+1-4", EditorKeys.ShortcutOf(EditorAction.ActiveVoice));
    }

    [Theory]
    [InlineData(EditorAction.SongStart, "Start of song")]
    [InlineData(EditorAction.SongEnd, "End of song")]
    [InlineData(EditorAction.PreviousBeat, "Previous beat")]
    [InlineData(EditorAction.NextBeat, "Next beat")]
    [InlineData(EditorAction.PreviousBar, "Previous bar")]
    [InlineData(EditorAction.NextBar, "Next bar")]
    [InlineData(EditorAction.PreviousToCheck, "Previous unsure note")]
    [InlineData(EditorAction.NextToCheck, "Next unsure note")]
    [InlineData(EditorAction.KeepUnsure, "Keep note")]
    [InlineData(EditorAction.DeleteUnsure, "Delete note")]
    [InlineData(EditorAction.AcceptAllUnsure, "Accept all unsure notes")]
    public void AMove_HasOneNameInTheMenuAndInTheKeyWords(EditorAction action, string name)
    {
        Assert.Equal(name, EditorMenuBar.LabelOf(action));
        Assert.Equal(name, EditorKeys.All.First(row => row.Action == action).Words);
    }

    [Fact]
    public void IsEnabled_FollowsTheKeyRules_NoSongOffInTheDemoUndoNeedsAStepCheckingNeedsAReview()
    {
        var noSong = new EditorMenuState(false, false, false, false, false, false, false, false, false);
        var demo = OpenSong with { CanSave = false, CanChangeOpenFile = false, CanUndo = false, HasReview = false, HasUnsureNote = false };

        bool On(string label, EditorMenuState state) => EditorMenuBar.IsEnabled(AllItems().Single(item => item.Label == label), state);

        Assert.True(On("Open song…", noSong));
        Assert.True(On("New song…", noSong));
        Assert.False(On("Cut", noSong));
        Assert.False(On("Time signature…", noSong));
        Assert.True(On("Cut", demo));
        Assert.All(OffInTheDemo, label => Assert.False(On(label, demo)));
        Assert.True(On("Redo", demo));
        Assert.True(On("Show in folder", demo));
        // The Track menu's line; the tool of the same name has a line of its own.
        var tuningLine = AllItems().Single(item => item.TrackLine == EditorMenuBar.TuningLine);
        Assert.False(EditorMenuBar.IsEnabled(tuningLine, demo with { IsStringedTrack = false }));
        Assert.False(On(EditorMenuBar.KitMapLine, demo));
        Assert.True(On(EditorMenuBar.KitMapLine, demo with { IsStringedTrack = false, IsDrumTrack = true }));
        Assert.True(On(EditorMenuBar.SoundLine, demo));
        Assert.True(On(EditorMenuBar.SoundLine, demo with { IsStringedTrack = false }));
        Assert.False(On(EditorMenuBar.SoundLine, demo with { IsStringedTrack = false, IsDrumTrack = true }));
        Assert.True(On("Staff only", demo with { IsStringedTrack = false }));
        Assert.False(On("Mute track", noSong));
        Assert.True(On("Solo track", demo));
        Assert.True(On("Add track…", demo));
    }

    [Fact]
    public void TrackLines_AreLinesOfTheTrackMenu()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(OneGuitar), "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        var toolbar = new EditorToolbar(screen);
        var menu = new EditorMenu(screen, toolbar, new EditorKeyActions(screen, toolbar));

        var lines = AllItems().Where(item => item.TrackLine.Length > 0 && item.TrackLine != EditorMenuBar.KitMapLine).ToList();

        Assert.NotEmpty(lines);
        Assert.All(lines, item => Assert.NotNull(menu.TrackEntry(item.TrackLine)));
    }

    [Fact]
    public void WithTools_AddsAToolsMenuWithASubmenuPerGroup_NoToolsNoMenu()
    {
        var menus = EditorMenuBar.WithTools(ToolTestSamples.Registry());
        var tools = menus.Single(menu => menu.Title == EditorMenuBar.ToolsMenuTitle);

        Assert.Equal(["Find a tool…", "", "Bars", "Marks"], tools.Items.Select(item => item.Label));
        Assert.All(tools.Items.Skip(2), item => Assert.True(item.IsGroup));
        Assert.Equal(["Find a tool…", "Insert bar…", "Mark"], tools.Lines.Select(item => item.Label));
        Assert.All(tools.Lines, item => Assert.InRange(item.Label.Split(' ').Length, 1, 3));
        Assert.DoesNotContain(EditorMenuBar.WithTools(new ToolRegistry()), menu => menu.Title == EditorMenuBar.ToolsMenuTitle);
    }

    [Fact]
    public void ToolsMenu_StartsWithFindATool_OnCtrlQ_WhichTakesTheKeyboard()
    {
        var first = EditorMenuBar.Menus.Single(menu => menu.Title == EditorMenuBar.ToolsMenuTitle).Items[0];

        Assert.Equal(EditorAction.FindTool, first.Action);
        Assert.Equal("Ctrl+Q", first.KeyText);
        Assert.True(first.TakesKeyboard);
        Assert.True(EditorKeys.IsRunByWindow(EditorAction.FindTool));
        Assert.Equal(EditorAction.FindTool, EditorKeys.Find("Q", ctrl: true, shift: false)?.Action);
    }

    [Fact]
    public void ToolsMenu_FitsOnASmallScreen_AndAGroupIsOnWhileAnyOfItsToolsIs()
    {
        var tools = EditorMenuBar.Menus.Single(menu => menu.Title == EditorMenuBar.ToolsMenuTitle);
        var groups = tools.Items.Where(item => item.IsGroup).ToList();
        // 1366x768: about 20 lines of 32 px fit under the menu bar.
        Assert.InRange(tools.Items.Count, 1, 20);
        Assert.All(groups, group => Assert.InRange(group.Children!.Count, 1, 20));

        var withSelection = new EditorMenuState(true, true, true, true, true, true, true, true, true, HasSelection: true);
        var songOnly = withSelection with { HasSelection = false };
        var selectionGroup = groups.First(group => group.Children!.All(line => EditorTools.Registry.ForAction(line.Action!.Value)!.Needs == ToolNeeds.Selection));
        Assert.True(EditorMenuBar.IsEnabled(selectionGroup, withSelection));
        Assert.False(EditorMenuBar.IsEnabled(selectionGroup, songOnly));
    }

    [Fact]
    public void ToolIsEnabled_NeedsASong_AndSelectedMusicUnlessItNeedsOnlyTheSong()
    {
        Assert.True(EditorTools.IsEnabled(ToolTestSamples.Insert, OpenSong with { HasSelection = true }));
        Assert.False(EditorTools.IsEnabled(ToolTestSamples.Insert, OpenSong with { HasSelection = false }));
        Assert.True(EditorTools.IsEnabled(ToolTestSamples.Mark, OpenSong with { HasSelection = false }));
        Assert.False(EditorTools.IsEnabled(ToolTestSamples.Mark, OpenSong with { HasSong = false, HasSelection = true }));
    }

    [Fact]
    public void OpenInRoll_IsOnWithNoSongOpen_InTheToolsMenuAndForFindATool()
    {
        var noSong = OpenSong with { HasSong = false, HasSelection = false };
        var tool = EditorTools.Registry.ForAction(EditorAction.OpenSongInRoll)!;
        var line = AllItems().Single(item => item.Action == EditorAction.OpenSongInRoll);

        Assert.True(EditorTools.IsEnabled(tool, noSong));
        Assert.True(EditorMenuBar.IsEnabled(line, noSong));
    }

    [Fact]
    public void PlayMenu_NamesTheThreeSwitchesAsTheMoreMenuDoes()
    {
        var labels = EditorMenuBar.Menus.Single(menu => menu.Title == "Play").Lines.Select(item => item.Label).ToList();

        Assert.Contains("Play line as a bar", labels);
        Assert.Contains("Hear notes while entering them", labels);
        Assert.Contains("Mute hidden tracks", labels);
        Assert.Equal(["Play line as a bar", "Hear notes while entering them", "Mute hidden tracks"],
            [EditorMenuBar.PlayLineAsBarLine, EditorMenuBar.HearNotesLine, EditorMenuBar.MuteHiddenTracksLine]);
    }

    [Fact]
    public void FileMenu_UsesOneNamePerAction_WithTheOneSignEllipsisWhereAWindowOpens()
    {
        var labels = EditorMenuBar.Menus.Single(menu => menu.Title == "File").Lines.Select(item => item.Label).ToList();

        Assert.Equal(["Open song…", "Save as…", "Save a copy…", "Rename file…", "Delete song…", "Close song"],
            [EditorMenuBar.OpenSongLine, EditorMenuBar.SaveAsLine, EditorMenuBar.SaveCopyLine, EditorMenuBar.RenameFileLine, EditorMenuBar.DeleteSongLine, EditorMenuBar.CloseSongLine]);
        Assert.All(new[] { EditorMenuBar.OpenSongLine, EditorMenuBar.SaveAsLine, EditorMenuBar.SaveCopyLine, EditorMenuBar.RenameFileLine, EditorMenuBar.DeleteSongLine, EditorMenuBar.CloseSongLine }, label => Assert.Contains(label, labels));
    }

    [Theory]
    [InlineData(0, "No delay")]
    [InlineData(25, "25 ms later")]
    [InlineData(300, "300 ms later")]
    public void LineDelayLabel_NamesEachChoiceOfThePlayLineLaterList(int milliseconds, string expected)
    {
        Assert.Equal("Play line later", EditorMenuBar.LineDelayMenuLine);
        Assert.Equal(expected, EditorMenuBar.LineDelayLabel(milliseconds));
    }

    [Fact]
    public void IsEnabled_TheViewSwitchesNeedASong_ThePlayPreferencesStayOn()
    {
        var noSong = new EditorMenuState(false, false, false, false, false, false, false, false, false);
        var viewSwitches = new[] { MenuSetting.FitWidth, MenuSetting.PianoRoll, MenuSetting.PianoRollSplit, MenuSetting.VelocityLane };
        var playPreferences = new[] { MenuSetting.PlayLoops, MenuSetting.Metronome, MenuSetting.CountIn, MenuSetting.PlayLineAsBar, MenuSetting.HearEnteredNotes, MenuSetting.MuteHiddenTracks, MenuSetting.PlayRepeats };

        Assert.All(viewSwitches, setting =>
        {
            var line = AllItems().First(item => item.Setting == setting);
            Assert.False(EditorMenuBar.IsEnabled(line, noSong));
            Assert.True(EditorMenuBar.IsEnabled(line, OpenSong));
        });
        var fitWidth = AllItems().First(item => item.Setting == MenuSetting.FitWidth);
        Assert.False(EditorMenuBar.IsEnabled(fitWidth, OpenSong with { IsPageLayout = false }));
        Assert.True(EditorMenuBar.IsEnabled(fitWidth, OpenSong with { IsPageLayout = true }));
        Assert.All(playPreferences, setting => Assert.True(EditorMenuBar.IsEnabled(AllItems().First(item => item.Setting == setting), noSong)));
    }

    [Fact]
    public void OnOffLines_AllCarryASetting_SoEveryOneShowsATick_AndSelectionModeNamesItsMode()
    {
        var withTick = new[] { EditorAction.InsertMode, EditorAction.ToggleFiles, EditorAction.ToggleDetails, EditorAction.ToggleFullScreen, EditorAction.ToggleFretboard, EditorAction.TogglePercussion, EditorAction.ToggleLayout };
        var noSong = new EditorMenuState(false, false, false, false, false, false, false, false, false);

        Assert.All(withTick, action =>
        {
            var line = AllItems().Single(item => item.Action == action);
            Assert.NotEqual(MenuSetting.None, line.Setting);
            Assert.True(EditorMenuBar.IsTickOnly(line.Setting));
        });
        Assert.True(EditorMenuBar.IsEnabled(AllItems().Single(item => item.Action == EditorAction.ToggleFiles), noSong));
        Assert.False(EditorMenuBar.IsEnabled(AllItems().Single(item => item.Action == EditorAction.ToggleFretboard), noSong));
        Assert.Equal("Selection mode: Add", EditorMenuBar.SelectionModeLine(SelectionMode.Add));
    }

    [Theory]
    [InlineData(0, "Off")]
    [InlineData(25, "25%")]
    [InlineData(100, "100%")]
    public void MetronomeVolumeLabel_NamesEachChoiceOfTheMetronomeVolumeList(int percent, string expected)
    {
        Assert.Equal("Metronome volume", EditorMenuBar.MetronomeVolumeMenuLine);
        Assert.Equal(expected, EditorMenuBar.MetronomeVolumeLabel(percent));
    }

    [Fact]
    public void MetronomeSoundAndCountInLengthLists_AreNamedInTheMoreMenu_WithTheirChoices()
    {
        Assert.Equal("Metronome sound", EditorMenuBar.MetronomeSoundMenuLine);
        Assert.Equal(["Click", "Claves"], Enum.GetValues<ClickSound>().Select(ClickSounds.Label));
        Assert.Equal("Count-in length", EditorMenuBar.CountInLengthMenuLine);
        Assert.Equal(["1 bar", "2 bars"], new[] { ClickSounds.OneBar, ClickSounds.TwoBars }.Select(ClickSounds.CountInLabel));
    }
    [Fact]
    public void ToolsMenu_HoldsScoreToolsInItsGroups_AndEveryRollToolUnderOnePianoRollSubmenu()
    {
        var tools = EditorMenuBar.Menus.Single(menu => menu.Title == EditorMenuBar.ToolsMenuTitle).Items.Where(item => item.IsGroup).ToList();
        var pianoRoll = tools.Single(item => item.Label == ToolRegistry.PianoRollMenuTitle);
        var scoreLines = tools.Where(item => item != pianoRoll).SelectMany(group => group.Children!).Select(line => line.Action!.Value).ToList();
        var rollLines = pianoRoll.Children!.SelectMany(group => group.Children!).Select(line => line.Action!.Value).ToList();

        Assert.All(scoreLines, action => Assert.DoesNotContain(EditorTools.Registry.ForAction(action)!.Id, RollToolIds));
        Assert.All(rollLines, action => Assert.Contains(EditorTools.Registry.ForAction(action)!.Id, RollToolIds));
        Assert.Contains(EditorAction.Slides, scoreLines);
        Assert.DoesNotContain(EditorAction.RollSlide, rollLines);
        Assert.Contains(EditorAction.FlipUpsideDown, rollLines);
        Assert.Equal(["Pitch", "Selection"], tools.Where(item => item != pianoRoll && item.Label is "Pitch" or "Selection").Select(item => item.Label).Distinct().Order());
    }

    [Theory]
    [InlineData(EditorAction.InvertIntervals, "Flip upside down")]
    [InlineData(EditorAction.FlipUpsideDown, "Mirror pitches")]
    [InlineData(EditorAction.Trill, "Trill")]
    [InlineData(EditorAction.RollTrill, "To trill")]
    [InlineData(EditorAction.Swing, "Groove and swing")]
    [InlineData(EditorAction.BendRamp, "Ramp note")]
    [InlineData(EditorAction.Bend, "Vibrato settings")]
    public void ToolWithATwin_NamesTheTwinInItsKeyWords(EditorAction action, string twin)
    {
        string words = EditorKeys.All.Single(row => row.Action == action).Words;

        Assert.Contains($"twin is {twin}", words);
    }

    [Fact]
    public void LinesThatOpenAWindow_EndInOneEllipsisSign_NeverThreeFullStops()
    {
        Assert.DoesNotContain(AllItems(), item => item.Label.Contains("..."));
        Assert.DoesNotContain(EditorTools.Registry.All, tool => tool.MenuLabel.Contains("..."));
        Assert.All(EditorTools.Registry.All.Where(tool => tool.Fields.Count > 0), tool => Assert.EndsWith(EditorMenuBar.DialogMark, tool.MenuLabel));
    }

    [Fact]
    public void ToolNames_AreInSentenceCase_ExceptMidiAndEuclidean()
    {
        string[] keptCapitals = ["MIDI", "Euclidean"];
        foreach (var tool in EditorTools.Registry.All)
        {
            var laterWords = tool.Label.Split(' ').Skip(1).Where(word => word.Length > 0 && char.IsUpper(word[0]) && !keptCapitals.Contains(word));
            Assert.True(!laterWords.Any(), $"{tool.Label} is not in sentence case");
        }
    }

    private static HashSet<string> RollToolIds => EditorTools.Registry.All.Where(EditorTools.Registry.IsRollTool).Select(tool => tool.Id).ToHashSet();
    [Fact]
    public void TheLinesOfTechnique_AreOnWithTheCursorOnANote_AndOffBehindTheLastNote()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" :1 3.6 |"), "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        var note = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0];
        screen.Cursor.MoveTo(note.Beat, StaffKind.Tab, (int)note.String, null);
        var technique = EditorMenuBar.Menus.Single(menu => menu.Title == "Note").Items.Single(item => item.Label == TechniqueMenu.Title);
        var pitch = technique.Children!.Single(group => group.Label == "Pitch");
        var marks = technique.Children!.Single(group => group.Label == "Accents");
        var touch = technique.Children!.Single(group => group.Label == "Touch");
        EditorMenuState Now() => new(true, true, true, true, false, false, false, false, true,
            HasItemUnderCursor: TechniqueMenu.HasItemUnderCursor(screen.Cursor));

        var onANote = Now();
        screen.Cursor.NextBeat();
        var behind = Now();

        Assert.All(marks.Children!, line => Assert.True(EditorMenuBar.IsEnabled(line, onANote)));
        Assert.All(touch.Children!, line => Assert.True(EditorMenuBar.IsEnabled(line, onANote)));
        Assert.All(marks.Children!, line => Assert.False(EditorMenuBar.IsEnabled(line, behind)));
        Assert.All(touch.Children!, line => Assert.False(EditorMenuBar.IsEnabled(line, behind)));
        Assert.True(EditorMenuBar.IsEnabled(pitch, onANote));
        Assert.False(EditorTools.IsEnabled(EditorTools.Registry.ForId("transpose")!, onANote));
    }
}
