using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing.Stage3;

/// <summary>Add voice and Remove voice (Bar menu): up to four voices on a staff, on the selected bars; kept by a Guitar Pro save, one undo step, a fifth voice refused.</summary>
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
        Assert.Equal("1: v1 full 5,6,7,8 ; v2 full 9,r / 2: v1 full 5,6,7,8", Read(screen.Score));
        Assert.Equal(1, screen.Cursor.VoiceIndex);

        Assert.True(screen.Undo().Success);
        Assert.Equal("1: v1 full 5,6,7,8 / 2: v1 full 5,6,7,8", Read(screen.Score));
        Assert.True(screen.Redo().Success);
        Assert.Equal("1: v1 full 5,6,7,8 ; v2 full 9,r / 2: v1 full 5,6,7,8", Read(screen.Score));
    }

    [Fact]
    public void EntryIntoVoice3OfABarWithOneVoice_MakesVoices2And3()
    {
        var screen = Open(OneVoice);
        screen.Cursor.SetVoice(3);

        Assert.True(screen.Entry.TypeFret(4).Success);

        Assert.Equal(1, screen.History.UndoSteps);
        Assert.Equal("1: v1 full 5,6,7,8 ; v2 full r ; v3 full 4,r / 2: v1 full 5,6,7,8", Read(screen.Score));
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
}
