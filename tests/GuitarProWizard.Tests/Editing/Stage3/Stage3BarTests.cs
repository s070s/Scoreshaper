using System.Globalization;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing.Stage3;

/// <summary>SS-ED3 bar lines and bar numbers: inserting before a pickup bar, the double barline, the bar number display.</summary>
[Collection(AlphaTabCollection.Name)]
public class Stage3BarTests
{
    private const string Song = "\\title \"T\" . \\track \"G\" :4 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 |";

    private static Score Open() => TestSongs.FromAlphaTex(Song);

    [Fact]
    public void InsertingBeforeAPickupBar_IsRefusedWithAPlainSentence_AndTheSongStaysSaveable()
    {
        var score = Open();
        Assert.True(new PickupBarCommand(4).Apply(score).Success);
        var before = EditTestHelper.SavedContent(score);

        var result = new InsertBarsCommand(0, 1).Apply(score);

        Assert.False(result.Success);
        Assert.Equal("The first bar is a pickup bar, so no bar can go before it: take the pickup off first (Bar menu, Pickup bar…, 0); its notes keep their place before bar 2.", result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        Assert.True(TestSongs.RoundTrip(score).MasterBars[0].IsAnacrusis);
        Assert.True(new InsertBarsCommand(1, 1).Apply(score).Success);
        Assert.True(TestSongs.RoundTrip(score).MasterBars[0].IsAnacrusis);
    }

    /// <summary>The line drawn at the end of every bar but the last, as alphaTab resolves it, for example "Regular LightLight".</summary>
    private static string EndLines(Score score) =>
        string.Join(" ", score.Tracks[0].Staves[0].Bars.Take(score.MasterBars.Count - 1).Select(bar => bar.GetActualBarLineRight().ToString()));

    [Fact]
    public void ADoubleBarline_IsKeptByASave_IsDrawnAsOne_AndIsUndoneByUndo()
    {
        string applied = Stage2.Stage2MarkHelper.AssertKeptByASaveAndUndoneByUndo(Open(), new SetBarlineCommand(0, true), EndLines);

        Assert.Equal("LightLight Regular", applied);
    }

    [Fact]
    public void ANormalBarline_TakesTheDoubleOneAway_ForEveryTrack_AndUndoRedoWork()
    {
        using var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(Song + " \\track \"B\" :4 3.6 3.6 3.6 3.6 | 3.6 3.6 3.6 3.6 | 3.6 3.6 3.6 3.6 |"), "", SongPlace.New, [], []));
        Assert.True(screen.Apply(new SetBarlineCommand(1, true)).Success);
        Assert.Equal("Regular LightLight", EndLines(screen.Score));
        Assert.Equal("Undo Set double barline", screen.History.UndoText);

        Assert.True(screen.Apply(new SetBarlineCommand(1, false)).Success);

        Assert.Equal("Regular Regular", EndLines(screen.Score));
        Assert.Equal("Undo Set normal barline", screen.History.UndoText);
        Assert.True(screen.Undo().Success);
        Assert.Equal("Regular LightLight", EndLines(screen.Score));
        Assert.True(screen.Redo().Success);
        Assert.Equal("Regular Regular", EndLines(screen.Score));
    }

    [Fact]
    public void ARefusedBarline_SaysWhy_AndChangesNothing()
    {
        var score = Open();

        Assert.Equal("The last bar ends with the final barline already.", new SetBarlineCommand(2, true).Apply(score).Message);
        Assert.Equal("The song has bars 1 to 3.", new SetBarlineCommand(3, true).Apply(score).Message);
        Assert.Equal("Bar 1 ends with a normal barline already.", new SetBarlineCommand(0, false).Apply(score).Message);
        Assert.True(new SetBarlineCommand(0, true).Apply(score).Success);
        Assert.Equal("Bar 1 ends with a double barline already.", new SetBarlineCommand(0, true).Apply(score).Message);
        Assert.Equal("LightLight Regular", EndLines(score));
    }

    [Fact]
    public void TheWindow_OpensOnTheCursorsBarAndItsLine_AndSetsTheChosenLine()
    {
        using var screen = new EditorScreen(new EditorSong(Open(), "", SongPlace.New, [], []));
        var tool = EditorTools.Registry.ForAction(EditorAction.Barline)!;
        Assert.Equal([("bar", "1"), ("type", "Normal")], tool.StartWith!(screen));

        var values = new ToolValues(tool.StartWith!(screen).ToDictionary(pair => pair.Key, pair => pair.Text)).With("type", "Double");
        Assert.True(tool.Run(screen, values).Success);

        Assert.Equal("LightLight Regular", EndLines(screen.Score));
        Assert.Equal("Double", tool.StartWith!(screen).Single(pair => pair.Key == "type").Text);
    }

    [Fact]
    public void ADuplicatedSection_KeepsItsDoubleBarline()
    {
        var score = Open();
        Assert.True(new SetBarlineCommand(0, true).Apply(score).Success);
        Assert.True(new SetSectionCommand(0, new SectionMarker("A", "Verse")).Apply(score).Success);

        Assert.True(new DuplicateSectionCommand(0).Apply(score).Success);

        Assert.Equal("LightLight", EndLines(score).Split(' ')[0]);
        Assert.True(SetBarlineCommand.IsDouble(score.MasterBars[3]));
    }

    private const string TwelveBars = "\\title \"T\" . \\track \"G\" :1 r | r | r | r | r | r | r | r | r | r | r | r |";

    /// <summary>The numbers the page draws above the bars (the other texts are not whole numbers).</summary>
    private static List<string> DrawnBarNumbers(Score score) => [.. Stage3Drawing.Texts(score).Select(text => text.Trim()).Where(text => int.TryParse(text, out _))];

    private static string Display(Score score) => score.Stylesheet.BarNumberDisplay.ToString();

    [Theory]
    [InlineData(BarNumberDisplay.AllBars)]
    [InlineData(BarNumberDisplay.FirstOfSystem)]
    [InlineData(BarNumberDisplay.Hide)]
    public void ABarNumberChoice_IsKeptByASave_AndUndoneByUndo(BarNumberDisplay choice)
    {
        var score = TestSongs.FromAlphaTex(TwelveBars);
        score.Stylesheet.BarNumberDisplay = choice == BarNumberDisplay.AllBars ? BarNumberDisplay.Hide : BarNumberDisplay.AllBars;

        string applied = Stage2.Stage2MarkHelper.AssertKeptByASaveAndUndoneByUndo(score, new BarNumbersCommand(choice), Display);

        Assert.Equal(choice.ToString(), applied);
    }

    [Fact]
    public void ThePageDrawsANumberOnEveryBar_OnTheFirstBarOfEachLine_OrNone()
    {
        var score = TestSongs.FromAlphaTex(TwelveBars);
        Assert.True(new BarNumbersCommand(BarNumberDisplay.AllBars).Apply(score).Success || score.Stylesheet.BarNumberDisplay == BarNumberDisplay.AllBars);
        var every = DrawnBarNumbers(score);

        Assert.True(new BarNumbersCommand(BarNumberDisplay.FirstOfSystem).Apply(score).Success);
        var firstOfLine = DrawnBarNumbers(score);

        Assert.True(new BarNumbersCommand(BarNumberDisplay.Hide).Apply(score).Success);
        var none = DrawnBarNumbers(score);

        Assert.Equal(Enumerable.Range(1, 12).Select(number => number.ToString(CultureInfo.InvariantCulture)), every);
        Assert.InRange(firstOfLine.Count, 1, 11);
        Assert.Equal("1", firstOfLine[0]);
        Assert.Empty(none);
    }

    [Fact]
    public void APickupBar_IsCountedAsBarOne_ByAlphaTab()
    {
        var score = TestSongs.FromAlphaTex(TwelveBars);
        Assert.True(new PickupBarCommand(4).Apply(score).Success);
        score.Stylesheet.BarNumberDisplay = BarNumberDisplay.AllBars;

        Assert.Equal(Enumerable.Range(1, 12).Select(number => number.ToString(CultureInfo.InvariantCulture)), DrawnBarNumbers(score));
    }

    [Fact]
    public void TheWindow_OpensOnTheSongsChoice_AndASecondIdenticalChoiceIsRefused()
    {
        using var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(TwelveBars), "", SongPlace.New, [], []));
        var tool = EditorTools.Registry.ForAction(EditorAction.BarNumbers)!;
        Assert.Equal([("numbers", "Every bar")], tool.StartWith!(screen));

        var values = new ToolValues(tool.StartWith!(screen).ToDictionary(pair => pair.Key, pair => pair.Text));
        Assert.True(tool.Run(screen, values).Success); // the first choice of Every bar counts: the file's value is only the reader's default
        Assert.Equal("The bar numbers are set to Every bar already.", tool.Run(screen, values).Message);
        Assert.True(tool.Run(screen, values.With("numbers", "Never")).Success);

        Assert.Equal("Hide", Display(screen.Score));
        Assert.Equal("Undo Set bar numbers", screen.History.UndoText);
        Assert.Equal("Never", tool.StartWith!(screen).Single().Text);
    }

    [Fact]
    public void ANewSong_ShowsTheNumberOnTheFirstBarOfEachLine_AndAnOpenedSongKeepsItsOwnChoice()
    {
        var made = EditorSongs.CreateEmpty("Idea");
        var opened = TestSongs.FromAlphaTex(TwelveBars);

        Assert.Equal("FirstOfSystem", Display(made.Song!.Score));
        Assert.Equal("FirstOfSystem", Display(TestSongs.RoundTrip(made.Song.Score)));
        Assert.Equal("AllBars", Display(opened));
    }

    [Fact]
    public void Printing_FollowsTheSongsChoice_AndLeavesItAsItWas()
    {
        foreach (var choice in new[] { BarNumberDisplay.AllBars, BarNumberDisplay.FirstOfSystem, BarNumberDisplay.Hide })
        {
            var score = TestSongs.FromAlphaTex(TwelveBars);
            score.Stylesheet.BarNumberDisplay = choice;

            GuitarProWizard.Core.Sheets.SheetRenderer.Draw(score, new GuitarProWizard.Core.Settings.SheetSettings(), 800);

            Assert.Equal(choice, score.Stylesheet.BarNumberDisplay);
        }
    }

    private const string NotedBars = "\\title \"T\" . \\track \"G\" :1 3.6 | 3.6 | 3.6 | 3.6 | 3.6 | 3.6 | 3.6 | 3.6 | 3.6 | 3.6 | 3.6 | 3.6 |"; // rest-only bars would print as one multi-bar rest

    /// <summary>A fingerprint of every piece the whole-song print draws.</summary>
    private static List<string> PrintedPieces(Score score)
    {
        var drawing = GuitarProWizard.Core.Sheets.SheetRenderer.Draw(score, new GuitarProWizard.Core.Settings.SheetSettings { BarsPerLine = 4, FitTwoBarsPerLine = false }, 800);
        return [.. drawing.Pieces.Select(piece => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(piece.Picture.Serialize().ToArray())))];
    }

    [Fact]
    public void AnOpenedSongWithNoChoice_PrintsLikeBefore_AndAChoiceIsFollowed()
    {
        var untouched = TestSongs.FromAlphaTex(NotedBars);
        Assert.Equal(BarNumberDisplay.AllBars, untouched.Stylesheet.BarNumberDisplay);
        Assert.Equal(BarNumberDisplay.FirstOfSystem, BarNumberChoice.PrintDisplay(untouched));

        var everyBar = TestSongs.FromAlphaTex(NotedBars);
        Assert.True(new BarNumbersCommand(BarNumberDisplay.AllBars).Apply(everyBar).Success);
        var never = TestSongs.FromAlphaTex(NotedBars);
        Assert.True(new BarNumbersCommand(BarNumberDisplay.Hide).Apply(never).Success);

        Assert.Equal(BarNumberDisplay.AllBars, BarNumberChoice.PrintDisplay(everyBar));
        Assert.Equal(BarNumberDisplay.Hide, BarNumberChoice.PrintDisplay(never));
        Assert.Equal(BarNumberDisplay.Hide, BarNumberChoice.PrintDisplay(TestSongs.RoundTrip(never)));
        Assert.Equal(BarNumberDisplay.FirstOfSystem, BarNumberChoice.PrintDisplay(TestSongs.RoundTrip(untouched)));

        // The page: the untouched song prints exactly like one set to first-of-line by hand (the pre-choice look); the choices differ.
        var byHand = TestSongs.FromAlphaTex(NotedBars);
        byHand.Stylesheet.BarNumberDisplay = BarNumberDisplay.FirstOfSystem;
        Assert.Equal(PrintedPieces(byHand), PrintedPieces(untouched));
        Assert.NotEqual(PrintedPieces(byHand), PrintedPieces(everyBar));
        Assert.NotEqual(PrintedPieces(byHand), PrintedPieces(never));
        Assert.Equal(BarNumberDisplay.AllBars, untouched.Stylesheet.BarNumberDisplay);
    }

    [Fact]
    public void UndoOfTheFirstChoice_GivesTheSongBackItsNotSetState()
    {
        var score = TestSongs.FromAlphaTex(NotedBars);
        var command = new BarNumbersCommand(BarNumberDisplay.AllBars);
        Assert.True(command.Apply(score).Success);
        command.Undo(score);

        Assert.Equal(BarNumberDisplay.FirstOfSystem, BarNumberChoice.PrintDisplay(score));
    }

    private static byte[] MusicXmlWithDoubleLines()
    {
        const string Line = "<bar-style>light-light</bar-style></barline>";
        const string Attributes = "<attributes><divisions>1</divisions><time><beats>4</beats><beat-type>4</beat-type></time><clef><sign>G</sign><line>2</line></clef></attributes>";
        string notes = string.Concat(Enumerable.Repeat("<note><pitch><step>C</step><octave>4</octave></pitch><duration>1</duration><voice>1</voice><type>quarter</type></note>", 4));
        string[] measures = [Attributes + notes + "<barline location=\"right\">" + Line, notes, "<barline location=\"left\">" + Line + notes, notes + "<barline location=\"right\">" + Line];
        string bars = string.Concat(measures.Select((measure, index) => $"<measure number=\"{index + 1}\">{measure}</measure>"));
        return System.Text.Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"utf-8\"?><score-partwise version=\"4.0\">" +
            $"<part-list><score-part id=\"P1\"><part-name>Piano</part-name></score-part></part-list><part id=\"P1\">{bars}</part></score-partwise>");
    }

    private static List<bool> Flags(Score score) => [.. score.MasterBars.Select(SetBarlineCommand.IsDouble)];

    [Fact]
    public void DoubleLinesOfAMusicXmlFile_AreKeptByASave_AlsoWhenTheSongEndsWithOne()
    {
        using var folder = new TempFolder("doublelines");
        var score = ScoreReader.Load(MusicXmlWithDoubleLines());
        Assert.Equal([true, true, false, false], Flags(score));
        string path = Path.Combine(folder.Path, "lines.gp");

        Assert.Equal("", new SongSaver(isDemo: false).Save(score, path, null, out _));

        Assert.Equal([true, true, false, false], Flags(ScoreReader.LoadFile(path)));
        var written = Stage2Marks.Read(score);
        SetBarlineCommand.SetDouble(score.MasterBars[0], false);
        Assert.NotEqual("", written.LostSentence(Stage2Marks.Read(score)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void ANormalBarline_TakesAwayALineThatCameWithAnOpenedFile_AndUndoPutsItBack(int bar)
    {
        var score = ScoreReader.Load(MusicXmlWithDoubleLines());
        var saved = ScoreReader.Load(GuitarProWriter.ToBytes(score));
        foreach (var opened in new[] { score, saved })
        {
            var before = EditTestHelper.SavedContent(opened);
            var lines = EndLines(opened);
            var command = new SetBarlineCommand(bar, false);

            var result = command.Apply(opened);

            Assert.True(result.Success, result.Message);
            Assert.Equal("Regular", EndLines(opened).Split(' ')[bar]);
            Assert.NotEqual(BarLineStyle.LightLight, opened.Tracks[0].Staves[0].Bars[bar + 1].BarLineLeft);
            Assert.False(SetBarlineCommand.IsShownDouble(TestSongs.RoundTrip(opened), bar));
            command.Undo(opened);
            Assert.Equal(before, EditTestHelper.SavedContent(opened));
            Assert.Equal(lines, EndLines(opened));
        }
    }

    [Fact]
    public void ALineThatOnlyTheStaffHas_ShowsAsDoubleInTheWindow_AndCanBeSetToNormal()
    {
        using var screen = new EditorScreen(new EditorSong(Open(), "", SongPlace.New, [], []));
        screen.Score.Tracks[0].Staves[0].Bars[0].BarLineRight = BarLineStyle.LightLight;
        var tool = EditorTools.Registry.ForAction(EditorAction.Barline)!;

        Assert.Equal("Double", tool.StartWith!(screen).Single(pair => pair.Key == "type").Text);
        Assert.True(screen.Apply(new SetBarlineCommand(0, false)).Success);

        Assert.Equal("Regular Regular", EndLines(screen.Score));
    }
}
