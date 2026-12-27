using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using static GuitarProWizard.Tests.Editing.Stage2.Stage2MarkHelper;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Editing.Stage3;

/// <summary>
/// SS-ED3-BAR-PICKUP: the first bar is a pickup of 1 to 15 sixteenths in 4/4 (kept by a Guitar Pro save, undone by undo, every note sounds as before),
/// a full bar again with 0 (the rests are completed), a question names the notes that are cut off, and the New song window's pickup makes the first bar short.
/// </summary>
[Collection(AlphaTabCollection.Name)]
public class Stage3PickupTests
{
    private const int FullBar = 3840;
    private const int Beat = 960;

    // Bar 1 holds four notes, bars 2 and 3 four notes each; a second track (bass) has two notes and two rests in bar 1.
    private const string Song =
        "\\title \"T\" . \\track \"G\" :4 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 | \\track \"B\" \\instrument 33 \\tuning G2 D2 A1 E1 :4 0.4 0.3 r r | 0.4 0.3 0.4 0.3 | r.1 |";

    private static Score Open() => TestSongs.FromAlphaTex(Song);

    private static EditorScreen Screen() => new(new EditorSong(Open(), "", SongPlace.New, [], []));

    private static List<Beat> FirstBar(Score score, int track = 0) => [.. score.Tracks[track].Staves[0].Bars[0].Voices[0].Beats];

    /// <summary>The fret of each beat of the bar, r for a rest.</summary>
    private static List<string> Frets(List<Beat> beats) => [.. beats.Select(beat => beat.Notes.Count > 0 ? $"{beat.Notes[0].Fret}" : "r")];

    /// <summary>The pickup flag and the length of every bar, for example "pickup 960 3840 3840".</summary>
    private static string Lengths(Score score) =>
        (score.MasterBars[0].IsAnacrusis ? "pickup " : "full ") + string.Join(" ", score.MasterBars.Select(bar => bar.CalculateDuration()));

    private static List<(int Pitch, long Time, long Length)> MidiNotes(Score score) =>
        [.. MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetNotes().OrderBy(note => note.Time).ThenBy(note => note.NoteNumber).Select(note => ((int)note.NoteNumber, note.Time, note.Length))];

    private static long QuartersInTicks(Score score) => ((TicksPerQuarterNoteTimeDivision)MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).TimeDivision).TicksPerQuarterNote;

    [Theory]
    [InlineData(4, "pickup 960 3840 3840")]
    [InlineData(1, "pickup 240 3840 3840")]
    [InlineData(15, "pickup 3600 3840 3840")]
    [InlineData(6, "pickup 1440 3840 3840")]
    public void APickup_IsKeptByASave_ReopensAsAPickup_AndIsUndoneByUndo(int sixteenths, string expected)
    {
        string applied = AssertKeptByASaveAndUndoneByUndo(Open(), new PickupBarCommand(sixteenths), Lengths);

        Assert.Equal(expected, applied);
    }

    [Fact]
    public void APickup_CutsTheNotesPastItsEnd_AndFillsTheRestOfTheBarWithRests_ForEveryTrack()
    {
        var score = Open();

        var result = new PickupBarCommand(6).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(["5", "r"], Frets(FirstBar(score)));
        Assert.Equal(1440, FirstBar(score).Sum(beat => beat.PlaybackDuration));
        Assert.Equal(1, FirstBar(score, 1).Count(beat => beat.Notes.Count > 0));
        Assert.Equal(1440, FirstBar(score, 1).Sum(beat => beat.PlaybackDuration));
    }

    [Fact]
    public void EveryNoteSoundsAsBefore_TheyOnlyComeEarlierBecauseTheFirstBarIsShorter_AfterASaveAndReopenToo()
    {
        var score = Open();
        var before = MidiNotes(score);
        long quarter = QuartersInTicks(score);
        long earlier = 3 * quarter;

        Assert.True(new PickupBarCommand(4).Apply(score).Success);
        var after = MidiNotes(score);

        // The first note of each track stays where it was; the notes after the cut of bar 1 are gone; every later note has its pitch and length, 3 beats earlier.
        var expected = before.Where(note => note.Time == 0 || note.Time >= 4 * quarter).Select(note => note.Time == 0 ? note : note with { Time = note.Time - earlier }).ToList();
        Assert.Equal(expected, after);
        Assert.Equal(after, MidiNotes(TestSongs.RoundTrip(score)));
    }

    [Fact]
    public void ZeroMakesTheBarFullAgain_TheRestsAreCompleted_AndUndoAndRedoWork()
    {
        using var screen = Screen();
        var plain = EditTestHelper.SavedContent(screen.Score);
        Assert.True(screen.Apply(new PickupBarCommand(4)).Success);

        var removed = screen.Apply(new PickupBarCommand(0));

        Assert.True(removed.Success, removed.Message);
        Assert.Equal("full 3840 3840 3840", Lengths(screen.Score));
        // The three quarters before the note are one dotted half rest.
        Assert.Equal(["r", "5"], Frets(FirstBar(screen.Score)));
        Assert.Equal(FullBar, FirstBar(screen.Score).Sum(beat => beat.PlaybackDuration));
        Assert.Equal("Undo Remove pickup bar", screen.History.UndoText);
        Assert.True(screen.Undo().Success);
        Assert.Equal("pickup 960 3840 3840", Lengths(screen.Score));
        Assert.True(screen.Redo().Success);
        Assert.Equal("full 3840 3840 3840", Lengths(screen.Score));
        Assert.True(screen.Undo().Success);
        Assert.True(screen.Undo().Success);
        Assert.Equal(plain, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void ALongerPickup_GetsRestsInFront_AndAShorterOneCutsAgain()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" :4 5.6 r r r | :4 5.6 6.6 7.6 8.6 |");
        Assert.True(new PickupBarCommand(4).Apply(score).Success);

        Assert.True(new PickupBarCommand(10).Apply(score).Success);
        Assert.Equal("pickup 2400 3840", Lengths(score));
        Assert.Equal(2400, FirstBar(score).Sum(beat => beat.PlaybackDuration));

        Assert.True(new PickupBarCommand(5).Apply(score).Success);
        Assert.Equal("pickup 1200 3840", Lengths(score));
    }

    [Fact]
    public void ARefusedPickup_SaysWhy_AndChangesNothing()
    {
        var score = Open();
        var before = EditTestHelper.SavedContent(score);

        Assert.Equal("A pickup bar is shorter than the bar: type 1 to 15 sixteenths, or 0 for none.", new PickupBarCommand(16).Apply(score).Message);
        Assert.Equal("A pickup bar is shorter than the bar: type 1 to 15 sixteenths, or 0 for none.", new PickupBarCommand(-1).Apply(score).Message);
        Assert.Equal("The first bar is not a pickup bar.", new PickupBarCommand(0).Apply(score).Message);
        Assert.True(new PickupBarCommand(4).Apply(score).Success);
        Assert.Equal("The first bar is a pickup of 4 sixteenths already.", new PickupBarCommand(4).Apply(score).Message);
        Assert.True(new PickupBarCommand(0).Apply(score).Success);
        Assert.Equal("full 3840 3840 3840", Lengths(score));
        Assert.NotEqual(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void ATiedNoteThatWouldBeCutOff_RefusesThePickup()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" :4 5.6 6.6 7.6 8.6 | :4 8.6 5.6 6.6 7.6 |");
        Assert.True(new TieCommand([new BeatPosition(0, 0, 1, 0, 0)]).Apply(score).Success);

        var result = new PickupBarCommand(4).Apply(score);

        Assert.False(result.Success);
        Assert.Contains("tie", result.Message, StringComparison.Ordinal);
        Assert.Equal("full 3840 3840", Lengths(score));
    }

    [Fact]
    public void TheQuestion_NamesTheTracksAndHowManyNotesAreCutOff_AndNoneWhenOnlyRestsGo()
    {
        using var screen = Screen();
        var tool = EditorTools.Registry.ForAction(EditorAction.PickupBar)!;
        var values = new ToolValues(tool.StartWith!(screen).ToDictionary(pair => pair.Key, pair => pair.Text)).With("pickup", "4");

        var (question, button, removes) = tool.QuestionAbout!(screen, values)!.Value;
        Assert.True(removes);

        Assert.Contains("G: 3 notes", question, StringComparison.Ordinal);
        Assert.Contains("B: 1 note\n", question + "\n", StringComparison.Ordinal);
        Assert.Equal("Cut them off", button);
        var nearlyFull = tool.QuestionAbout!(screen, values.With("pickup", "15"))!.Value.Question;
        Assert.Contains("G: 1 note\n", nearlyFull + "\n", StringComparison.Ordinal);
        Assert.DoesNotContain("B:", nearlyFull, StringComparison.Ordinal);
        Assert.Null(tool.QuestionAbout!(screen, values.With("pickup", "0")));
    }

    [Fact]
    public void TheWindow_OpensWithTheSongsPickup_AsksBeforeCuttingNotes_AndNoCancelsTheRun()
    {
        using var folder = new TempFolder("pickuptool");
        using var screen = Screen();
        var tool = EditorTools.Registry.ForAction(EditorAction.PickupBar)!;
        string asked = "";
        bool answer = false;
        // After a No the window opens again: it is filled in once and then cancelled.
        bool isFilled = false;
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request =>
        {
            isFilled = !isFilled;
            return isFilled || answer ? request.Values.With("pickup", "4") : null;
        })
        {
            Confirm = (question, _, _) =>
            {
                asked = question;
                return answer;
            },
        };

        runner.Run(tool, screen);

        Assert.Contains("G: 3 notes", asked, StringComparison.Ordinal);
        Assert.Equal("full 3840 3840 3840", Lengths(screen.Score));
        Assert.Equal("", screen.History.UndoText);

        answer = true;
        var yes = runner.Run(tool, screen);

        Assert.True(yes.Success, yes.Message);
        Assert.Equal("pickup 960 3840 3840", Lengths(screen.Score));
        Assert.Equal("Undo Set pickup bar", screen.History.UndoText);
        Assert.Equal("4", tool.StartWith!(screen).Single(pair => pair.Key == "pickup").Text);
    }

    [Fact]
    public void TheNewSongWindowsPickup_MakesTheFirstBarShort_AndANonsensePickupSaysWhy()
    {
        var made = EditorSongs.CreateEmpty("Idea", beats: 3, unit: 4, pickup: 4);
        var tooLong = EditorSongs.CreateEmpty("Idea", pickup: 16);
        var none = EditorSongs.CreateEmpty("Idea", pickup: 0);

        Assert.Equal("pickup 960", Lengths(made.Song!.Score));
        Assert.Null(tooLong.Song);
        Assert.Equal("A pickup bar is shorter than the bar: type 1 to 15 sixteenths, or 0 for none.", tooLong.Message);
        Assert.Equal("full 3840", Lengths(none.Song!.Score));
    }

    [Fact]
    public void APickup_ThenTwoStaves_UndoneStepByStep_GivesTheFirstSongBack()
    {
        // The two-staff undo swaps the beats of the first bar for copies; the pickup's undo must not put its older beat objects back (the chord lost a note).
        var score = TestSongs.FromAlphaTex("\\title \"P\" . \\track \"Piano\" \\instrument 0 :4 (c5 c3) e4 g2 b4 | :4 c4 b3 d5 c2 |");
        var history = new EditHistory(score);
        var before = EditTestHelper.SavedContent(score);

        Assert.True(history.Do(new PickupBarCommand(4)).Success);
        Assert.True(history.Do(new SetStavesCommand(0, true)).Success);
        Assert.True(history.Undo().Success);
        Assert.True(history.Undo().Success);

        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    private const string PickupSong = "\\title \"T\" . \\track \"G\" :4 1.6 r r r | 2.6 3.6 4.6 5.6 |";

    private static List<double> Starts(Score score) => [.. score.MasterBars.Select(masterBar => masterBar.Start)];

    /// <summary>The bars start where they start after a save and reopen, after the command and after its undo.</summary>
    private static void AssertStartsAsReopened(Score score, IEditCommand command)
    {
        var result = command.Apply(score);
        Assert.True(result.Success, result.Message);
        Assert.Equal(Starts(TestSongs.RoundTrip(score)), Starts(score));
        command.Undo(score);
        Assert.Equal(Starts(TestSongs.RoundTrip(score)), Starts(score));
        Assert.True(command.Apply(score).Success);
    }

    [Fact]
    public void BarsStartAfterThePickup_WhenItIsMadeAnInsertedBarAndAnEditChangesItsLength()
    {
        var score = TestSongs.FromAlphaTex(PickupSong);

        AssertStartsAsReopened(score, new PickupBarCommand(4));
        Assert.Equal([0, 960], Starts(score));
        AssertStartsAsReopened(score, new InsertBarsCommand(1, 1));
        AssertStartsAsReopened(score, new TestEditCommand(0, 0, 0, beat => beat.Duration = Duration.Eighth, "Shorter pickup"));
        Assert.Equal([0, 480, 4320], Starts(score));
        AssertStartsAsReopened(score, new PickupBarCommand(0));
    }

    [Fact]
    public void ARollEditInBarTwo_LeavesThePickupAndTheOtherNotesAsTheyWere()
    {
        var score = TestSongs.FromAlphaTex(PickupSong);
        Assert.True(new PickupBarCommand(4).Apply(score).Success);
        var last = score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[3].Notes[0];
        var item = new SelectedItem(new BeatPosition(0, 0, 1, 0, 3), (int)last.String);
        int pitch = (int)last.RealValue;
        var move = new RollChangeCommand(0, 0, 0, [item], [new RollNoteChange(960 + 2880, 960, 960, pitch + 2, item)], "Move note", 240);

        var result = move.Apply(score);

        Assert.True(result.Success, result.Message);
        var bars = score.Tracks[0].Staves[0].Bars.Select(bar => bar.Voices[0].Beats.SelectMany(beat => beat.Notes).Select(note => (int)note.RealValue - pitch).ToList()).ToList();
        Assert.Equal([[-4], [-3, -2, -1, 2]], bars);
    }

    private const string OneTrack = "\\title \"T\" . \\track \"G\" :4 r r r r | r r r r |";
    private const string TwoTracks = OneTrack + " \\track \"B\" \\instrument 33 \\tuning G2 D2 A1 E1 :4 r r r r | 0.4 0.4 0.4 0.4 |";

    private static EditorScreen PickupScreen(string song, int sixteenths)
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));
        Assert.True(screen.Apply(new PickupBarCommand(sixteenths)).Success);
        return screen;
    }

    private static int Ticks(Score score, int track, int bar) =>
        (int)score.Tracks[track].Staves[0].Bars[bar].Voices[0].Beats.Sum(beat => beat.DisplayDuration);

    /// <summary>The pickup kept its length in every track, no bar is wrong, and undo gives the song of before the edit.</summary>
    private static void AssertPickupKept(EditorScreen screen, int sixteenths, Func<EditResult> edit)
    {
        var before = EditTestHelper.SavedContent(screen.Score);

        var result = edit();

        Assert.True(result.Success, result.Message);
        Assert.All(screen.Score.Tracks, track => Assert.Equal(sixteenths * 240, Ticks(screen.Score, (int)track.Index, 0)));
        Assert.Equal(sixteenths * 240, screen.Score.MasterBars[0].CalculateDuration());
        Assert.Empty(SongCheck.BarLengths(screen.Score));
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Theory]
    [InlineData(OneTrack, 2)]
    [InlineData(TwoTracks, 2)]
    [InlineData(OneTrack, 4)]
    [InlineData(TwoTracks, 4)]
    public void ALongerNoteTypedInAPickup_GoesOnIntoBarTwo(string song, int sixteenths)
    {
        // A quarter note (the length the Editor starts with) on an eighth pickup, a half note on a quarter pickup.
        using var screen = PickupScreen(song, sixteenths);
        if (sixteenths == 4)
        {
            // The rest has no room for a longer length, so it is only chosen for the next note and leaves no undo step.
            Assert.True(screen.Entry.SetLength(Duration.Half).Success);
        }

        AssertPickupKept(screen, sixteenths, () => screen.Entry.TypeFret(5));
    }

    [Theory]
    [InlineData(OneTrack)]
    [InlineData(TwoTracks)]
    public void ALongerLengthOrADotInAPickup_GoesOnIntoBarTwo(string song)
    {
        using var screen = PickupScreen(song, 4);
        Assert.True(screen.Entry.TypeFret(5).Success);
        var first = new BeatPosition(0, 0, 0, 0, 0);

        AssertPickupKept(screen, 4, () => screen.Apply(new SetLengthCommand([first], Duration.Half)));
        AssertPickupKept(screen, 4, () => screen.Apply(new DotCommand([first], 1)));
    }

    [Theory]
    [InlineData(OneTrack)]
    [InlineData(TwoTracks)]
    public void AFullBarPastedIntoAPickup_IsRefused(string song)
    {
        using var screen = PickupScreen(song, 4);
        var items = Enumerable.Range(0, 4).Select(beat => new SelectedItem(new BeatPosition(0, 0, 1, 0, beat), null)).ToList();
        var copied = ClipboardContent.Copy(screen.Score, items, out string problem);
        Assert.Equal("", problem);
        var before = EditTestHelper.SavedContent(screen.Score);

        var result = screen.Apply(new PasteCommand(copied!, new BeatPosition(0, 0, 0, 0, 0)));

        Assert.Equal("Bar 1 is full: shorten a note first.", result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void ClearBars_KeepsThePickupsLength()
    {
        using var screen = PickupScreen(OneTrack, 4);
        Assert.True(screen.Entry.TypeFret(5).Success);

        AssertPickupKept(screen, 4, () => screen.Apply(new ClearBarsCommand([new BeatPosition(0, 0, 0, 0, 0)])));
    }

    [Fact]
    public void SongCheck_ListsATrackThatIsShorterThanThePickup()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" \\ac :4 1.6 | 5.6 5.6 5.6 5.6 | \\track \"B\" \\ac :8 1.6 | :4 5.6 5.6 5.6 5.6 |");

        var problem = Assert.Single(SongCheck.BarLengths(score));

        Assert.Equal((1, 0, false), (problem.TrackIndex, problem.BarIndex, problem.IsTooLong));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    public void NotesPushedOutOfAOneBarPickupSong_GoIntoFullBars(int inserts)
    {
        using var screen = PickupScreen("\\title \"T\" . :4 r r r r |", 4);
        Assert.True(screen.Entry.TypeFret(5).Success);
        var before = EditTestHelper.SavedContent(screen.Score);

        for (int insert = 0; insert < inserts; insert++)
        {
            var result = screen.Apply(new InsertBeatCommand(new BeatPosition(0, 0, 0, 0, 0), Duration.Quarter));
            Assert.True(result.Success, result.Message);
        }

        Assert.All(screen.Score.MasterBars.Skip(1), masterBar => Assert.Equal(FullBar, Ticks(screen.Score, 0, (int)masterBar.Index)));
        for (int insert = 0; insert < inserts; insert++)
        {
            Assert.True(screen.Undo().Success);
        }

        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Theory]
    [InlineData(1, 2)]
    [InlineData(2, 3)]
    public void APatternPutIntoAOneBarPickupSong_GoesOnInFullBars(int patternBars, int songBars)
    {
        using var screen = PickupScreen("\\title \"T\" . :4 r r r r |", 4);
        var steps = Enumerable.Range(0, patternBars * 4).Select(step => new PatternStep(step * Beat, Beat, [64])).ToList();
        var pattern = new LibraryPattern("P", "", PatternKinds.Notes, new Dictionary<string, string>(), new PatternNotes(patternBars * FullBar, false, 0, "Major", steps));
        var before = EditTestHelper.SavedContent(screen.Score);

        var result = screen.Apply(new InsertPatternCommand(pattern, [new SelectedItem(new BeatPosition(0, 0, 0, 0, 0), null)], null));

        Assert.True(result.Success, result.Message);
        Assert.Equal(songBars, screen.Score.MasterBars.Count);
        Assert.All(screen.Score.MasterBars.Skip(1), masterBar => Assert.Equal(FullBar, Ticks(screen.Score, 0, (int)masterBar.Index)));
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Theory]
    [InlineData(":4 1.6.8{gr} 3.6.4 5.6 6.6 7.6", "1,3,5")]
    [InlineData(":4 3.6 5.6 1.6.8{gr} 6.6.4 7.6", "3,5")] // the grace note goes with the note it belongs to
    public void APickup_OverABarWithAGraceNote_KeepsExactlyTheNotesThatFit(string firstBar, string frets)
    {
        var screen = new EditorScreen(new EditorSong(
            TestSongs.FromAlphaTex($"\\title \"T\" . \\track \"G\" {firstBar} | :4 5.6 6.6 7.6 8.6 |"), "", SongPlace.New, [], []));
        var before = EditTestHelper.SavedContent(screen.Score);

        Assert.True(screen.Apply(new PickupBarCommand(8)).Success);

        Assert.Equal(frets, string.Join(",", Frets(FirstBar(screen.Score))));
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Theory]
    [InlineData(4, false, 0)]
    [InlineData(4, true, 0)]
    [InlineData(3, true, 1)]
    public void ClearBar_OnAPickup_LeavesRestsOfThePickupsLength(int sixteenths, bool hasSecondVoice, int cursorVoice)
    {
        string secondVoice = hasSecondVoice ? " \\voice 7.5.4 6.5 r r | r.1 |" : "";
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" :4 5.6 6.6 7.6 8.6 | 5.6.1 |" + secondVoice);
        Assert.True(new PickupBarCommand(sixteenths).Apply(score).Success);
        var clear = () => new ClearBarsCommand([new BeatPosition(0, 0, 0, cursorVoice, 0)]);
        EditTestHelper.AssertUndoRestoresBytes(score, clear());

        var result = clear().Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.All(FirstBar(score), beat => Assert.Empty(beat.Notes));
        Assert.Equal(sixteenths * 240, FirstBar(score).Sum(beat => beat.PlaybackDuration));
        Assert.Equal($"pickup {sixteenths * 240} 3840", Lengths(score));
    }
    private const double MarkTempo = 90;

    private static Score WithTempo(double ratio)
    {
        var score = Open();
        score.MasterBars[0].TempoAutomations.Add(Automation.BuildTempoAutomation(false, ratio, MarkTempo, 2));
        return score;
    }

    /// <summary>Where the test's tempo mark stands: "bar:share of the bar".</summary>
    private static string MarkPlaces(Score score) => string.Join(" ", score.MasterBars.SelectMany(bar => bar.TempoAutomations
        .Where(tempo => tempo.Value == MarkTempo)
        .Select(tempo => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{bar.Index}:{Math.Round(tempo.RatioPosition, 3)}"))));

    [Theory]
    [InlineData(0.5, 12, "0:0.667")]
    [InlineData(0.75, 12, "1:0")]
    [InlineData(0.5, 4, "1:0")]
    [InlineData(0.75, 4, "1:0")]
    public void ATempoInTheFirstBar_KeepsItsTime_OrGoesToBarTwo_AndUndoGivesTheSameSong(double ratio, int sixteenths, string expected)
    {
        var score = WithTempo(ratio);
        EditTestHelper.AssertUndoRestoresBytes(score, new PickupBarCommand(sixteenths));

        Assert.True(new PickupBarCommand(sixteenths).Apply(score).Success);

        Assert.Equal(expected, MarkPlaces(score));
    }

    [Fact]
    public void RemovingAPickup_KeepsTheTimeOfItsTempo()
    {
        var score = Open();
        Assert.True(new PickupBarCommand(4).Apply(score).Success);
        score.MasterBars[0].TempoAutomations.Add(Automation.BuildTempoAutomation(false, 0.5, MarkTempo, 2));
        EditTestHelper.AssertUndoRestoresBytes(score, new PickupBarCommand(0));

        Assert.True(new PickupBarCommand(0).Apply(score).Success);

        Assert.Equal("0:0.875", MarkPlaces(score));
    }

    [Fact]
    public void AFermataOnACutNote_IsTakenOut_AlsoAfterThePickupIsRemovedAgain_AndUndoBringsItBack()
    {
        var score = Open();
        score.MasterBars[0].AddFermata(2 * Beat, new Fermata { Type = FermataType.Medium, Length = 1 });
        EditTestHelper.AssertUndoRestoresBytes(score, new PickupBarCommand(8));

        Assert.True(new PickupBarCommand(8).Apply(score).Success);
        Assert.True(new PickupBarCommand(0).Apply(score).Success);

        Assert.Empty(score.MasterBars[0].Fermata?.Keys().ToList() ?? []);
        Assert.All(FirstBar(score), beat => Assert.Null(beat.Fermata));
    }

    [Fact]
    public void PedalMarks_KeepTheirTime_AndOnePastTheEndGoesToTheEndOfThePickup()
    {
        var score = Open();
        var bar = score.Tracks[0].Staves[0].Bars[0];
        bar.SustainPedals.Add(new SustainPedalMarker { Bar = bar, PedalType = SustainPedalMarkerType.Down, RatioPosition = 0.125 });
        bar.SustainPedals.Add(new SustainPedalMarker { Bar = bar, PedalType = SustainPedalMarkerType.Up, RatioPosition = 0.75 });
        EditTestHelper.AssertUndoRestoresBytes(score, new PickupBarCommand(4));

        Assert.True(new PickupBarCommand(4).Apply(score).Success);

        Assert.Equal([0.5, 1.0], bar.SustainPedals.Select(pedal => pedal.RatioPosition));
    }

    // A quarter tied to a half note, then two eighths.
    private const string TieOverTheNewEnd = "\\title \"T\" . \\track \"G\" :4 5.6 :2 -.6 :8 7.6 7.6 | :1 8.6 |";

    // Both notes of the tie lie behind the new end.
    private const string TieInTheCutPart = "\\title \"T\" . \\track \"G\" :4 5.6 6.6 :8 7.6 -.6 7.6 -.6 | :1 8.6 |";

    [Fact]
    public void ATieOverTheNewEnd_IsTakenOffTheKeptNote_WhichSoundsAsLongAsItIsWritten()
    {
        var score = TestSongs.FromAlphaTex(TieOverTheNewEnd);
        NotePerformances.Set(FirstBar(score)[0].Notes[0], new NotePerformance(LengthTicks: 2880));
        var before = EditTestHelper.SavedContent(score);
        var command = new PickupBarCommand(4);

        Assert.True(command.Apply(score).Success);

        var kept = FirstBar(score)[0].Notes[0];
        Assert.Null(kept.TieDestination);
        Assert.Equal(Beat, MidiNotes(score)[0].Length * Beat / QuartersInTicks(score));
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        Assert.NotNull(FirstBar(score)[0].Notes[0].TieDestination);
    }

    [Fact]
    public void ATieInsideTheCutPart_GoesWithItsNotes_AndUndoGivesTheSameSong()
    {
        var score = TestSongs.FromAlphaTex(TieInTheCutPart);

        var result = new PickupBarCommand(4).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(["5"], Frets(FirstBar(score)));
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(TieInTheCutPart), new PickupBarCommand(4));
        EditTestHelper.AssertRedoRepeatsApply(TestSongs.FromAlphaTex(TieInTheCutPart), new PickupBarCommand(4));
    }

    [Fact]
    public void ATieIntoBarTwo_IsRefused_AndChangesNothing()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" :4 5.6 6.6 7.6 8.6 | -.6 6.6 7.6 8.6 |");
        var before = EditTestHelper.SavedContent(score);

        var result = new PickupBarCommand(4).Apply(score);

        Assert.False(result.Success);
        Assert.StartsWith("A tied note leaves the first bar", result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void ALeadInTypedAtTheEndOfTheBar_KeepsItsNote_AndTheRestsInFrontGo()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" :2 r{d} :4 5.6 | -.6 6.6 7.6 8.6 | \\track \"B\" r.1 | :4 5.6 6.6 7.6 8.6 |");
        var before = EditTestHelper.SavedContent(score);
        var command = new PickupBarCommand(4);
        Assert.Empty(PickupBarCommand.Lost(score, 4));

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(["5"], Frets(FirstBar(score)));
        Assert.Equal(["r"], Frets(FirstBar(score, 1)));
        Assert.Equal(Beat, FirstBar(score, 1).Sum(beat => beat.PlaybackDuration));
        Assert.True(score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[0].Notes[0].IsTieDestination);
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void ARestFollowedByANoteThatIsNotAtTheEnd_AsksAsBefore()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" :2 r 5.6 |");

        Assert.NotEmpty(PickupBarCommand.Lost(score, 4));
    }

    private const string RestingSecondTrack = " \\track \"B\" \\instrument 33 \\tuning G2 D2 A1 E1 :4 0.4 r r r | 0.4 0.4 0.4 0.4 |";

    [Theory]
    [InlineData("{gr}", ":4 3.6 1.6.8GRACE 5.6.4 r r", "3", 2, 960)]
    [InlineData("{gr ob}", ":4 3.6 1.6.8GRACE 5.6.4 r r", "3", 2, 960)]
    [InlineData("{gr}", ":4 1.6.8GRACE 3.6.4 r r r", "1,3", 0, 1080)]
    [InlineData("{gr ob}", ":4 1.6.8GRACE 3.6.4 r r r", "1,3", 0, 960)]
    public void AGraceNote_TakesNoTimeInAPickup_AndGoesWithItsNote(string grace, string firstBar, string frets, int lostNotes, int drawnTicks)
    {
        string song = $"\\title \"T\" . \\track \"G\" {firstBar.Replace("GRACE", grace, StringComparison.Ordinal)} | :4 5.6 6.6 7.6 8.6 |" + RestingSecondTrack;
        var score = TestSongs.FromAlphaTex(song);
        Assert.Equal(lostNotes, PickupBarCommand.Lost(score, 4).Sum(entry => entry.Notes));

        Assert.True(new PickupBarCommand(4).Apply(score).Success);

        Assert.Equal(frets, string.Join(",", Frets(FirstBar(score))));
        // alphaTab draws a grace note before the first note of a song in front of the bar's start; the written length stays the pickup's.
        Assert.Equal($"pickup {drawnTicks} 3840", Lengths(score));
        Assert.Empty(SongCheck.BarLengths(score));
        Assert.Equal(Beat, FirstBar(score).Sum(BarRules.WrittenLength));
        Assert.Equal(Beat, FirstBar(score, 1).Sum(BarRules.WrittenLength));
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(song), new PickupBarCommand(4));
    }

    [Theory]
    [InlineData(0.875, 3360, "0:0.5", 480)]
    [InlineData(0.25, 960, "0:0", 0)]
    public void RestsInFrontOfALeadIn_TakeATempoAndAFermataOfTheFirstBarAlong(double ratio, int fermataAt, string tempoPlace, int fermataPlace)
    {
        const string song = "\\title \"T\" . \\track \"G\" :2 r{d} :4 5.6 | :4 5.6 6.6 7.6 8.6 |";
        var score = TestSongs.FromAlphaTex(song);
        score.MasterBars[0].TempoAutomations.Add(Automation.BuildTempoAutomation(false, ratio, MarkTempo, 2));
        score.MasterBars[0].AddFermata(fermataAt, new Fermata { Type = FermataType.Medium, Length = 1 });
        EditTestHelper.AssertUndoRestoresBytes(score, new PickupBarCommand(4));

        Assert.True(new PickupBarCommand(4).Apply(score).Success);

        Assert.Equal(tempoPlace, MarkPlaces(score));
        Assert.Equal([(double)fermataPlace], score.MasterBars[0].Fermata!.Keys().ToList());
    }

    /// <summary>Two tracks whose first bar holds one empty beat each, with a text on the first of them and a tempo mark on the bar.</summary>
    private static Score EmptyFirstBar()
    {
        var score = TestSongs.FromAlphaTex(
            "\\title \"T\" . \\track \"G\" :1 r | :4 5.6 6.6 7.6 8.6 | \\track \"B\" \\instrument 33 \\tuning G2 D2 A1 E1 :1 r | :4 0.4 0.3 0.4 0.3 |");
        foreach (var track in score.Tracks)
        {
            var bar = track.Staves[0].Bars[0];
            bar.Voices[0].Beats[0].IsEmpty = true;
            BarRules.Finish([bar]);
            Assert.True(bar.Voices[0].IsEmpty);
        }

        FirstBar(score)[0].Text = "Wait";
        score.MasterBars[0].TempoAutomations.Clear();
        Assert.NotNull(BarLayout.KeepTempo(score.MasterBars[0], 90));
        return score;
    }

    private static void AssertEmptyBarBecame(Score score, int ticks)
    {
        Assert.Equal($"pickup {ticks} 3840", Lengths(score));
        Assert.All(score.Tracks, track => Assert.Equal(ticks, Ticks(score, (int)track.Index, 0)));
        Assert.Equal("Wait", FirstBar(score)[0].Text);
        Assert.Equal(90, Assert.Single(score.MasterBars[0].TempoAutomations).Value);
    }

    [Fact]
    public void AnEmptyFirstBar_BecomesAPickupOfTheAskedLength_InEveryTrack_AndOneUndoGivesTheSongBack()
    {
        using var screen = new EditorScreen(new EditorSong(EmptyFirstBar(), "", SongPlace.New, [], []));
        var before = EditTestHelper.SavedContent(screen.Score);

        var result = screen.Apply(new PickupBarCommand(8));

        Assert.True(result.Success, result.Message);
        AssertEmptyBarBecame(screen.Score, 1920);
        Assert.Equal(8, PickupBarCommand.CurrentSixteenths(screen.Score));
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void NotesTypedInAPickupMadeFromAnEmptyBar_FillItAndGoOnInBarTwo()
    {
        using var screen = new EditorScreen(new EditorSong(EmptyFirstBar(), "", SongPlace.New, [], []));
        Assert.True(screen.Apply(new PickupBarCommand(8)).Success);

        Assert.True(screen.Entry.TypeFret(5).Success);
        screen.Cursor.NextBeat();
        Assert.True(screen.Entry.TypeFret(7).Success);
        screen.Cursor.NextBeat();
        Assert.True(screen.Entry.TypeFret(9).Success);

        Assert.Equal(["5", "7"], Frets(FirstBar(screen.Score)));
        Assert.Equal("9", Frets([.. screen.Score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats])[0]);
    }

    [Fact]
    public void APickupMadeFromAnEmptyBar_CanBeMadeShorter_AndTakenOffAgain()
    {
        using var screen = new EditorScreen(new EditorSong(EmptyFirstBar(), "", SongPlace.New, [], []));
        Assert.True(screen.Apply(new PickupBarCommand(8)).Success);

        Assert.True(screen.Apply(new PickupBarCommand(4)).Success);
        AssertEmptyBarBecame(screen.Score, 960);

        Assert.True(screen.Apply(new PickupBarCommand(0)).Success);
        Assert.Equal("full 3840 3840", Lengths(screen.Score));
        Assert.All(screen.Score.Tracks, track => Assert.Equal(FullBar, Ticks(screen.Score, (int)track.Index, 0)));
    }

    private const string TripletSong = "\\title \"T\" . \\track \"Guitar 1\" :8 5.6{tu 3} 6.6{tu 3} 7.6{tu 3} :4 r r r | \\track \"Guitar 2\" :4 r r r r |";

    [Theory]
    [InlineData(2, "A pickup of 2 sixteenths ends inside a triplet of track Guitar 1: choose 4.")]
    [InlineData(3, "A pickup of 3 sixteenths ends inside a triplet of track Guitar 1: choose 4.")]
    [InlineData(1, "A pickup of 1 sixteenth ends inside a triplet of track Guitar 1: choose 4.")]
    public void APickupThatEndsInsideATriplet_IsRefused_AndAsksNoQuestion(int sixteenths, string sentence)
    {
        var score = TestSongs.FromAlphaTex(TripletSong);
        var before = EditTestHelper.SavedContent(score);

        var result = new PickupBarCommand(sixteenths).Apply(score);

        Assert.False(result.Success);
        Assert.Equal(sentence, result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        Assert.Empty(PickupBarCommand.Lost(score, sixteenths));
        Assert.True(new PickupBarCommand(4).Apply(score).Success);
    }

    [Theory]
    [InlineData(":16 1.6{tu 6} 2.6{tu 6} 3.6{tu 6} 4.6{tu 6} 5.6{tu 6} 6.6{tu 6} :4 r r r", 2, 480)]
    [InlineData(":16 1.6{tu 7} 2.6{tu 7} 3.6{tu 7} 4.6{tu 7} 5.6{tu 7} 6.6{tu 7} 7.6{tu 7} :4 r r r", 4, 960)]
    public void APickupThatEndsBetweenTupletNotesOnASixteenth_IsMade_AndTheBarIsFull(string firstBar, int sixteenths, int ticks)
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" " + firstBar + " | :1 r |");

        var result = new PickupBarCommand(sixteenths).Apply(score);

        Assert.True(result.Success, result.Message);
        // Seven notes in the time of four last 959 ticks as alphaTab counts them: a tick less, and no rest to make it up.
        Assert.InRange(score.MasterBars[0].CalculateDuration(), ticks - 1, ticks);
        Assert.DoesNotContain(FirstBar(score), beat => beat.Notes.Count == 0);
    }

    [Fact]
    public void ATripletInVoiceTwoOfTheSecondTrack_IsNamed()
    {
        var score = TestSongs.FromAlphaTex(
            "\\title \"T\" . \\track \"A\" :4 1.6 2.6 3.6 4.6 | :1 r | \\track \"Bass 2\" :4 1.6 2.6 3.6 4.6 | :1 r | \\voice :8 5.5{tu 3} 6.5{tu 3} 7.5{tu 3} :4 r r r | :1 r |");

        var result = new PickupBarCommand(2).Apply(score);

        Assert.Equal("A pickup of 2 sixteenths ends inside a triplet of track Bass 2: choose 4.", result.Message);
    }

    [Fact]
    public void ATripletOfRestsInATrackWithoutNotes_DoesNotRefuseAPickup()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"A\" :4 1.6 2.6 3.6 4.6 | \\track \"B\" :8 r{tu 3} r{tu 3} r{tu 3} :4 r r r |");

        var result = new PickupBarCommand(2).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(480, score.MasterBars[0].CalculateDuration());
    }

    private const string ThreeEighths = "\\title \"T\" . \\track \"A\" \\ac :8 5.6 6.6 7.6 | :1 5.6 | \\track \"B\" \\ac :8 5.5 6.5 7.5 | :1 5.5 | \\track \"C\" \\ac :8 r r r | :1 r |";

    /// <summary>Where the beats with notes of bar 1 start, for the first voice of each track.</summary>
    private static List<string> NoteStarts(Score score) =>
        [.. score.Tracks.Select(track => string.Join(" ", track.Staves[0].Bars[0].Voices[0].Beats.Where(beat => beat.Notes.Count > 0).Select(beat => beat.DisplayStart)))];

    [Fact]
    public void ZeroPutsTheRestsInFrontOfTheNotes_SoTheyKeepTheirPlaceBeforeBarTwo_AlsoAfterSaveAndOpen()
    {
        var score = TestSongs.FromAlphaTex(ThreeEighths);

        string applied = AssertKeptByASaveAndUndoneByUndo(score, new PickupBarCommand(0), changed => string.Join(" | ", NoteStarts(changed)));

        Assert.Equal("2400 2880 3360 | 2400 2880 3360 | ", applied);
        Assert.True(new PickupBarCommand(0).Apply(score).Success);
        Assert.All(score.Tracks, track => Assert.Equal(FullBar, Ticks(score, (int)track.Index, 0)));
        Assert.True(new InsertBarsCommand(0, 2).Apply(score).Success);
    }

    [Fact]
    public void ASecondVoiceShorterThanThePickup_MovesByTheSameTime()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"A\" \\ac :8 5.6 6.6 7.6 | :1 5.6 | \\voice :8 5.5 | :1 r |");

        Assert.True(new PickupBarCommand(0).Apply(score).Success);

        var voices = score.Tracks[0].Staves[0].Bars[0].Voices;
        Assert.All(voices, voice => Assert.Equal(2400, voice.Beats.First(beat => beat.Notes.Count > 0).DisplayStart));
    }

    [Fact]
    public void TheTempoAtTheStartStays_AndTheOtherMarksAndTheStartingVolumeKeepTheirPlace()
    {
        var score = TestSongs.FromAlphaTex(ThreeEighths);
        var first = score.MasterBars[0];
        first.TempoAutomations.Clear();
        first.TempoAutomations.Add(new Automation { Type = AutomationType.Tempo, Value = 100, RatioPosition = 0, IsVisible = true });
        first.TempoAutomations.Add(new Automation { Type = AutomationType.Tempo, Value = 140, RatioPosition = 1.0 / 3, IsVisible = true });
        var pedalled = score.Tracks[0].Staves[0].Bars[0];
        pedalled.SustainPedals.Add(new SustainPedalMarker { Bar = pedalled, PedalType = SustainPedalMarkerType.Down, RatioPosition = 0 });
        FirstBar(score)[0].Automations.Add(new Automation { Type = AutomationType.Volume, Value = 9 });

        Assert.True(new PickupBarCommand(0).Apply(score).Success);

        Assert.Equal([0, 0.75], first.TempoAutomations.Select(mark => mark.RatioPosition));
        Assert.Equal(0.625, Assert.Single(pedalled.SustainPedals).RatioPosition);
        Assert.Contains(FirstBar(score)[0].Automations, mark => mark.Type == AutomationType.Volume);
        Assert.DoesNotContain(FirstBar(score).Skip(1).SelectMany(beat => beat.Automations), mark => mark.Type == AutomationType.Volume);
    }

    [Fact]
    public void APickupMadeFromRestsAndOneNote_GivesTheNoteItsOldPlaceBackWithZero()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" :4 r r r 5.6 | :1 5.6 |");
        Assert.True(new PickupBarCommand(4).Apply(score).Success);

        Assert.True(new PickupBarCommand(0).Apply(score).Success);

        Assert.Equal(["2880"], NoteStarts(score));
    }

    // ----- A first bar that is short by its time signature (SS-QB-C12-C09) -----

    private static string WindowSentence(Score score)
    {
        var tool = EditorTools.Registry.ForAction(EditorAction.PickupBar)!;
        var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
        return tool.Preview?.Invoke(screen, ToolValues.Defaults(PickupTool.Fields)) ?? "";
    }

    [Fact]
    public void TheWindow_NamesAShortFirstBar_AndSaysNothingAboutAFullOne()
    {
        var shortFirst = TestSongs.FromAlphaTex("\\title \"T\" . \\ts 1 4 :4 1.6 | \\ts 4 4 2.6 3.6 4.6 5.6 |");

        Assert.Equal("The first bar is a short bar of 1/4. How to move the bar lines stands in the guide under Audio input.", WindowSentence(shortFirst));
        Assert.Equal("", WindowSentence(Open()));
    }

    /// <summary>The fret of each note, grace notes too, in the order of the song.</summary>
    private static List<int> AllFrets(Score score) =>
        [.. score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).SelectMany(beat => beat.Notes).Where(note => !note.IsTieDestination).Select(note => (int)note.Fret)];

    [Fact]
    public void TheGuidesWayToMoveTheBarLines_DisplacingEverythingLater_KeepsEveryNoteAndEveryBar()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\ts 1 4 :4 1.6 | \\ts 4 4 2.6 3.6 4.6 5.6 | 6.6 :8 7.6{tu 3} 7.6{tu 3} 7.6{tu 3} :4 8.6 14.6.32{gr} 9.6.4 | 10.6 11.6 12.6 13.6 | r.1 |");
        var frets = AllFrets(score);
        var before = EditTestHelper.SavedContent(score);
        var everything = score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).Select(beat => new SelectedItem(BeatPosition.Of(beat), null)).ToList();
        var history = new EditHistory(score);

        var result = history.Do(new DisplaceCommand(everything, 3 * Beat, DisplaceEdge.Cut));

        Assert.True(result.Success, result.Message);
        Assert.Equal(5, score.MasterBars.Count);
        Assert.Equal(frets, AllFrets(score));
        Assert.Equal(3, (int)score.Tracks[0].Staves[0].Bars[2].Voices[0].Beats[0].Notes[0].Fret);
        Assert.True(history.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }
}
