using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Sheets;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing.Stage3;

/// <summary>
/// SS-ED3-MARK-DYN: the eight dynamics (ppp to fff) and None. A mark is kept by a Guitar Pro save, undone by undo, sets the velocity of its notes until the next mark,
/// sits on a rest, can go on one voice or every voice of the staff, and never overrides an exact velocity. Show dynamics is the song's own display rule.
/// </summary>
[Collection(AlphaTabCollection.Name)]
public class Stage3DynamicsTests
{
    // Four beats in voice 1 of two bars (the second bar ends with a rest) and a second voice with a note on each beat of bar 1.
    private const string TwoVoices =
        "\\title \"T\" . \\track \"G\" :4 5.6 6.6 r 8.6 | 5.6 6.6 7.6 8.6 | \\voice :4 7.5 7.5 7.5 7.5 | r.1 |";

    private const int PppVelocity = 15;
    private const int VelocityStep = 16;

    /// <summary>The marks the menu offers (the writer keeps these and loses the rest, probe EXP-010).</summary>
    public static TheoryData<DynamicValue> Marks =>
        [DynamicValue.PPP, DynamicValue.PP, DynamicValue.P, DynamicValue.MP, DynamicValue.MF, DynamicValue.FF, DynamicValue.FFF];

    private static Beat BeatOf(Score score, int bar, int voice, int beat) => score.Tracks[0].Staves[0].Bars[bar].Voices[voice].Beats[beat];

    private static SelectedItem Item(int bar, int voice, int beat) => new(new BeatPosition(0, 0, bar, voice, beat), null);

    /// <summary>The dynamics of every beat of voice 1 (both bars), as "PP,PP,F,...".</summary>
    private static string Row(Score score) => string.Join(",", score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).Select(beat => beat.Dynamics));

    private static string Voice2Row(Score score) => string.Join(",", score.Tracks[0].Staves[0].Bars[0].Voices[1].Beats.Select(beat => beat.Dynamics));

    [Theory]
    [MemberData(nameof(Marks))]
    public void EachMark_IsKeptByASave_UndoneByUndo_AndSetsTheVelocityOfItsNotes(DynamicValue dynamic)
    {
        var score = TestSongs.FromAlphaTex(TwoVoices);
        var before = EditTestHelper.SavedContent(score);
        var command = new DynamicCommand([Item(0, 0, 0)], dynamic);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        string expected = string.Join(",", Enumerable.Repeat(dynamic, 8));
        Assert.Equal(expected, Row(score));
        Assert.Equal(expected, Row(TestSongs.RoundTrip(score)));
        Assert.Equal(PppVelocity + ((int)dynamic * VelocityStep), NoteFilter.VelocityOf(BeatOf(score, 1, 0, 3).Notes[0]));
        Assert.Equal(dynamic.ToString(), DynamicCommand.MarkOf(BeatOf(TestSongs.RoundTrip(score), 0, 0, 0)));
        Assert.Null(DynamicCommand.MarkOf(BeatOf(score, 0, 0, 1)));
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void AMark_LastsUntilTheNextMark_ChoosingAnotherReplacesIt_AndNoneRemovesIt()
    {
        var score = TestSongs.FromAlphaTex(TwoVoices);
        Assert.True(new DynamicCommand([Item(0, 0, 0)], DynamicValue.PP).Apply(score).Success);
        Assert.True(new DynamicCommand([Item(1, 0, 0)], DynamicValue.FF).Apply(score).Success);

        Assert.Equal("PP,PP,PP,PP,FF,FF,FF,FF", Row(score));

        Assert.True(new DynamicCommand([Item(0, 0, 0)], DynamicValue.MF).Apply(score).Success);
        Assert.Equal("MF,MF,MF,MF,FF,FF,FF,FF", Row(score));

        Assert.True(new DynamicCommand([Item(1, 0, 0)], null).Apply(score).Success);
        Assert.Equal("MF,MF,MF,MF,MF,MF,MF,MF", Row(score));

        Assert.True(new DynamicCommand([Item(0, 0, 0)], null).Apply(score).Success);
        Assert.Equal("F,F,F,F,F,F,F,F", Row(score));
    }

    [Fact]
    public void AnExplicitF_AfterASofterMark_IsAMark_AndAtTheStartItIsTheSameAsNoMark()
    {
        var score = TestSongs.FromAlphaTex(TwoVoices);
        var atStart = new DynamicCommand([Item(0, 0, 0)], DynamicValue.F).Apply(score);
        Assert.False(atStart.Success);
        Assert.Equal("The selected beats have this dynamic already.", atStart.Message);

        Assert.True(new DynamicCommand([Item(0, 0, 0)], DynamicValue.PP).Apply(score).Success);
        Assert.True(new DynamicCommand([Item(0, 0, 3)], DynamicValue.F).Apply(score).Success);

        Assert.Equal("PP,PP,PP,F,F,F,F,F", Row(score));
        Assert.Equal("F", DynamicCommand.MarkOf(BeatOf(TestSongs.RoundTrip(score), 0, 0, 3)));
    }

    [Fact]
    public void None_OnABeatWithNoMark_SaysSo()
    {
        var score = TestSongs.FromAlphaTex(TwoVoices);

        var result = new DynamicCommand([Item(0, 0, 1)], null).Apply(score);

        Assert.False(result.Success);
        Assert.Equal("The selected beats have no dynamic mark.", result.Message);
    }

    [Fact]
    public void ADynamic_CanSitOnARest_AndASaveKeepsIt()
    {
        var score = TestSongs.FromAlphaTex(TwoVoices);
        Assert.True(BeatOf(score, 0, 0, 2).Notes.Count == 0);

        Assert.True(new DynamicCommand([Item(0, 0, 2)], DynamicValue.P).Apply(score).Success);

        Assert.Equal("F,F,P,P,P,P,P,P", Row(score));
        Assert.Equal("P", DynamicCommand.MarkOf(BeatOf(TestSongs.RoundTrip(score), 0, 0, 2)));
    }

    [Fact]
    public void AnExactVelocity_WinsOverTheMark_WhichStaysOnTheBeat()
    {
        var score = TestSongs.FromAlphaTex(TwoVoices);
        var exact = BeatOf(score, 0, 0, 1).Notes[0];
        NotePerformances.Set(exact, new NotePerformance(Velocity: 100));

        Assert.True(new DynamicCommand([Item(0, 0, 0)], DynamicValue.PP).Apply(score).Success);

        Assert.Equal(100, NoteFilter.VelocityOf(exact));
        Assert.Equal(DynamicValue.PP, exact.Beat.Dynamics);
        Assert.Equal(PppVelocity + VelocityStep, NoteFilter.VelocityOf(BeatOf(score, 0, 0, 0).Notes[0]));
    }

    [Fact]
    public void TheScope_ThisVoiceLeavesTheOtherVoices_AllVoicesMarksTheBeatsThatStartTogether()
    {
        var thisVoice = TestSongs.FromAlphaTex(TwoVoices);
        Assert.True(new DynamicCommand([Item(0, 0, 1)], DynamicValue.PP, DynamicScope.ThisVoice).Apply(thisVoice).Success);
        Assert.Equal("F,F,F,F", Voice2Row(thisVoice));

        var allVoices = TestSongs.FromAlphaTex(TwoVoices);
        var command = new DynamicCommand([Item(0, 0, 1)], DynamicValue.PP, DynamicScope.AllVoices);
        Assert.True(command.Apply(allVoices).Success);
        Assert.Equal("F,PP,PP,PP", Voice2Row(allVoices));
        Assert.Equal("F,PP,PP,PP", Voice2Row(TestSongs.RoundTrip(allVoices)));
        command.Undo(allVoices);
        Assert.Equal("F,F,F,F", Voice2Row(allVoices));
    }

    [Fact]
    public void ASave_KeepsTheMarks_WithNoRefusalAndNoWarning()
    {
        var score = TestSongs.FromAlphaTex(TwoVoices);
        Assert.True(new DynamicCommand([Item(0, 0, 0), Item(1, 0, 2)], DynamicValue.PPP).Apply(score).Success);
        Assert.True(new DynamicCommand([Item(1, 0, 2)], DynamicValue.FFF).Apply(score).Success);
        var written = Stage2Marks.Read(score);
        var back = Stage2Marks.Read(TestSongs.RoundTrip(score));

        Assert.Equal("", written.LostSentence(back));
        Assert.Empty(written.RoundedParts(back));
    }

    [Fact]
    public void TheDialog_OffersEightMarksAndNone_AndOnlyTheseEight()
    {
        var field = LoudnessTools.DynamicFields[0];

        Assert.Equal(["ppp", "pp", "p", "mp", "mf", "f", "ff", "fff", "None"], field.Choices!);
        Assert.Equal(["This voice", "All voices of the staff"], LoudnessTools.DynamicFields[1].Choices!);
    }

    [Fact]
    public void TheTool_SetsAMarkOnTheSelectedNotes_ForTheChosenScope()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(TwoVoices), "", SongPlace.New, [], []));
        screen.Selection.SelectRange(BeatOf(screen.Score, 0, 0, 1), BeatOf(screen.Score, 0, 0, 1));
        var tool = EditorTools.Registry.ForId("dynamic")!;

        var result = tool.Run(screen, ToolValues.Defaults(tool.Fields).With("dynamic", "pp").With("scope", "All voices of the staff"));

        Assert.True(result.Success, result.Message);
        Assert.Equal("F,PP,PP,PP", Voice2Row(screen.Score));
        Assert.Contains("dynamic", TechniqueMenu.Groups.Single(group => group.Title == "Loudness").ToolIds);
    }

    [Fact]
    public void HiddenDynamics_TakeTheHairpinOffThePageAndTheSheet()
    {
        static Score Hairpin(bool hasHairpin, bool isHidden)
        {
            var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 5.6 6.6 7.6 8.6 |");
            score.Stylesheet.HideDynamics = isHidden;
            foreach (var beat in score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats)
            {
                beat.Crescendo = hasHairpin ? CrescendoType.Crescendo : CrescendoType.None;
            }

            return score;
        }

        static List<string> Page(Score score)
        {
            using var page = new EditorPage(score, [0], EditorLayout.Page, 1200);
            return page.DrawWindow(0).Select(line => SheetPictures.Pixels(line.Picture)).ToList();
        }

        static List<string> Sheet(Score score) => SheetPictures.Of(SheetPictures.Draw(score));

        Assert.Equal(Page(Hairpin(false, true)), Page(Hairpin(true, true)));
        Assert.NotEqual(Page(Hairpin(false, false)), Page(Hairpin(true, false)));
        Assert.Equal(Sheet(Hairpin(false, true)), Sheet(Hairpin(true, true)));
        Assert.NotEqual(Sheet(Hairpin(false, false)), Sheet(Hairpin(true, false)));
    }

    [Fact]
    public void ShowDynamics_IsAViewLine_TheSongsOwnRule_KeptByASaveAndUndone()
    {
        var score = TestSongs.FromAlphaTex(TwoVoices);
        Assert.False(score.Stylesheet.HideDynamics);
        var line = EditorMenuBar.Menus.Single(menu => menu.Title == "View").Items.Single(item => item.Label == "Show dynamics");
        Assert.Equal(MenuSetting.ShowDynamics, line.Setting);
        var command = new ShowDynamicsCommand(false);

        Assert.True(command.Apply(score).Success);

        Assert.True(score.Stylesheet.HideDynamics);
        Assert.True(TestSongs.RoundTrip(score).Stylesheet.HideDynamics);
        command.Undo(score);
        Assert.False(score.Stylesheet.HideDynamics);
        Assert.False(new ShowDynamicsCommand(true).Apply(score).Success);
    }

    [Fact]
    public void AMarkInASongWithHiddenDynamics_ShowsThemAndSaysSo_AndUndoHidesThemAgain()
    {
        var score = TestSongs.FromAlphaTex(TwoVoices);
        score.Stylesheet.HideDynamics = true;
        var command = new DynamicCommand([Item(0, 0, 1)], DynamicValue.PP, DynamicScope.ThisVoice);

        var result = command.Apply(score);

        Assert.Contains("The song's dynamics are shown now.", result.Message);
        Assert.False(score.Stylesheet.HideDynamics);
        command.Undo(score);
        Assert.True(score.Stylesheet.HideDynamics);
    }

    [Fact]
    public void AMarkInASongThatShowsItsDynamics_SaysNothingAboutIt()
    {
        var result = new DynamicCommand([Item(0, 0, 1)], DynamicValue.PP, DynamicScope.ThisVoice).Apply(TestSongs.FromAlphaTex(TwoVoices));

        Assert.DoesNotContain("shown now", result.Message);
    }

    [Fact]
    public void AMusicXmlFileWithAMarkInsideANote_OpensWithItsDynamicsShown()
    {
        const string Song = "<?xml version=\"1.0\" encoding=\"utf-8\"?><score-partwise version=\"4.0\"><part-list><score-part id=\"P1\"><part-name>P</part-name></score-part></part-list>"
            + "<part id=\"P1\"><measure number=\"1\"><attributes><divisions>1</divisions></attributes><note><pitch><step>C</step><octave>5</octave></pitch><duration>4</duration><type>whole</type>"
            + "<notations><dynamics><p/></dynamics></notations></note></measure></part></score-partwise>";

        var score = GuitarProWizard.Core.Loading.ScoreReader.Load(System.Text.Encoding.UTF8.GetBytes(Song));

        Assert.False(score.Stylesheet.HideDynamics);
    }

    // Four quarters in voice 1 of two bars, over the second voice the test names.
    private static Score Over(string secondVoice) =>
        TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" :4 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 | \\voice " + secondVoice);

    private static void Mark(Score score, int voice, int beat, DynamicValue? value, DynamicScope scope) =>
        Assert.True(new DynamicCommand([Item(0, voice, beat)], value, scope).Apply(score).Success);

    private static string SecondRow(Score score) =>
        string.Join(",", score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[1].Beats).Select(beat => beat.Dynamics));

    [Theory]
    [InlineData(":2 7.5 7.5 | 7.5 7.5 |", "F,PP,PP,PP")]
    [InlineData(":1 7.5 | 7.5 |", "F,PP")]
    public void AllVoices_ALongNoteOverTheMark_TakesItFromItsNextNote_AndUndoGivesTheSongBack(string secondVoice, string expected)
    {
        var score = Over(secondVoice);
        var before = EditTestHelper.SavedContent(score);
        var command = new DynamicCommand([Item(0, 0, 1)], DynamicValue.PP, DynamicScope.AllVoices);

        Assert.True(command.Apply(score).Success);

        Assert.Equal(expected, SecondRow(score));
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void AllVoices_ALaterNoteKeepsItsOwnMark()
    {
        var score = Over(":2 7.5 7.5 | 7.5 7.5 |");
        Mark(score, 1, 1, DynamicValue.FF, DynamicScope.ThisVoice);

        Mark(score, 0, 1, DynamicValue.PP, DynamicScope.AllVoices);

        Assert.Equal("F,FF,FF,FF", SecondRow(score));
    }

    [Fact]
    public void AllVoices_WhenTheSelectedVoiceChangesItsLoudnessFirst_TheLaterNoteStays()
    {
        var score = Over(":2 7.5 7.5 | 7.5 7.5 |");
        Mark(score, 0, 2, DynamicValue.FF, DynamicScope.ThisVoice);

        Mark(score, 0, 1, DynamicValue.PP, DynamicScope.AllVoices);

        Assert.Equal("F,F,F,F", SecondRow(score));
    }

    [Fact]
    public void AllVoices_None_TakesOffWhatTheChoiceHasSet_AndNoOtherMark()
    {
        var score = Over(":2 7.5 7.5 | 7.5 7.5 |");
        Mark(score, 0, 1, DynamicValue.PP, DynamicScope.AllVoices);
        Mark(score, 0, 1, null, DynamicScope.AllVoices);
        Assert.Equal("F,F,F,F", SecondRow(score));

        Mark(score, 0, 1, DynamicValue.PP, DynamicScope.ThisVoice);
        Mark(score, 1, 1, DynamicValue.FF, DynamicScope.ThisVoice);
        Mark(score, 0, 1, null, DynamicScope.AllVoices);
        Assert.Equal("F,FF,FF,FF", SecondRow(score));
    }

    [Fact]
    public void AllVoices_AfterASeptupletAndAGraceNote_FindsTheNoteAtTheSamePlace()
    {
        string seven = string.Concat(Enumerable.Repeat("7.5{tu 7} ", 7));
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" :2 5.6 6.6 | r.1 | \\voice :8 " + seven + "7.5{gr} 7.5.2 | r.1 |");
        var half = BeatOf(score, 0, 1, 8);
        Mark(score, 1, 8, DynamicValue.FF, DynamicScope.ThisVoice);

        Mark(score, 0, 1, DynamicValue.PP, DynamicScope.AllVoices);

        Assert.Equal(DynamicValue.PP, half.Dynamics);
    }

    private const string RestThenNotes = "\\title \"T\" . \\track \"G\" :4 5.6 r 6.6 8.6 |";

    [Fact]
    public void AMarkSetOnARest_IsNamedOnTheNextNote_AndNoneThereTakesItOffFromTheRest()
    {
        var score = TestSongs.FromAlphaTex(RestThenNotes);
        Assert.True(new DynamicCommand([Item(0, 0, 1)], DynamicValue.PP).Apply(score).Success);
        Assert.Equal("PP", DynamicCommand.MarkOf(BeatOf(score, 0, 0, 2)));
        Assert.Null(DynamicCommand.MarkOf(BeatOf(score, 0, 0, 3)));
        Assert.Equal("F,PP,PP,PP", Row(TestSongs.RoundTrip(score)));
        var before = EditTestHelper.SavedContent(score);
        var command = new DynamicCommand([Item(0, 0, 2)], null);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("F,F,F,F", Row(score));
        Assert.Equal("F,F,F,F", Row(TestSongs.RoundTrip(score)));
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void WithTheNoteUnderTheMarkDeleted_NoneOnTheNextNoteStillTakesItOff()
    {
        var score = TestSongs.FromAlphaTex(RestThenNotes);
        Assert.True(new DynamicCommand([Item(0, 0, 1)], DynamicValue.PP).Apply(score).Success);
        Assert.True(DeleteBeatsCommand.LeaveRests([new BeatPosition(0, 0, 0, 0, 2)]).Apply(score).Success);

        var result = new DynamicCommand([Item(0, 0, 3)], null).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("F,F,F,F", Row(score));
    }

    [Fact]
    public void AMarkOnARestAtTheStartOfTheSong_IsNamedOnTheFirstNote_AndNoneThereTakesItOff()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" :4 r 5.6 6.6 8.6 |");
        Assert.True(new DynamicCommand([Item(0, 0, 0)], DynamicValue.PP).Apply(score).Success);
        Assert.Equal("PP", DynamicCommand.MarkOf(BeatOf(score, 0, 0, 1)));

        var result = new DynamicCommand([Item(0, 0, 1)], null).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("F,F,F,F", Row(score));
    }
}
