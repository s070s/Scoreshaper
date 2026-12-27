using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing.Stage3;

/// <summary>Add voice and Remove voice (Voice menu): up to four voices on a staff, on the selected bars; kept by a Guitar Pro save, one undo step, a fifth voice refused.</summary>
[Collection(AlphaTabCollection.Name)]
public class Stage3VoiceTests
{
    private const string OneVoice = "\\title \"T\" . \\track \"G\" :4 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 |";

    // Four voices in bar 1 (frets 5, 7, 9, 11 on one string each) and one voice in bar 2.
    private const string FourVoices =
        "\\title \"T\" . \\track \"G\" :1 5.6 | :4 5.6 6.6 7.6 8.6 | \\voice :1 7.5 | r.1 | \\voice :1 9.4 | r.1 | \\voice :1 11.3 | r.1 |";

    private static Score Song(string alphaTex) => TestSongs.FromAlphaTex(alphaTex);

    /// <summary>Every bar: each voice that is not empty, as "its length in ticks of the bar's length, its notes' frets (r for a rest beat)".</summary>
    private static string Read(Score score) => string.Join(" / ", score.Tracks[0].Staves[0].Bars.Select(bar =>
    {
        double expected = bar.MasterBar.CalculateDuration();
        var voices = bar.Voices.Select((voice, index) => (voice, index)).Where(entry => !entry.voice.IsEmpty).Select(entry =>
            $"v{entry.index + 1} {(entry.voice.CalculateDuration() == expected ? "full" : "short")} " +
            string.Join(",", entry.voice.Beats.Select(beat => beat.Notes.Count == 0 ? "r" : string.Join("+", beat.Notes.Select(note => note.Fret)))));
        return $"{bar.Index + 1}: {string.Join(" ; ", voices)}";
    }));

    private static EditorScreen Open(string alphaTex) => new(new EditorSong(Song(alphaTex), "", SongPlace.New, [], []));

    private static BeatPosition Start(int bar) => new(0, 0, bar, 0, 0);

    [Fact]
    public void AddVoice_PutsAWholeBarRestVoiceInEverySelectedBar_KeptByASave_AndUndoneByUndo()
    {
        var score = Song(OneVoice);

        string applied = Stage2.Stage2MarkHelper.AssertKeptByASaveAndUndoneByUndo(score, new AddVoiceCommand(Start(0), 2), Read);

        Assert.Equal("1: v1 full 5,6,7,8 ; v2 full r / 2: v1 full 5,6,7,8 ; v2 full r", applied);
        Assert.Equal("1: v1 full 5,6,7,8 / 2: v1 full 5,6,7,8", Read(score));
    }

    [Fact]
    public void AddVoice_OnOneBar_LeavesTheNextBarWithFewerVoices()
    {
        var score = Song(OneVoice);

        Assert.True(new AddVoiceCommand(Start(1), 1).Apply(score).Success);
        var reopened = TestSongs.RoundTrip(score);

        Assert.Equal("1: v1 full 5,6,7,8 / 2: v1 full 5,6,7,8 ; v2 full r", Read(reopened));
    }

    [Fact]
    public void ThreeAddsMakeFourVoices_AndAFifthIsRefusedWithAPlainSentence_AndTheSongStays()
    {
        var score = Song(OneVoice);
        for (int added = 0; added < 3; added++)
        {
            Assert.True(new AddVoiceCommand(Start(0), 1).Apply(score).Success);
        }

        Assert.Equal(4, score.Tracks[0].Staves[0].Bars[0].Voices.Count);
        Assert.Equal("1: v1 full 5,6,7,8 ; v2 full r ; v3 full r ; v4 full r / 2: v1 full 5,6,7,8", Read(TestSongs.RoundTrip(score)));
        var before = EditTestHelper.SavedContent(score);

        var refused = new AddVoiceCommand(Start(0), 2).Apply(score);

        Assert.False(refused.Success);
        Assert.Equal("A staff has at most four voices: bar 1 has four already.", refused.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void NotesOfTwoVoicesAtTheSameTime_SoundAfterASaveAndReopen_AndEveryVoiceHasTheFullBarLength()
    {
        var score = Song(FourVoices);

        var reopened = TestSongs.RoundTrip(score);

        Assert.Equal(Read(score), Read(reopened));
        Assert.Equal("1: v1 full 5 ; v2 full 7 ; v3 full 9 ; v4 full 11 / 2: v1 full 5,6,7,8 ; v2 full r ; v3 full r ; v4 full r", Read(reopened));
        var sounding = reopened.Tracks[0].Staves[0].Bars[0].Voices.Select(voice => voice.Beats[0].Notes[0].Fret);
        Assert.Equal([5, 7, 9, 11], sounding);
    }

    [Fact]
    public void RemoveVoice_TakesTheChosenVoiceOut_TheLaterVoicesMoveUp_KeptByASave_AndUndoneByUndo()
    {
        var score = Song(FourVoices);

        string applied = Stage2.Stage2MarkHelper.AssertKeptByASaveAndUndoneByUndo(score, new RemoveVoiceCommand(Start(0), 1, 3), Read);

        Assert.StartsWith("1: v1 full 5 ; v2 full 7 ; v3 full 11 /", applied);
        Assert.Equal(4, score.Tracks[0].Staves[0].Bars[0].Voices.Count);
    }

    [Fact]
    public void RemoveVoice_OfAVoiceTheBarsDoNotHave_IsRefused_AndVoiceOneCannotGo()
    {
        var score = Song(OneVoice);

        Assert.Equal("The selected bars have no voice 2.", new RemoveVoiceCommand(Start(0), 2, 2).Apply(score).Message);
        Assert.Equal("Choose voice 2, 3 or 4: voice 1 stays.", new RemoveVoiceCommand(Start(0), 2, 1).Apply(score).Message);
    }

    [Fact]
    public void TheTools_RunOnTheSelectedBars_AsOneUndoStepEach_WithUndoAndRedo()
    {
        using var screen = Open(OneVoice);
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 1);

        var added = VoiceTool.AddRun(screen, new ToolValues());
        Assert.True(added.Success, added.Message);
        Assert.Equal("Undo Add voice", screen.History.UndoText);
        var withVoice = Read(screen.Score);

        var removed = VoiceTool.RemoveRun(screen, new ToolValues(new Dictionary<string, string> { [VoiceTool.NumberKey] = "2" }));
        Assert.True(removed.Success, removed.Message);
        Assert.Equal("Undo Remove voice 2", screen.History.UndoText);
        Assert.Equal("1: v1 full 5,6,7,8 / 2: v1 full 5,6,7,8", Read(screen.Score));

        Assert.True(screen.Undo().Success);
        Assert.Equal(withVoice, Read(screen.Score));
        Assert.True(screen.Redo().Success);
        Assert.Equal("1: v1 full 5,6,7,8 / 2: v1 full 5,6,7,8", Read(screen.Score));
    }

    [Fact]
    public void TheVoiceMenu_HasAddVoiceAndRemoveVoice_AndTheBarMenuNoLonger()
    {
        var lines = EditorMenuBar.Menus.Single(menu => menu.Title == EditorMenuBar.VoiceMenuTitle).Lines.Select(line => line.Label).ToList();
        var barLines = EditorMenuBar.Menus.Single(menu => menu.Title == "Bar").Lines.Select(line => line.Label).ToList();

        Assert.Contains("Add voice", lines);
        Assert.Contains("Remove voice…", lines);
        Assert.DoesNotContain("Add voice", barLines);
        Assert.DoesNotContain("Remove voice…", barLines);
        Assert.Equal("", EditorKeys.ShortcutOf(EditorAction.AddVoice));
    }

    [Fact]
    public void EntryIntoVoice2OfABarWithoutIt_MakesTheVoiceWithRestsAndTheNote_InOneUndoStep()
    {
        var screen = Open(OneVoice);
        screen.Cursor.SetVoice(2);

        var typed = screen.Entry.TypeFret(9);

        Assert.True(typed.Success, typed.Message);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.Equal("1: v1 full 5,6,7,8 ; v2 full 9,r,r / 2: v1 full 5,6,7,8", Read(screen.Score));
        Assert.Equal(1, screen.Cursor.VoiceIndex);

        Assert.True(screen.Undo().Success);
        Assert.Equal("1: v1 full 5,6,7,8 / 2: v1 full 5,6,7,8", Read(screen.Score));
        Assert.True(screen.Redo().Success);
        Assert.Equal("1: v1 full 5,6,7,8 ; v2 full 9,r,r / 2: v1 full 5,6,7,8", Read(screen.Score));
    }

    private const string NoVoice2 = "Bar 1 has no voice 2 yet: type a note or a rest first.";

    private static EditResult Press(EditorScreen screen, string key)
    {
        var toolbar = new EditorToolbar(screen);
        var actions = new EditorKeyActions(screen, toolbar);
        return key switch
        {
            "shorter" => actions.Do(EditorAction.ShorterNote),
            "longer" => actions.Do(EditorAction.LongerNote),
            "delete" => actions.Do(EditorAction.Delete),
            "dot" => toolbar.ToggleDot(),
            "triplet" => toolbar.Triplet(),
            "tie" => toolbar.Tie(),
            "split" => toolbar.Split(),
            "join" => toolbar.Join(),
            "clear" => toolbar.ClearBar(),
            _ => throw new ArgumentOutOfRangeException(nameof(key)),
        };
    }

    [Theory]
    [InlineData("shorter")]
    [InlineData("longer")]
    [InlineData("delete")]
    [InlineData("dot")]
    [InlineData("triplet")]
    [InlineData("tie")]
    [InlineData("split")]
    [InlineData("join")]
    [InlineData("clear")]
    public void WithAVoiceTheBarDoesNotHave_AKeyLeavesTheSongAsItIs(string key)
    {
        var screen = Open(OneVoice);
        screen.Cursor.SetVoice(2);

        var result = Press(screen, key);

        Assert.Equal("1: v1 full 5,6,7,8 / 2: v1 full 5,6,7,8", Read(screen.Score));
        Assert.Equal(0, screen.History.UndoSteps);
        Assert.Equal(key is "shorter" or "longer" or "dot" ? "" : NoVoice2, result.Success ? "" : result.Message);
    }

    [Fact]
    public void DotAndThenAFret_GivesTheNewVoiceADottedNote()
    {
        var screen = Open(OneVoice);
        screen.Cursor.SetVoice(2);

        Assert.True(Press(screen, "dot").Success);
        Assert.True(screen.Entry.TypeFret(9).Success);

        Assert.Equal(1, screen.Score.Tracks[0].Staves[0].Bars[0].Voices[1].Beats[0].Dots);
    }

    [Fact]
    public void ShorterAndThenAFret_GivesTheNewVoiceANoteOfThatLength()
    {
        var screen = Open(OneVoice);
        screen.Cursor.SetVoice(2);

        Assert.True(Press(screen, "shorter").Success);
        Assert.True(screen.Entry.TypeFret(9).Success);

        var entered = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[1].Beats[0];
        Assert.Equal(Duration.Eighth, entered.Duration);
        Assert.Equal(9, (int)entered.Notes[0].Fret);
        Assert.Equal(Duration.Quarter, screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Duration);
    }

    [Fact]
    public void WithTheVoiceInTheBar_TheSameKeyChangesThatVoiceOnly()
    {
        var screen = Open(FourVoices);
        screen.Cursor.SetVoice(2);

        Assert.True(Press(screen, "delete").Success);

        Assert.StartsWith("1: v1 full 5 ; v2 full r ; v3 full 9 ; v4 full 11 /", Read(screen.Score));
    }

    [Fact]
    public void ChoosingAVoice_LetsGoOfAClickedNoteOfAnotherVoice_SoDeleteRemovesNothing()
    {
        var screen = Open(OneVoice);
        screen.Selection.SelectBeat(screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0]);

        Assert.True(screen.ChooseVoice(2).Success);
        var result = Press(screen, "delete");

        Assert.True(screen.Selection.IsEmpty);
        Assert.Equal(NoVoice2, result.Message);
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void ChoosingAVoice_KeepsAPassageOverTwoBars()
    {
        var screen = Open(OneVoice);
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 1);

        var actions = new EditorKeyActions(screen, new EditorToolbar(screen));
        Assert.True(actions.Do(EditorKeys.Find("D2", ctrl: true, shift: false, alt: true)!, "D2").Success);

        Assert.False(screen.Selection.IsEmpty);
    }

    [Fact]
    public void ADrumOfVoice1_IsAddedInVoice2_AndVoice1Stays()
    {
        var screen = Open("\\title \"T\" . \\track \"Drums\" \\instrument percussion :4 36 38 42 49 |");
        screen.Cursor.SetVoice(2);

        Assert.True(PaneEntry.ToggleDrum(screen, 36).Success);

        var bar = screen.Score.Tracks[0].Staves[0].Bars[0];
        Assert.Single(bar.Voices[0].Beats[0].Notes);
        Assert.Single(bar.Voices[1].Beats[0].Notes);
    }

    [Fact]
    public void EntryIntoVoice3OfABarWithOneVoice_MakesVoices2And3()
    {
        var screen = Open(OneVoice);
        screen.Cursor.SetVoice(3);

        Assert.True(screen.Entry.TypeFret(4).Success);

        Assert.Equal(1, screen.History.UndoSteps);
        Assert.Equal("1: v1 full 5,6,7,8 ; v2 full r ; v3 full 4,r,r / 2: v1 full 5,6,7,8", Read(screen.Score));
    }

    [Fact]
    public void EntryIntoAVoiceTheBarHas_ChangesThatVoiceOnly()
    {
        var screen = Open(FourVoices);
        screen.Cursor.SetVoice(3);

        Assert.True(screen.Entry.TypeFret(2).Success);

        Assert.StartsWith("1: v1 full 5 ; v2 full 7 ; v3 full 9+2 ; v4 full 11 /", Read(screen.Score));
        Assert.Equal(2, screen.Cursor.VoiceIndex);
    }

    [Fact]
    public void TheActiveVoiceStaysWhenTheCursorMovesToAnotherBar_AndTheStatusLineAndCursorShapeShowIt()
    {
        var screen = Open(OneVoice);
        Assert.True(screen.Apply(new AddVoiceCommand(Start(0), 1)).Success);
        var toolbar = new EditorToolbar(screen);
        Assert.Equal("Voice 1", toolbar.Status().Voice);

        Assert.True(screen.Cursor.SetVoice(2).Success);
        screen.Cursor.NextBar();
        Assert.Equal(1, screen.Cursor.Bar);
        Assert.Equal(1, screen.Cursor.ActiveVoice);
        Assert.Equal("Voice 2", toolbar.Status().Voice);
        Assert.Equal(0, screen.Cursor.VoiceIndex);

        screen.Cursor.PreviousBar();
        Assert.Equal(1, screen.Cursor.VoiceIndex);
        Assert.Equal(1, screen.Cursor.Position!.Voice);
    }

    [Fact]
    public void CtrlAlt1To4ChooseTheVoice_AndOtherVoicesAreRefused()
    {
        var screen = Open(OneVoice);
        var actions = new EditorKeyActions(screen, new EditorToolbar(screen));

        var key = EditorKeys.Find("D3", ctrl: true, shift: false, alt: true);
        Assert.Equal(EditorAction.ActiveVoice, key?.Action);
        Assert.True(actions.Do(key!, "D3").Success);
        Assert.Equal(2, screen.Cursor.ActiveVoice);
        Assert.Equal("Ctrl+Alt+1-4", EditorKeys.ShortcutOf(EditorAction.ActiveVoice));

        Assert.False(screen.Cursor.SetVoice(5).Success);
        Assert.False(screen.Cursor.SetVoice(0).Success);
        Assert.Equal(2, screen.Cursor.ActiveVoice);
    }

    [Fact]
    public void TheCursorShapesCarryTheActiveVoice_ForTheVoiceColour()
    {
        var screen = Open(FourVoices);
        screen.Cursor.SetVoice(2);

        var shapes = EditorOverlay.Build(screen);

        Assert.True(shapes.Count == 0 || shapes.Where(shape => shape.Kind is OverlayKind.CursorColumn or OverlayKind.CursorNote).All(shape => shape.Voice == 1));
    }

    // Three tracks, the second with rests in bar 2: merged as voices, bar 2 has voices 1 and 3 but no voice 2.
    private const string ThreeTracks = "\\title \"T\" . \\track \"A\" :4 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 | "
        + "\\track \"B\" :4 5.5 6.5 7.5 8.5 | r r r r | \\track \"C\" :4 5.4 6.4 7.4 8.4 | 5.4 6.4 7.4 8.4 |";

    private static Score VoicesOneAndThree()
    {
        var score = Song(ThreeTracks);
        Assert.True(new MergeTracksAsVoicesCommand([0, 1, 2]).Apply(score).Success);
        return score;
    }

    [Fact]
    public void TypingIntoAVoiceBetweenTwoOthers_FillsThatVoice_AsOneUndoStep()
    {
        using var screen = new EditorScreen(new EditorSong(VoicesOneAndThree(), "", SongPlace.New, [], []));
        var before = EditTestHelper.SavedContent(screen.Score);
        screen.Cursor.GoToBar(1);
        screen.Cursor.SetVoice(2);

        var typed = screen.Entry.TypeFret(3);

        Assert.True(typed.Success, typed.Message);
        Assert.Contains("2: v1 full 5,6,7,8 ; v2 full 3", Read(screen.Score));
        Assert.Contains("; v3 full 5,6,7,8", Read(screen.Score));
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void MoveAndCopyToAVoiceBetweenTwoOthers_FillThatVoice_KeptByASave_AndUndone()
    {
        var note = new SelectedItem(new BeatPosition(0, 0, 1, 0, 0), null);

        string moved = Stage2.Stage2MarkHelper.AssertKeptByASaveAndUndoneByUndo(VoicesOneAndThree(), new MoveToVoiceCommand([note], 2), Read);
        string copied = Stage2.Stage2MarkHelper.AssertKeptByASaveAndUndoneByUndo(VoicesOneAndThree(), new CopyVoiceCommand(0, 0, 1, 1, 1, 2, false), Read);

        Assert.EndsWith("2: v1 full r,6,7,8 ; v2 full 5,r,r ; v3 full 5,6,7,8", moved);
        Assert.EndsWith("2: v1 full 5,6,7,8 ; v2 full 5,6,7,8 ; v3 full 5,6,7,8", copied);
    }

    // Voice 2 has notes in bar 1 and rests in bar 2; voice 3 is one bass note held over the bar line.
    private const string HeldBass =
        "\\title \"T\" . \\track \"G\" :4 5.1 5.1 5.1 5.1 | 5.1 5.1 5.1 5.1 | \\voice :4 7.3 7.3 7.3 7.3 | r r r r | \\voice :1 3.6 | -.6 |";

    /// <summary>Every bar: each voice that is not empty with its number, its frets and "~" on a held note.</summary>
    private static string Held(Score score) => string.Join(" / ", score.Tracks[0].Staves[0].Bars.Select(bar =>
        string.Join(" ; ", bar.Voices.Select((voice, index) => (voice, index)).Where(entry => !entry.voice.IsEmpty).Select(entry =>
            $"v{entry.index + 1} " + string.Join(",", entry.voice.Beats.Select(beat =>
                beat.Notes.Count == 0 ? "r" : string.Join("+", beat.Notes.Select(note => $"{note.Fret}{(note.IsTieDestination ? "~" : "")}"))))))));

    /// <summary>Makes the voice of the bar one the bar does not use.</summary>
    private static Score WithoutVoice(Score score, int bar, int voice)
    {
        var unused = score.Tracks[0].Staves[0].Bars[bar].Voices[voice];
        unused.Beats.Clear();
        unused.AddBeat(new Beat { IsEmpty = true, Duration = Duration.Quarter });
        AddVoiceCommand.Finish([unused.Bar]);
        return score;
    }

    private static void AssertGapClosed(Func<Score> song, Func<IEditCommand> command, string expected)
    {
        var score = song();

        var result = command().Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(expected, Held(score));
        Assert.Equal(expected, Held(TestSongs.RoundTrip(score)));
        EditTestHelper.AssertUndoRestoresBytes(song(), command());
        EditTestHelper.AssertRedoRepeatsApply(song(), command());
    }

    [Fact]
    public void DeleteEmptyRestsAndRemoveVoice_KeepTheNumberOfAVoiceThatHoldsANoteOverTheBarLine()
    {
        const string kept = "v1 5,5,5,5 ; v2 7,7,7,7 ; v3 3 / v1 5,5,5,5 ; v3 3~";

        AssertGapClosed(() => Song(HeldBass), () => new DeleteEmptyRestsCommand([new SelectedItem(Start(0), null), new SelectedItem(Start(1), null)]), kept);
        AssertGapClosed(() => Song(HeldBass), () => new RemoveVoiceCommand(Start(1), 1, 2), kept);
    }

    [Fact]
    public void RemoveVoice_ClosesTheGapAlsoInABarThatDoesNotUseTheVoice_AndTheHeldNoteStays()
    {
        AssertGapClosed(() => WithoutVoice(Song(HeldBass), 1, 1), () => new RemoveVoiceCommand(Start(0), 2, 2), "v1 5,5,5,5 ; v2 3 / v1 5,5,5,5 ; v2 3~");
        AssertGapClosed(
            () => WithoutVoice(Song("\\title \"T\" . \\track \"G\" :1 5.1 | 5.1 | \\voice :1 7.3 | r | \\voice :1 9.4 | 9.4 |"), 1, 1),
            () => new RemoveVoiceCommand(Start(0), 2, 2),
            "v1 5 ; v2 9 / v1 5 ; v2 9");
    }

    [Fact]
    public void RemoveVoice_OfAVoiceHeldIntoABarThatKeepsIt_DoesNotTieThatNoteToTheNextVoice()
    {
        const string song = "\\title \"T\" . \\track \"G\" :1 5.1 | 5.1 | \\voice :1 7.3 | -.3 | \\voice :1 9.3 | r |";

        AssertGapClosed(() => Song(song), () => new RemoveVoiceCommand(Start(0), 1, 2), "v1 5 ; v3 9 / v1 5 ; v2 7 ; v3 r");
    }
}
