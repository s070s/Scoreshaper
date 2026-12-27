using GuitarProWizard.Core.Building;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class BarRulesTests
{
    private const string TwoBars = "\\title \"T\" . :4 0.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 |";

    private static TestEditCommand SetFret(int bar, int fret) =>
        new(0, bar, 0, beat => beat.Notes[0].Fret = fret, $"Set fret {fret}");

    [Fact]
    public void FretChange_IsSavedReopenedAndUndoneToTheSameBytes()
    {
        EditTestHelper.AssertSavedAs(TestSongs.FromAlphaTex(TwoBars), SetFret(0, 7), "\\title \"T\" . :4 7.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 |");
        EditTestHelper.AssertSavesAsMidi(TestSongs.FromAlphaTex(TwoBars), SetFret(1, 3));
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(TwoBars), SetFret(0, 7));
    }

    [Fact]
    public void LongerNote_IsRefusedAndLeavesTheSongByteIdentical()
    {
        var score = TestSongs.FromAlphaTex(TwoBars);
        var before = EditTestHelper.SavedContent(score);
        var longer = new TestEditCommand(0, 1, 0, beat => beat.Duration = Duration.Half, "Make the note longer");

        var result = longer.Apply(score);

        Assert.False(result.Success);
        Assert.Equal("Bar 2 is full: shorten a note first.", result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void FretAboveTheLimit_IsRefusedWithAPlainSentence()
    {
        var score = TestSongs.FromAlphaTex(TwoBars);
        var before = EditTestHelper.SavedContent(score);

        var result = SetFret(0, 30).Apply(score);

        Assert.False(result.Success);
        Assert.Equal("Bar 1: fret 30 cannot be played; frets go from 0 to 24.", result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void FretLimit_ShrinksWithTheCapo()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\capo 2 :4 0.6 2.6 3.6 0.6 |");

        Assert.Equal("", SetFret(0, 22).Apply(score).Message);
        Assert.Equal("Bar 1: fret 23 cannot be played; frets go from 0 to 22.", SetFret(0, 23).Apply(score).Message);
    }

    [Fact]
    public void Result_NamesTheChangedBars()
    {
        var result = SetFret(1, 3).Apply(TestSongs.FromAlphaTex(TwoBars));

        Assert.Equal([1], result.ChangedBars);
    }

    [Fact]
    public void OpenedSongWithAShortBar_IsReportedAndNotChanged()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 0.6 2.6 3.6 | 5.6 5.6 5.6 5.6 |");
        var before = EditTestHelper.SavedContent(score);

        var problems = BarRules.FindLengthProblems(score);

        var problem = Assert.Single(problems);
        Assert.Equal((0, 0, 0), (problem.TrackIndex, problem.BarIndex, problem.VoiceIndex));
        Assert.Equal((2880.0, 3840.0), (problem.ActualTicks, problem.ExpectedTicks));
        Assert.False(problem.IsTooLong);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void CorrectSong_HasNoLengthProblems()
    {
        Assert.Empty(BarRules.FindLengthProblems(TestSongs.FromAlphaTex(TwoBars)));
    }

    // alphaTab plays a grace note before the beat in the bar before, so it counts such a bar as 3960 ticks long.
    private const string GraceBars = "\\title \"T\" . :4 0.6 2.6 3.6 0.6 | 1.6.8{gr} 3.6.4 5.6 5.6 5.6 |";
    private const string GracePickup = "\\title \"T\" . \\ac :4 1.6.8{gr} 3.6.4 | 5.6 5.6 5.6 5.6 |";

    private static SelectedItem Item(int bar, int beat) => new(new BeatPosition(0, 0, bar, 0, beat), null);

    [Fact]
    public void ABarThatOpensWithAGraceNoteBeforeTheBeat_CanBeChanged_AndSoCanTheBarBeforeIt()
    {
        Assert.Equal(3960, TestSongs.FromAlphaTex(GraceBars).Tracks[0].Staves[0].Bars[1].Voices[0].CalculateDuration());
        Assert.Empty(BarRules.FindLengthProblems(TestSongs.FromAlphaTex(GraceBars)));
        Assert.Empty(SongCheck.BarLengths(TestSongs.FromAlphaTex(GraceBars)));
        IEditCommand[] commands =
        [
            new SetFretCommand(new BeatPosition(0, 0, 1, 0, 2), 1, 7),
            new SetFretCommand(new BeatPosition(0, 0, 0, 0, 1), 1, 7),
            DeleteBeatsCommand.LeaveRests([new BeatPosition(0, 0, 1, 0, 2)]),
            DeleteBeatsCommand.LeaveRests([new BeatPosition(0, 0, 0, 0, 1)]),
            new MoveToVoiceCommand([Item(1, 3)], 2),
            new MoveToVoiceCommand([Item(0, 3)], 2),
            new SplitBarCommand(new BeatPosition(0, 0, 1, 0, 3)),
            new SplitBarCommand(new BeatPosition(0, 0, 0, 0, 2)),
        ];

        foreach (var command in commands)
        {
            EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(GraceBars), command);
        }
    }

    [Fact]
    public void APickupBarThatOpensWithAGraceNote_IsAsLongAsItsWrittenNotes()
    {
        var pickup = TestSongs.FromAlphaTex(GracePickup);
        Assert.True(pickup.MasterBars[0].IsAnacrusis);
        Assert.Equal(1080, pickup.MasterBars[0].CalculateDuration());
        Assert.Empty(BarRules.FindLengthProblems(pickup));
        Assert.Empty(SongCheck.BarLengths(pickup));

        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(GracePickup), new SetFretCommand(new BeatPosition(0, 0, 0, 0, 1), 1, 7));
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(GracePickup), DeleteBeatsCommand.LeaveRests([new BeatPosition(0, 0, 0, 0, 1)]));
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(GracePickup), new MoveToVoiceCommand([Item(0, 1)], 2));
    }

    [Fact]
    public void ATooLongAndATooShortBarThatOpenWithAGraceNote_AreStillFound_AndFixedByTheirWrittenLength()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 0.6 2.6 3.6 0.6 | 1.6.8{gr} 3.6.4 5.6 5.6 5.6 r | 1.6.8{gr} 3.6.4 5.6 5.6 |");

        var problems = BarRules.FindLengthProblems(score);

        Assert.Equal([(1, 4800.0, 3840.0), (2, 2880.0, 3840.0)], problems.Select(problem => (problem.BarIndex, problem.ActualTicks, problem.ExpectedTicks)));
        var fix = new FixBarLengthsCommand(SongCheck.BarLengths(score));
        var before = EditTestHelper.SavedContent(score);
        var result = fix.Apply(score);
        Assert.True(result.Success, result.Message);
        Assert.Empty(BarRules.FindLengthProblems(score));
        fix.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    // A 7:4 group of sixteenths or a 9:8 group of 32nds on beat 1, a quarter on beat 2; voice 2 has its own quarter.
    private static string TupletVoices(int notes, int length, string second) =>
        $"\\title \"T\" . \\voice :{length} " + string.Join(" ", Enumerable.Repeat($"1.6{{tu {notes}}}", notes)) + $" :4 5.6 r r \\voice :4 {second}";

    [Theory]
    [InlineData(7, 16)]
    [InlineData(9, 32)]
    public void AQuarterAfterATuplet_StandsOnBeatTwo_ForMoveToVoiceAndMergeVoices(int notes, int length)
    {
        string onBeatOne = TupletVoices(notes, length, "7.5 r r r");
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(onBeatOne), new MoveToVoiceCommand([Item(0, notes)], 2));

        var score = TestSongs.FromAlphaTex(TupletVoices(notes, length, "r 7.5 r r"));
        var before = EditTestHelper.SavedContent(score);
        var merge = new MergeVoicesCommand([Item(0, 0)]);
        var result = merge.Apply(score);
        Assert.True(result.Success, result.Message);
        Assert.Equal(2, score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[notes].Notes.Count);
        merge.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    private const string GraceBar = "1.6.8{gr} 3.6.4 5.6 5.6 5.6";

    private static string PlayLengths(Score score) => string.Join(" ", ScoreFacts.AllBars(score)
        .SelectMany(bar => bar.Voices).Where(voice => !voice.IsEmpty).SelectMany(voice => voice.Beats).Select(beat => beat.PlaybackDuration));

    [Theory]
    [InlineData("0.6 2.6 3.6 0.6", 840)]
    [InlineData("0.6 2.6 3.6 :16 0.6 0.6 0.6 0.6", 120)]
    [InlineData("0.6 2.6 3.6.8{gr ob} 0.6.4 5.6", 840)]
    public void TheNoteBeforeAGraceNoteInTheNextBar_KeepsItsPlayLength_HoweverOftenEitherBarIsChanged(string firstBar, int lastLength)
    {
        var score = TestSongs.FromAlphaTex($"\\title \"T\" . :4 {firstBar} | {GraceBar} |");
        var history = new EditHistory(score);
        var inGraceBar = new BeatPosition(0, 0, 1, 0, 2);
        for (int step = 0; step < 5; step++)
        {
            Assert.True(history.Do(new SetFretCommand(inGraceBar, 1, 7)).Success);
            Assert.True(history.Undo().Success);
        }

        Assert.True(history.Do(new SetFretCommand(new BeatPosition(0, 0, 0, 0, 0), 1, 7)).Success);

        Assert.Equal(lastLength, score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[^1].PlaybackDuration);
        Assert.Equal(PlayLengths(TestSongs.RoundTrip(score)), PlayLengths(score));
    }

    [Fact]
    public void FourBarsThatAllOpenWithAGraceNote_HaveThePlayLengthsOfTheReopenedSongAfterEdits()
    {
        var score = TestSongs.FromAlphaTex($"\\title \"T\" . :4 {string.Join(" | ", Enumerable.Repeat(GraceBar, 4))} |");

        Assert.True(new SetFretCommand(new BeatPosition(0, 0, 2, 0, 2), 1, 7).Apply(score).Success);
        Assert.True(new SetFretCommand(new BeatPosition(0, 0, 3, 0, 2), 1, 7).Apply(score).Success);

        Assert.Equal(PlayLengths(TestSongs.RoundTrip(score)), PlayLengths(score));
    }

    [Fact]
    public void AnOldFretAboveTheLimit_LeavesTheRestOfItsBarEditable()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\capo 2 :4 23.1 2.6 3.6 0.6 |");
        var typeLow = new TestEditCommand(0, 0, 1, beat => beat.Notes[0].Fret = 5, "Type fret 5");
        var typeHigh = new TestEditCommand(0, 0, 2, beat => beat.Notes[0].Fret = 23, "Type fret 23");

        Assert.True(typeLow.Apply(score).Success);
        Assert.Equal("Bar 1: fret 23 cannot be played; frets go from 0 to 22.", typeHigh.Apply(score).Message);
    }

    [Theory]
    [InlineData("tuning")]
    [InlineData("capo")]
    [InlineData("instrument")]
    [InlineData("palm mute")]
    [InlineData("fret")]
    public void ABarThatWasTooLong_TakesAnEditThatMakesItNoLonger(string edit)
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 3.6 3.6 3.6 3.6 3.6 |");
        Assert.Equal(5, score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Count);

        var result = EditOfAnOddBar(edit).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Single(BarRules.FindLengthProblems(score));
    }

    [Fact]
    public void ABarThatWasTooLong_StillRefusesALongerNote()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 3.6 3.6 3.6 3.6 3.6 |");
        var longer = new TestEditCommand(0, 0, 0, beat => beat.Duration = Duration.Half, "Make the note longer");

        Assert.Equal("Bar 1 is full: shorten a note first.", longer.Apply(score).Message);
    }

    private static IEditCommand EditOfAnOddBar(string edit) => edit switch
    {
        "tuning" => new SetTuningCommand(0, [38, 45, 50, 55, 59, 64], 0, TuningKeep.Sound),
        "capo" => new SetTuningCommand(0, [40, 45, 50, 55, 59, 64], 2, TuningKeep.Sound),
        "instrument" => new ChangeInstrumentCommand(0, InstrumentSetups.Find("Bass")!, false),
        "palm mute" => new PalmMuteCommand([new SelectedItem(new BeatPosition(0, 0, 0, 0, 0), null)]),
        _ => SetFret(0, 5),
    };

    /// <summary>Voice 2 has half notes in the bars named, which join no quarter of voice 1: nothing merges and the sentence names the bars.</summary>
    private static string MergeRefusal(int barCount, Func<int, bool> hasSecondVoice)
    {
        string first = string.Join(" | ", Enumerable.Repeat(":4 5.6 5.6 5.6 5.6", barCount));
        string second = string.Join(" | ", Enumerable.Range(1, barCount).Select(bar => hasSecondVoice(bar) ? ":2 7.5 7.5" : "r.1"));
        var score = TestSongs.FromAlphaTex($"\\title \"T\" . \\voice {first} | \\voice {second} |");
        var items = Enumerable.Range(0, barCount).Select(bar => new SelectedItem(new BeatPosition(0, 0, bar, 0, 0), null)).ToList();
        return new MergeVoicesCommand(items).Apply(score).Message;
    }

    [Theory]
    [InlineData(3, ": bars 1, 2, 3. Nothing")]
    [InlineData(10, ": bars 1-10. Nothing")]
    public void MergeVoices_NamesFewBarsOneByOne_AndManyAsRanges(int barCount, string expected)
    {
        Assert.Contains(expected, MergeRefusal(barCount, _ => true));
    }

    [Fact]
    public void MergeVoices_NamesEightRangesAndCountsTheOtherBars()
    {
        Assert.Contains(": bars 1, 3, 5, 7, 9, 11, 13, 15 and 2 more. Nothing", MergeRefusal(20, bar => bar % 2 == 1));
    }
}
