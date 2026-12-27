using System.Globalization;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing.Stage3;

/// <summary>Move to voice, Copy voice to… and Swap (Voice menu): a rest stays, ties move whole, a clash is refused; kept by a Guitar Pro save, one undo step, sounding notes unchanged.</summary>
[Collection(AlphaTabCollection.Name)]
public class Stage3VoiceMoveTests
{
    private const string OneVoice = "\\title \"T\" . \\track \"G\" :4 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 |";

    // Four voices in bar 1 (frets 5, 7, 9, 11 on one string each) and one voice in bar 2.
    private const string FourVoices =
        "\\title \"T\" . \\track \"G\" :1 5.6 | :4 5.6 6.6 7.6 8.6 | \\voice :1 7.5 | r.1 | \\voice :1 9.4 | r.1 | \\voice :1 11.3 | r.1 |";

    // A note at the end of bar 1 tied to the whole note of bar 2.
    private const string TiedNote = "\\title \"T\" . \\track \"G\" :2 5.6 5.6 | :1 -.6 | 7.6 |";

    private static Score Song(string alphaTex) => TestSongs.FromAlphaTex(alphaTex);

    /// <summary>Every bar: each voice that is not empty, as "its notes' frets (r for a rest beat)".</summary>
    private static string Read(Score score) => string.Join(" / ", score.Tracks[0].Staves[0].Bars.Select(bar =>
    {
        var voices = bar.Voices.Select((voice, index) => (voice, index)).Where(entry => !entry.voice.IsEmpty).Select(entry =>
            $"v{entry.index + 1} " + string.Join(",", entry.voice.Beats.Select(beat => beat.Notes.Count == 0 ? "r" : string.Join("+", beat.Notes.Select(note => note.Fret)))));
        return $"{bar.Index + 1}: {string.Join(" ; ", voices)}";
    }));

    /// <summary>What sounds, whatever voice holds it: bar, start in ticks, fret, tied or not, sorted.</summary>
    private static List<string> Sounding(Score score) =>
        [.. score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes.Select(note =>
            $"{beat.Voice.Bar.Index}@{Math.Round(beat.DisplayStart)}:{note.Fret}{(note.IsTieDestination ? "~" : "")}:{Math.Round(beat.DisplayDuration)}")).Order()];

    private static EditorScreen Open(string alphaTex) => new(new EditorSong(Song(alphaTex), "", SongPlace.New, [], []));

    private static SelectedItem Item(int bar, int voice, int beat) => new(new BeatPosition(0, 0, bar, voice, beat), null);

    private static ToolValues Values(int from, int to, string mode, int firstBar = 0, int lastBar = 0) => new(new Dictionary<string, string>
    {
        [VoiceMoveTool.FromKey] = from.ToString(CultureInfo.InvariantCulture),
        [VoiceMoveTool.ToKey] = to.ToString(CultureInfo.InvariantCulture),
        [VoiceMoveTool.ModeKey] = mode,
        [VoiceMoveTool.FirstBarKey] = firstBar.ToString(CultureInfo.InvariantCulture),
        [VoiceMoveTool.LastBarKey] = lastBar.ToString(CultureInfo.InvariantCulture),
    });

    [Fact]
    public void Move_PutsTheNoteInTheOtherVoice_ARestStaysBehind_KeptByASave_AndUndoneByUndo()
    {
        var score = Song(OneVoice);
        var sounding = Sounding(score);

        string applied = Stage2.Stage2MarkHelper.AssertKeptByASaveAndUndoneByUndo(score, new MoveToVoiceCommand([Item(0, 0, 1)], 2), Read);

        Assert.Equal("1: v1 5,r,7,8 ; v2 r,6,r / 2: v1 5,6,7,8", applied);
        Assert.True(new MoveToVoiceCommand([Item(0, 0, 1)], 2).Apply(score).Success);
        Assert.Equal(sounding, Sounding(score));
    }

    [Fact]
    public void Move_SoundingNotesStayTheSame_AfterTheMoveAndAfterASaveAndReopen()
    {
        var score = Song(OneVoice);
        var sounding = Sounding(score);

        Assert.True(new MoveToVoiceCommand([Item(0, 0, 0), Item(0, 0, 3), Item(1, 0, 2)], 3).Apply(score).Success);

        Assert.Equal(sounding, Sounding(score));
        Assert.Equal(sounding, Sounding(TestSongs.RoundTrip(score)));
        Assert.Equal("1: v1 r,6,7,r ; v2 r ; v3 5,r,r,8 / 2: v1 5,6,r,8 ; v2 r ; v3 r,7,r", Read(score));
    }

    [Fact]
    public void Move_ATiedNoteTakesItsWholeTieChain_AlsoIntoTheNextBar_AndTheTieSurvivesASave()
    {
        var score = Song(TiedNote);
        var sounding = Sounding(score);

        string applied = Stage2.Stage2MarkHelper.AssertKeptByASaveAndUndoneByUndo(score, new MoveToVoiceCommand([Item(0, 0, 1)], 2), Read);

        Assert.Equal("1: v1 5,r ; v2 r,5 / 2: v1 r ; v2 5 / 3: v1 7", applied);
        Assert.True(new MoveToVoiceCommand([Item(0, 0, 1)], 2).Apply(score).Success);
        Assert.Equal(sounding, Sounding(score));
        var reopened = TestSongs.RoundTrip(score);
        Assert.Equal(sounding, Sounding(reopened));
        Assert.True(reopened.Tracks[0].Staves[0].Bars[1].Voices[1].Beats[0].Notes[0].IsTieDestination);
    }

    [Fact]
    public void Move_OntoNotesAtTheSameTime_IsRefusedWithAPlainSentence_AndTheSongStays()
    {
        var score = Song(FourVoices);
        var before = EditTestHelper.SavedContent(score);

        var refused = new MoveToVoiceCommand([Item(0, 0, 0)], 2).Apply(score);

        Assert.False(refused.Success);
        Assert.Equal("Voice 2 has notes at the same time in bar 1, so nothing was moved.", refused.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void Move_RefusesARestSelection_NotesAlreadyInTheVoice_AndAWrongVoice()
    {
        var score = Song("\\title \"T\" . \\track \"G\" :4 r 6.6 7.6 8.6 |");

        Assert.Equal("Select the notes to move first.", new MoveToVoiceCommand([Item(0, 0, 0)], 2).Apply(score).Message);
        Assert.Equal("The selected notes are in voice 1 already.", new MoveToVoiceCommand([Item(0, 0, 1)], 1).Apply(score).Message);
        Assert.Equal("Choose voice 1, 2, 3 or 4.", new MoveToVoiceCommand([Item(0, 0, 1)], 5).Apply(score).Message);
        Assert.Equal("Nothing is selected.", new MoveToVoiceCommand([], 2).Apply(score).Message);
    }

    [Fact]
    public void Move_OfTheFirstBeatOfTheSong_KeepsOneInstrumentAutomation_AndUndoPutsItBack()
    {
        var score = Song(OneVoice);
        int automations = Song(OneVoice).Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Automations).Count();

        Stage2.Stage2MarkHelper.AssertKeptByASaveAndUndoneByUndo(score, new MoveToVoiceCommand([Item(0, 0, 0)], 2), Read);
        Assert.True(new MoveToVoiceCommand([Item(0, 0, 0)], 2).Apply(score).Success);

        Assert.Equal(automations, score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Automations).Count());
        Assert.Equal(automations, TestSongs.RoundTrip(score).Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Automations).Count());
    }

    [Fact]
    public void Move_OfATripletNote_LeavesTripletRestsAround_KeptByASave_AndUndoneByUndo()
    {
        var score = Song("\\title \"T\" . \\track \"G\" :8 3.6 {tu 3} 5.6 {tu 3} 7.6 {tu 3} :4 3.6 5.6 7.6 |");
        var sounding = Sounding(score);

        string applied = Stage2.Stage2MarkHelper.AssertKeptByASaveAndUndoneByUndo(score, new MoveToVoiceCommand([Item(0, 0, 0)], 2), Read);

        Assert.Equal("1: v1 r,5,7,3,5,7 ; v2 3,r,r,r,r,r", applied);
        Assert.True(new MoveToVoiceCommand([Item(0, 0, 0)], 2).Apply(score).Success);
        Assert.Equal(sounding, Sounding(score));
        Assert.Equal(sounding, Sounding(TestSongs.RoundTrip(score)));
    }

    /// <summary>A move that writes rests without end fails the test instead of holding up the run.</summary>
    private static Task WithinTimeLimit(Action test) => Task.Run(test).WaitAsync(TimeSpan.FromSeconds(30));

    /// <summary>Every beat of the first bar by voice: "g" for a grace note, the frets or "r", "t" for a tuplet beat.</summary>
    private static string ReadBeats(Score score) => string.Join(" ; ", score.Tracks[0].Staves[0].Bars[0].Voices.Where(voice => !voice.IsEmpty).Select(voice =>
        string.Join(",", voice.Beats.Select(beat =>
            (beat.GraceType == GraceType.None ? "" : "g")
            + (beat.Notes.Count == 0 ? "r" : string.Join("+", beat.Notes.Select(note => note.IsPercussion ? "x" : note.Fret.ToString(CultureInfo.InvariantCulture))))
            + (beat.TupletNumerator > 1 ? "t" : "")))));

    private const string TripletThenGrace = "\\title \"T\" . \\track \"G\" :4 5.6{tu 3} 6.6{tu 3} 7.6{tu 3} ";

    [Theory]
    [InlineData(":8 8.6{gr} :4 9.6 10.6 |", "rt,6t,7t,g8,9,10 ; 5t,rt,rt,r,r")]
    [InlineData(":8 8.6{gr ob} :4 9.6 10.6 |", "rt,6t,7t,g8,9,10 ; 5t,rt,rt,r,r")]
    [InlineData(":16 8.6{gr} 11.6{gr} :4 9.6 10.6 |", "rt,6t,7t,g8,g11,9,10 ; 5t,rt,rt,r,r")]
    public Task Move_OfATripletNoteBesideAGraceNoteThatStays_Ends_AndTheGraceNoteStaysWithItsNote(string rest, string expected) => WithinTimeLimit(() =>
    {
        var score = Song(TripletThenGrace + rest);

        string applied = Stage2.Stage2MarkHelper.AssertKeptByASaveAndUndoneByUndo(score, new MoveToVoiceCommand([Item(0, 0, 0)], 2), ReadBeats);

        Assert.Equal(expected, applied);
    });

    [Fact]
    public Task Move_OfATripletHitBesideAFlam_Ends_AndTheFlamStaysWithItsHit() => WithinTimeLimit(() =>
    {
        var score = Song("\\title \"T\" . \\track \"D\" \\instrument percussion :4 42{tu 3} 42{tu 3} 42{tu 3} 38 42 |");
        Assert.True(new FlamCommand([Item(0, 0, 3)], isOn: true).Apply(score).Success);

        string applied = Stage2.Stage2MarkHelper.AssertKeptByASaveAndUndoneByUndo(score, new MoveToVoiceCommand([Item(0, 0, 0)], 2), ReadBeats);

        Assert.Equal("rt,xt,xt,gx,x,x ; xt,rt,rt,r,r", applied);
    });

    [Fact]
    public Task SplitIntoVoices_OfATripletBesideAGraceNote_Ends_AndUndoGivesTheSongBack() => WithinTimeLimit(() =>
    {
        var score = Song(TripletThenGrace + ":8 8.6{gr} :4 9.6 10.6 |");
        NotePerformances.Set(score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0], new NotePerformance(LengthTicks: 1280));
        var command = new SplitIntoVoicesCommand([Item(0, 0, 0), Item(0, 0, 1), Item(0, 0, 2)]);

        string applied = Stage2.Stage2MarkHelper.AssertKeptByASaveAndUndoneByUndo(score, command, ReadBeats);

        Assert.Equal("5t,rt,7t,g8,9,10 ; rt,6t,rt,r,r", applied);
    });

    [Fact]
    public void Move_IntoAVoiceThatOnlyAMiddleBarHas_MakesItInTheOtherBars_AndUndoGivesTheSongBack()
    {
        var score = Song("\\title \"T\" . \\track \"G\" :4 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 |");
        Assert.True(new AddVoiceCommand(new BeatPosition(0, 0, 1, 0, 0), 1).Apply(score).Success);

        string applied = Stage2.Stage2MarkHelper.AssertKeptByASaveAndUndoneByUndo(score, new MoveToVoiceCommand([Item(0, 0, 0), Item(1, 0, 1), Item(2, 0, 2)], 3), Read);

        Assert.Equal("1: v1 r,6,7,8 ; v2 r ; v3 5,r,r / 2: v1 5,r,7,8 ; v2 r ; v3 r,6,r / 3: v1 5,6,r,8 ; v2 r ; v3 r,7,r", applied);
    }

    [Fact]
    public void Move_AndMoveBack_LeavesRestsInTheOtherVoice()
    {
        var score = Song(FourVoices);

        Assert.False(new MoveToVoiceCommand([Item(0, 1, 0)], 1).Apply(score).Success);
        Assert.Equal("1: v1 5 ; v2 7 ; v3 9 ; v4 11 / 2: v1 5,6,7,8 ; v2 r ; v3 r ; v4 r", Read(score));

        Assert.True(new MoveToVoiceCommand([Item(1, 0, 1)], 2).Apply(score).Success);
        Assert.True(new MoveToVoiceCommand([Item(1, 1, 1)], 1).Apply(score).Success);
        Assert.Equal("1: v1 5 ; v2 7 ; v3 9 ; v4 11 / 2: v1 5,6,7,8 ; v2 r,r,r ; v3 r ; v4 r", Read(score));
    }

    [Fact]
    public void Copy_ReplacesTheTargetVoice_InTheChosenBars_KeptByASave_AndUndoneByUndo()
    {
        var score = Song(FourVoices);

        string applied = Stage2.Stage2MarkHelper.AssertKeptByASaveAndUndoneByUndo(score, new CopyVoiceCommand(0, 0, 0, 1, 1, 3, false), Read);

        Assert.Equal("1: v1 5 ; v2 7 ; v3 5 ; v4 11 / 2: v1 5,6,7,8 ; v2 r ; v3 5,6,7,8 ; v4 r", applied);
    }

    [Fact]
    public void Swap_ExchangesTwoVoices_KeptByASave_AndUndoneByUndo()
    {
        var score = Song(FourVoices);

        string applied = Stage2.Stage2MarkHelper.AssertKeptByASaveAndUndoneByUndo(score, new CopyVoiceCommand(0, 0, 0, 0, 1, 3, true), Read);

        Assert.Equal("1: v1 9 ; v2 7 ; v3 5 ; v4 11 / 2: v1 5,6,7,8 ; v2 r ; v3 r ; v4 r", applied);
    }

    [Fact]
    public void Swap_WithAVoiceTheBarLacks_MakesItWithRests_AndSoundingNotesStay()
    {
        var score = Song(OneVoice);
        var sounding = Sounding(score);

        Assert.True(new CopyVoiceCommand(0, 0, 0, 1, 1, 2, true).Apply(score).Success);

        Assert.Equal("1: v1 r ; v2 5,6,7,8 / 2: v1 r ; v2 5,6,7,8", Read(score));
        Assert.Equal(sounding, Sounding(score));
        Assert.Equal(sounding, Sounding(TestSongs.RoundTrip(score)));
    }

    [Fact]
    public void Copy_RefusesTheSameVoice_ABarRangeWithoutTheVoice_AndAndLeavesTheSongAlone()
    {
        var score = Song(OneVoice);
        var before = EditTestHelper.SavedContent(score);

        Assert.Equal("Choose two different voices.", new CopyVoiceCommand(0, 0, 0, 1, 2, 2, false).Apply(score).Message);
        Assert.Equal("Choose voices 1 to 4.", new CopyVoiceCommand(0, 0, 0, 1, 0, 2, false).Apply(score).Message);
        Assert.Equal("The bars have no voice 2 to copy.", new CopyVoiceCommand(0, 0, 0, 1, 2, 3, false).Apply(score).Message);
        Assert.Equal("The bars have neither voice 2 nor voice 3.", new CopyVoiceCommand(0, 0, 0, 1, 2, 3, true).Apply(score).Message);
        Assert.Equal("Select the bars first.", new CopyVoiceCommand(0, 0, 5, 6, 1, 2, false).Apply(score).Message);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void CopyTool_WithNoBarsSelected_CopiesTheWholeSong_AsOneUndoStep_WithUndoAndRedo()
    {
        using var screen = Open(OneVoice);

        var copied = VoiceMoveTool.CopyRun(screen, Values(1, 2, VoiceMoveTool.CopyChoice));

        Assert.True(copied.Success, copied.Message);
        Assert.Equal("Undo Copy voice", screen.History.UndoText);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.Equal("1: v1 5,6,7,8 ; v2 5,6,7,8 / 2: v1 5,6,7,8 ; v2 5,6,7,8", Read(screen.Score));
        Assert.True(screen.Undo().Success);
        Assert.Equal("1: v1 5,6,7,8 / 2: v1 5,6,7,8", Read(screen.Score));
        Assert.True(screen.Redo().Success);
        Assert.Equal("1: v1 5,6,7,8 ; v2 5,6,7,8 / 2: v1 5,6,7,8 ; v2 5,6,7,8", Read(screen.Score));
    }

    [Fact]
    public void CopyTool_UsesTheSelectedBars_OrTheBarsTypedInTheWindow_AndSwapIsOneChoice()
    {
        using var screen = Open(OneVoice);
        screen.Selection.SelectBars(screen.Score, 0, 0, 1, 1);

        Assert.True(VoiceMoveTool.CopyRun(screen, Values(1, 2, VoiceMoveTool.CopyChoice)).Success);
        Assert.Equal("1: v1 5,6,7,8 / 2: v1 5,6,7,8 ; v2 5,6,7,8", Read(screen.Score));

        var swapped = VoiceMoveTool.CopyRun(screen, Values(1, 2, VoiceMoveTool.SwapChoice, firstBar: 1, lastBar: 1));
        Assert.True(swapped.Success, swapped.Message);
        Assert.Equal("Undo Swap voices", screen.History.UndoText);
        Assert.Equal("1: v1 r ; v2 5,6,7,8 / 2: v1 5,6,7,8 ; v2 5,6,7,8", Read(screen.Score));
    }

    [Fact]
    public void MoveTool_RunsOnTheSelection_AsOneUndoStep_WithUndoAndRedo()
    {
        using var screen = Open(OneVoice);
        screen.Selection.SelectBeat(screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[2]);

        var moved = VoiceMoveTool.MoveRun(screen, 4);

        Assert.True(moved.Success, moved.Message);
        Assert.Equal("Undo Move to voice 4", screen.History.UndoText);
        Assert.Equal("1: v1 5,6,r,8 ; v2 r ; v3 r ; v4 r,7,r / 2: v1 5,6,7,8", Read(screen.Score));
        Assert.True(screen.Undo().Success);
        Assert.Equal("1: v1 5,6,7,8 / 2: v1 5,6,7,8", Read(screen.Score));
        Assert.True(screen.Redo().Success);
        Assert.Equal("1: v1 5,6,r,8 ; v2 r ; v3 r ; v4 r,7,r / 2: v1 5,6,7,8", Read(screen.Score));
    }

    [Fact]
    public void TheVoiceMenu_HasMoveToVoiceOneToFour_AndCopyVoiceTo_WithNoKeys_AndTheToolsAreRegistered()
    {
        var voice = EditorMenuBar.Menus.Single(menu => menu.Title == EditorMenuBar.VoiceMenuTitle);
        var edit = EditorMenuBar.Menus.Single(menu => menu.Title == "Edit");
        var move = voice.Items.Single(item => item.Label == "Move to voice");

        Assert.Equal(["Voice 1", "Voice 2", "Voice 3", "Voice 4"], move.Children!.Select(line => line.Label));
        Assert.Contains("Copy voice to…", voice.Lines.Select(line => line.Label));
        Assert.DoesNotContain(edit.Items, item => item.Label == "Move to voice");
        Assert.DoesNotContain("Copy voice to…", edit.Lines.Select(line => line.Label));
        Assert.All(
            new[] { EditorAction.MoveToVoice1, EditorAction.MoveToVoice2, EditorAction.MoveToVoice3, EditorAction.MoveToVoice4, EditorAction.CopyVoice },
            action => Assert.Equal("", EditorKeys.ShortcutOf(action)));
        Assert.NotNull(EditorTools.Registry.ForId("move-to-voice-3"));
        Assert.Equal(VoiceMoveTool.Fields, EditorTools.Registry.ForId("copy-voice")!.Fields);
    }

    // A chord of three notes (strings 1, 2 and 3 as alphaTab counts them, lowest first) and three single notes.
    private const string Chord = "\\title \"T\" . \\track \"G\" :4 (5.6 7.5 9.4) 6.6 7.6 8.6 |";

    private static SelectedItem NoteItem(int bar, int beat, int stringNumber) => new(new BeatPosition(0, 0, bar, 0, beat), stringNumber);

    /// <summary>Every beat with notes as "bar, voice, start in ticks: frets".</summary>
    private static List<string> ByVoice(Score score) =>
        [.. score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).Where(beat => beat.Notes.Count > 0).Select(beat =>
            $"{beat.Voice.Bar.Index} v{beat.Voice.Index + 1} {Math.Round(beat.DisplayStart)}:{string.Join("+", beat.Notes.Select(note => (int)note.Fret).Order())}{(beat.Notes.Any(note => note.IsTieDestination) ? "~" : "")}")];

    [Fact]
    public void Move_OfOneNoteOfAChord_LeavesTheOtherNotes_KeptByASave_UndoneByUndo_AndRedoneTheSame()
    {
        var score = Song(Chord);
        var command = new MoveToVoiceCommand([NoteItem(0, 0, 1)], 2);

        Stage2.Stage2MarkHelper.AssertKeptByASaveAndUndoneByUndo(score, command, Read);
        EditTestHelper.AssertRedoRepeatsApply(score, command);

        Assert.Equal(["0 v1 0:7+9", "0 v1 960:6", "0 v1 1920:7", "0 v1 2880:8", "0 v2 0:5"], ByVoice(score));
    }

    [Fact]
    public void Move_OfTwoNotesOfAChordOfThree_TakesJustThese()
    {
        var score = Song(Chord);
        var command = new MoveToVoiceCommand([NoteItem(0, 0, 2), NoteItem(0, 0, 3)], 2);
        EditTestHelper.AssertUndoRestoresBytes(score, command);

        Assert.True(command.Apply(score).Success);

        Assert.Equal(["0 v1 0:5", "0 v1 960:6", "0 v1 1920:7", "0 v1 2880:8", "0 v2 0:7+9"], ByVoice(score));
    }

    [Fact]
    public void Move_OfATiedNoteOfAChord_TakesItsTieChainAndLeavesTheRestOfBothChords()
    {
        var score = Song("\\title \"T\" . \\track \"G\" :2 (5.6 7.5) (-.6 9.4) |");
        var command = new MoveToVoiceCommand([NoteItem(0, 0, 1)], 2);
        EditTestHelper.AssertUndoRestoresBytes(score, command);

        Assert.True(command.Apply(score).Success);

        Assert.Equal(["0 v1 0:7", "0 v1 1920:9", "0 v2 0:5", "0 v2 1920:5~"], ByVoice(score));
        Assert.Equal(ByVoice(score), ByVoice(TestSongs.RoundTrip(score)));
    }

    [Fact]
    public void Move_OfOneNoteOfAChordWithWords_LeavesTheWordsAndTheSoundChangeOnTheNotesThatStay()
    {
        var score = Song("\\title \"T\" . \\track \"G\" :4 6.6 (5.6 7.5 9.4) 7.6 8.6 |");
        var item = new SelectedItem(new BeatPosition(0, 0, 0, 0, 1), null);
        Assert.True(new SetBeatTextCommand(item.Position, "rit.").Apply(score).Success);
        Assert.True(new SetChordNameCommand([item], "Am7").Apply(score).Success);
        score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[1].Lyrics = ["la"];
        // Read back from a save, so the song is finished as an opened one is. The sound change comes after: a save reopens it on beat 1 of its bar.
        score = TestSongs.RoundTrip(score);
        score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[1].Automations.Add(new Automation { Type = AutomationType.Instrument, Value = 27, RatioPosition = 0.25 });
        var command = new MoveToVoiceCommand([NoteItem(0, 1, 1)], 2);
        var before = EditTestHelper.SavedContent(score);
        Assert.True(command.Apply(score).Success);
        command.Undo(score);
        var undone = EditTestHelper.SavedContent(score);
        Assert.All(before, entry => Assert.Equal(entry.Value, undone[entry.Key]));

        Assert.True(command.Apply(score).Success);

        var beats = score.Tracks[0].Staves[0].Bars[0].Voices.SelectMany(voice => voice.Beats).ToList();
        var texted = Assert.Single(beats, beat => !string.IsNullOrEmpty(beat.Text));
        Assert.Same(texted, Assert.Single(beats, beat => beat.ChordId is not null));
        Assert.Same(texted, Assert.Single(beats, beat => beat.Lyrics is not null));
        Assert.Same(texted, Assert.Single(beats, beat => beat.Automations.Any(change => change.Value == 27)));
        Assert.Equal(0, texted.Voice.Index);
        Assert.Equal(2, texted.Notes.Count);
    }

    private static readonly string ThirtyThreeBars = "\\title \"T\" . \\track \"G\" " + string.Concat(Enumerable.Repeat(":1 5.6 | ", 33));

    private static EditorTool CopyTool => EditorTools.Registry.ForAction(EditorAction.CopyVoice)!;

    [Fact]
    public void CopyWindow_ForgetsTheBarsOfLastTime_AndNamesTheBarsItWillChange()
    {
        using var folder = new TempFolder("voice-tool");
        using var screen = Open(ThirtyThreeBars);
        var store = new ToolSettingsStore(folder.Path);
        var typed = new ToolRunner(store, request => request.Values.With(VoiceMoveTool.FirstBarKey, "5").With(VoiceMoveTool.LastBarKey, "8"));
        Assert.True(typed.Run(CopyTool, screen).Success);
        screen.Selection.SelectBars(screen.Score, 0, 0, 19, 23);
        ToolRequest? seen = null;

        new ToolRunner(store, request =>
        {
            seen = request;
            return null;
        }).Run(CopyTool, screen);

        Assert.Equal((0, 0), (seen!.Values.Int(VoiceMoveTool.FirstBarKey), seen.Values.Int(VoiceMoveTool.LastBarKey)));
        Assert.Equal("Copies voice 1 over voice 2 in bars 20 to 24.", seen.Preview(seen.Values));
        Assert.Equal("Swaps voices 1 and 2 in bars 20 to 24.", seen.Preview(seen.Values.With(VoiceMoveTool.ModeKey, VoiceMoveTool.SwapChoice)));
        Assert.Equal("Copies voice 2 over voice 1 in bar 3.", seen.Preview(Values(2, 1, VoiceMoveTool.CopyChoice, 3, 3)));
        Assert.DoesNotContain(VoiceMoveTool.Fields, field => (field.Explanation ?? "").Contains("first voice") || (field.Explanation ?? "").Contains("second voice"));
    }

    [Theory]
    [InlineData(50, 0, "There is no bar 50 in this song (it has 33).")]
    [InlineData(50, 60, "There is no bar 50 in this song (it has 33).")]
    [InlineData(8, 5, "The last bar must not come before the first bar.")]
    public void CopyWindow_RefusesBarsThatCannotBe_WithoutAChange(int firstBar, int lastBar, string sentence)
    {
        using var screen = Open(ThirtyThreeBars);
        var values = Values(1, 2, VoiceMoveTool.CopyChoice, firstBar, lastBar);

        var refused = VoiceMoveTool.CopyRun(screen, values);

        Assert.False(refused.Success);
        Assert.Equal(sentence, refused.Message);
        Assert.Equal(sentence, VoiceMoveTool.Preview(screen, values));
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void CopyWindow_ALastBarBehindTheEnd_StopsAtTheLastBar()
    {
        using var screen = Open(ThirtyThreeBars);
        var values = Values(1, 2, VoiceMoveTool.CopyChoice, 30, 60);

        Assert.Equal("Copies voice 1 over voice 2 in bars 30 to 33.", VoiceMoveTool.Preview(screen, values));
        Assert.True(VoiceMoveTool.CopyRun(screen, values).Success);
        var bars = screen.Score.Tracks[0].Staves[0].Bars;
        Assert.Equal([29, 30, 31, 32], bars.Where(bar => bar.Voices.Count > 1 && !bar.Voices[1].IsEmpty).Select(bar => (int)bar.Index));
    }

    // A quarter triplet, a quarter and another quarter triplet from the third quarter and a half on.
    private const string FiveFour = "\\title \"T\" . \\track \"G\" \\ts 5 4 :4 1.6{tu 3} 2.6{tu 3} 3.6{tu 3} 4.6 5.6{tu 3} 6.6{tu 3} 7.6{tu 3} |";

    private static void AssertMovedAndKept(Score score, int beat)
    {
        var sounding = Sounding(score);
        var command = new MoveToVoiceCommand([Item(0, 0, beat)], 2);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(sounding, Sounding(score));
        Assert.Equal(sounding, Sounding(TestSongs.RoundTrip(score)));
        var voice = score.Tracks[0].Staves[0].Bars[0].Voices[1];
        Assert.Equal(BarRules.LengthOf(score.MasterBars[0]), voice.Beats.Sum(BarRules.WrittenLength), 0);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void Move_OfEachNoteOfAFiveFourBarWithTriplets_Works(int beat)
    {
        AssertMovedAndKept(Song(FiveFour), beat);

        var score = Song(FiveFour);
        Stage2.Stage2MarkHelper.AssertKeptByASaveAndUndoneByUndo(score, new MoveToVoiceCommand([Item(0, 0, beat)], 2), ReadBeats);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void Move_OfATripletAcrossTheMiddleOfASevenEightBar_Works(int beat)
    {
        const string song = "\\title \"T\" . \\track \"G\" \\ts 7 8 :4 1.6 :8 2.6 3.6{tu 3} 4.6{tu 3} 5.6{tu 3} :4 6.6 |";

        AssertMovedAndKept(Song(song), beat);
    }

    [Fact]
    public void Move_IntoAVoiceWithRestsOfAnEarlierMove_Works()
    {
        // Voice 2 holds five quarter rests, as moving five quarter notes out of it leaves them.
        AssertMovedAndKept(FiveFourOverQuarterRests(), 0);
    }

    private static Score FiveFourOverQuarterRests() =>
        Song("\\title \"T\" . \\track \"G\" \\ts 5 4 \\voice :4 1.6{tu 3} 2.6{tu 3} 3.6{tu 3} 4.6 5.6{tu 3} 6.6{tu 3} 7.6{tu 3} | \\voice :4 r r r r r |");

    [Fact]
    public void Move_IntoAVoiceWithATripletOfItsOwn_KeepsItsTripletRests()
    {
        var score = Song("\\title \"T\" . \\track \"G\" \\voice :8 1.6 2.6 :4 3.6 4.6 5.6 | \\voice :8 7.5{tu 3} r{tu 3} r{tu 3} :4 r r r |");

        var result = new MoveToVoiceCommand([Item(0, 0, 2)], 2).Apply(score);

        Assert.True(result.Success, result.Message);
        var voice = score.Tracks[0].Staves[0].Bars[0].Voices[1];
        Assert.Equal(3, voice.Beats.Count(beat => beat.TupletNumerator == 3));
    }

    private static Score FiveFourWithAText()
    {
        var score = FiveFourOverQuarterRests();
        score.Tracks[0].Staves[0].Bars[0].Voices[1].Beats[2].Text = "stays";
        return score;
    }

    [Fact]
    public void Move_LeavesATextOnARestOfTheTargetVoiceAtItsPlace()
    {
        var score = FiveFourWithAText();

        var result = new MoveToVoiceCommand([Item(0, 0, 0)], 2).Apply(score);

        Assert.True(result.Success, result.Message);
        var beats = score.Tracks[0].Staves[0].Bars[0].Voices[1].Beats.ToList();
        int place = beats.FindIndex(beat => beat.Text == "stays");
        Assert.Equal(1920, beats.Take(place).Sum(BarRules.WrittenLength), 0);
        EditTestHelper.AssertUndoRestoresBytes(FiveFourWithAText(), new MoveToVoiceCommand([Item(0, 0, 0)], 2));
    }

    private const string TwoGraceNotes = "\\title \"T\" . \\track \"G\" :4 5.6 :16 8.6{gr} 9.6{gr} :4 6.6 7.6 8.6 |";

    [Fact]
    public void Move_TakesTheGraceNotesOfTheNoteAlong_ThereAndBack()
    {
        var score = Song(TwoGraceNotes);
        var before = ReadBeats(score);

        string applied = Stage2.Stage2MarkHelper.AssertKeptByASaveAndUndoneByUndo(score, new MoveToVoiceCommand([Item(0, 0, 3)], 2), ReadBeats);

        Assert.StartsWith("5,r,7,8 ; r,g8,g9,6", applied);
        Assert.True(new MoveToVoiceCommand([Item(0, 0, 3)], 2).Apply(score).Success);
        Assert.True(new MoveToVoiceCommand([Item(0, 1, 3)], 1).Apply(score).Success);
        Assert.Equal(before, ReadBeats(score).Split(" ; ")[0]);
    }

    [Fact]
    public void Move_OfAGraceNoteTogetherWithItsNote_IsTheSameMove()
    {
        var score = Song(TwoGraceNotes);

        var result = new MoveToVoiceCommand([Item(0, 0, 1), Item(0, 0, 2), Item(0, 0, 3)], 2).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.StartsWith("5,r,7,8 ; r,g8,g9,6", ReadBeats(score));
    }

    [Fact]
    public void Move_OfAGraceNoteWithoutItsNote_IsRefused_AndChangesNothing()
    {
        var score = Song(TwoGraceNotes);
        var before = EditTestHelper.SavedContent(score);

        var result = new MoveToVoiceCommand([Item(0, 0, 1)], 2).Apply(score);

        Assert.False(result.Success);
        Assert.Contains("grace note", result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    private static Score WithWords()
    {
        var score = Song(OneVoice);
        var staff = score.Tracks[0].Staves[0];
        staff.AddChord("1", new Chord { Name = "Am", ShowDiagram = false });
        var beat = staff.Bars[0].Voices[0].Beats[0];
        beat.Text = "slowly";
        beat.ChordId = "1";
        beat.Lyrics = ["la"];
        return score;
    }

    [Fact]
    public void Copy_LeavesTheTextTheChordNameAndTheLyricsWithTheOriginal_AfterASaveToo()
    {
        var score = WithWords();

        Assert.True(new CopyVoiceCommand(0, 0, 0, 0, 1, 2, false).Apply(score).Success);

        foreach (var song in new[] { score, TestSongs.RoundTrip(score) })
        {
            var voices = song.Tracks[0].Staves[0].Bars[0].Voices;
            var original = voices[0].Beats[0];
            Assert.Equal(("slowly", true), (original.Text, original.HasChord));
            Assert.NotNull(original.Lyrics);
            var copy = voices[1].Beats[0];
            Assert.True(string.IsNullOrEmpty(copy.Text) && !copy.HasChord && copy.Lyrics is null);
        }

        EditTestHelper.AssertUndoRestoresBytes(WithWords(), new CopyVoiceCommand(0, 0, 0, 0, 1, 2, false));
    }

    [Fact]
    public void TheExplanations_DoNotCallTheBoxesTheFirstAndSecondVoice()
    {
        var explanations = VoiceMoveTool.Fields.Select(field => field.Explanation ?? "").ToList();

        Assert.DoesNotContain(explanations, text => text.Contains("first voice", StringComparison.OrdinalIgnoreCase) || text.Contains("second voice", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Move_OfTwoVoicesThatSoundTogetherIntoAnEmptyVoice_SaysSo_AndChangesNothing()
    {
        var score = Song("\\title \"T\" . \\track \"G\" :1 5.6 | r.1 | \\voice :1 7.5 | r.1 |");
        var before = EditTestHelper.SavedContent(score);

        var refused = new MoveToVoiceCommand([Item(0, 0, 0), Item(0, 1, 0)], 3).Apply(score);

        Assert.False(refused.Success);
        Assert.Equal("The selected notes in bar 1 sound at the same time in two voices, so one voice cannot hold them: select the notes of one voice.", refused.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }
}
