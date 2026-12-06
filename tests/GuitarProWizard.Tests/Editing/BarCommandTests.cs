using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Validation;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

public class BarCommandTests
{
    private const string Header = "\\title \"T\" . ";

    // Three tracks, three bars each: bar 0 and 2 of track C are rests.
    private const string ThreeTracks = Header +
        "\\track \"A\" :4 0.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 | 1.6 1.6 1.6 1.6 | " +
        "\\track \"B\" :4 2.6 2.6 2.6 2.6 | 3.6 3.6 3.6 3.6 | 4.6 4.6 4.6 4.6 | " +
        "\\track \"C\" :4 r r r r | 7.6 7.6 7.6 7.6 | r r r r |";

    private const string TwoEmptyEndBars = Header +
        "\\track \"A\" :4 0.6 0.6 0.6 0.6 | r r r r | r r r r | \\track \"B\" :4 2.6 2.6 2.6 2.6 | r r r r | r r r r |";

    /// <summary>Saved and reopened as expected, every track has the same bars, repeats are fine, MIDI saves, undo gives the same content.</summary>
    private static void Prove(string song, Func<IEditCommand> command, string expectedSong)
    {
        var score = TestSongs.FromAlphaTex(song);
        EditTestHelper.AssertSavedAs(score, command(), expectedSong);
        AssertAligned(score);
        Assert.Equal("", OutputValidator.CheckRepeats(score));
        EditTestHelper.AssertSavesAsMidi(TestSongs.FromAlphaTex(song), command());
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(song), command());
    }

    private static void AssertAligned(Score score)
    {
        double start = 0;
        foreach (var masterBar in score.MasterBars)
        {
            Assert.Equal(start, masterBar.Start);
            start += masterBar.CalculateDuration();
        }

        foreach (var staff in score.Tracks.SelectMany(track => track.Staves))
        {
            Assert.Equal(score.MasterBars.Count, staff.Bars.Count);
            Assert.All(staff.Bars, bar => Assert.Equal(score.MasterBars[(int)bar.Index], bar.MasterBar));
        }
    }

    [Fact]
    public void InsertBars_BeforeABarPutsWholeRestsInEveryTrack()
    {
        Prove(ThreeTracks, () => new InsertBarsCommand(1, 1), Header +
            "\\track \"A\" :4 0.6.4 2.6.4 3.6.4 0.6.4 | r.1 | 5.6.4 5.6.4 5.6.4 5.6.4 | 1.6.4 1.6.4 1.6.4 1.6.4 | " +
            "\\track \"B\" :4 2.6.4 2.6.4 2.6.4 2.6.4 | r.1 | 3.6.4 3.6.4 3.6.4 3.6.4 | 4.6.4 4.6.4 4.6.4 4.6.4 | " +
            "\\track \"C\" :4 r.4 r.4 r.4 r.4 | r.1 | 7.6.4 7.6.4 7.6.4 7.6.4 | r.4 r.4 r.4 r.4 |");
    }

    [Fact]
    public void InsertBars_AtTheEndAndSeveralBarsAtOnce()
    {
        Prove(TwoBars, () => new InsertBarsCommand(2, 2), Song("0.6.4 2.6.4 3.6.4 0.6.4 | 5.6.4 5.6.4 5.6.4 5.6.4 | r.1 | r.1 |"));
    }

    [Fact]
    public void InsertBars_CopyTheTimeSignatureOfTheBarBefore()
    {
        var score = TestSongs.FromAlphaTex(Song("0.6 2.6 3.6 | 5.6 5.6 5.6 |"));
        score.MasterBars.ToList().ForEach(masterBar => masterBar.TimeSignatureNumerator = 3);
        Assert.True(new InsertBarsCommand(2, 1).Apply(score).Success);

        Assert.Equal(3, score.MasterBars[2].TimeSignatureNumerator);
        Assert.Equal(2880, score.Tracks[0].Staves[0].Bars[2].Voices[0].CalculateDuration());
    }

    [Fact]
    public void InsertBars_OutsideTheSongOrZeroBarsIsRefused()
    {
        AssertRefused(TwoBars, new InsertBarsCommand(3, 1), "There is no such bar in this song.");
        AssertRefused(TwoBars, new InsertBarsCommand(-1, 1), "There is no such bar in this song.");
        AssertRefused(TwoBars, new InsertBarsCommand(1, 0), "Insert at least one bar.");
    }

    [Fact]
    public void InsertBars_ThroughATieIsRefused()
    {
        AssertRefused(Song("0.6 2.6 3.6 0.6 | 0.6 -.6 3.6 0.6 |"), new InsertBarsCommand(1, 1), "A tied note reaches into or out of these bars: remove the tie first.");
    }

    [Fact]
    public void DeleteBars_TakesTheBarOutOfEveryTrack()
    {
        Prove(ThreeTracks, () => new DeleteBarsCommand(1, 1), Header +
            "\\track \"A\" :4 0.6.4 2.6.4 3.6.4 0.6.4 | 1.6.4 1.6.4 1.6.4 1.6.4 | " +
            "\\track \"B\" :4 2.6.4 2.6.4 2.6.4 2.6.4 | 4.6.4 4.6.4 4.6.4 4.6.4 | " +
            "\\track \"C\" :4 r.4 r.4 r.4 r.4 | r.4 r.4 r.4 r.4 |");
    }

    [Fact]
    public void DeleteBars_ARangeKeepsTheBarsAroundIt()
    {
        Prove(ThreeTracks, () => new DeleteBarsCommand(1, 2), Header +
            "\\track \"A\" :4 0.6.4 2.6.4 3.6.4 0.6.4 | \\track \"B\" :4 2.6.4 2.6.4 2.6.4 2.6.4 | \\track \"C\" :4 r.4 r.4 r.4 r.4 |");
    }

    [Fact]
    public void DeleteBars_ASelectionOverDeletedBarsShrinksToWhatIsLeft()
    {
        var score = TestSongs.FromAlphaTex(ThreeTracks);
        var selection = new Selection();
        selection.SelectBars(score, 0, 2, 1, 2);
        int before = selection.Items.Count;

        Assert.True(new DeleteBarsCommand(2, 2).Apply(score).Success);
        selection.Refresh(score);

        Assert.Equal(before / 2, selection.Items.Count);
        Assert.All(selection.Items, item => Assert.Equal(1, item.Position.Bar));
    }

    [Fact]
    public void DeleteBars_EveryBarOrNoSuchBarIsRefused()
    {
        AssertRefused(TwoBars, new DeleteBarsCommand(0, 1), "A song needs at least one bar.");
        AssertRefused(TwoBars, new DeleteBarsCommand(5, 5), "There is no such bar in this song.");
    }

    [Fact]
    public void DeleteBars_ARepeatEndWithoutItsStartIsRefusedAndTheWholeRepeatGoes()
    {
        static Score Repeated()
        {
            var score = TestSongs.FromAlphaTex(Song("0.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 | 1.6 1.6 1.6 1.6 |"));
            score.MasterBars[0].IsRepeatStart = true;
            score.MasterBars[1].RepeatCount = 2;
            score.RebuildRepeatGroups();
            return score;
        }

        var refused = Repeated();
        var result = new DeleteBarsCommand(1, 1).Apply(refused);
        Assert.False(result.Success);
        Assert.Equal("A repeat start would be left without its end: delete the whole repeat.", result.Message);
        Assert.Equal(3, refused.MasterBars.Count);

        var whole = Repeated();
        Assert.True(new DeleteBarsCommand(0, 1).Apply(whole).Success);
        Assert.Equal("", OutputValidator.CheckRepeats(whole));
        Assert.Single(whole.MasterBars);
    }

    [Fact]
    public void TrimEmptyEnd_RemovesTheEmptyBarsAtTheEndInOneStep()
    {
        Prove(TwoEmptyEndBars, () => TrimEmptyEndCommand.For(TestSongs.FromAlphaTex(TwoEmptyEndBars)), Header +
            "\\track \"A\" :4 0.6.4 0.6.4 0.6.4 0.6.4 | \\track \"B\" :4 2.6.4 2.6.4 2.6.4 2.6.4 |");
    }

    [Fact]
    public void TrimEmptyEnd_WithNoEmptyBarAtTheEndIsRefused()
    {
        var score = TestSongs.FromAlphaTex(TwoBars);
        AssertRefused(TwoBars, TrimEmptyEndCommand.For(score), "There are no empty bars at the end.");
    }

    [Fact]
    public void TimeSignature_LongerBarGetsRestsAtTheEndAndOnlyItsOwnRunChanges()
    {
        var score = TestSongs.FromAlphaTex(TwoBars);
        EditTestHelper.AssertSavedAs(score, new TimeSignatureCommand(1, 5, 4), Song("0.6.4 2.6.4 3.6.4 0.6.4 | 5.6.4 5.6.4 5.6.4 5.6.4 |"));

        var reopened = ScoreReader.Load(GuitarProWriter.ToBytes(score));
        Assert.Equal([4.0, 5.0], reopened.MasterBars.Select(masterBar => masterBar.TimeSignatureNumerator));
        Assert.Equal(4800, reopened.Tracks[0].Staves[0].Bars[1].Voices[0].CalculateDuration());
        AssertAligned(score);
        EditTestHelper.AssertSavesAsMidi(TestSongs.FromAlphaTex(TwoBars), new TimeSignatureCommand(1, 5, 4));
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(TwoBars), new TimeSignatureCommand(0, 5, 4));
    }

    [Fact]
    public void TimeSignature_RemovingTakesTheSignatureBefore()
    {
        string song = Song("0.6 2.6 3.6 0.6 | \\ts 3 4 0.6 2.6 3.6 |");
        var score = TestSongs.FromAlphaTex(song);
        EditTestHelper.AssertSavedAs(score, TimeSignatureCommand.Remove(1), Song("0.6.4 2.6.4 3.6.4 0.6.4 | 0.6.4 2.6.4 3.6.4 |"));
        Assert.Equal(4, score.MasterBars[1].TimeSignatureNumerator);
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(song), TimeSignatureCommand.Remove(1));
    }

    [Fact]
    public void TimeSignature_ABarOfRestsIsMadeAgainForTheNewLength()
    {
        var score = TestSongs.FromAlphaTex(Song("0.6 2.6 3.6 0.6 | r.1 |"));
        Assert.True(new TimeSignatureCommand(1, 3, 4).Apply(score).Success);
        Assert.Equal(2880, score.Tracks[0].Staves[0].Bars[1].Voices[0].CalculateDuration());
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(Song("0.6 2.6 3.6 0.6 | r.1 |")), new TimeSignatureCommand(1, 3, 4));
    }

    [Fact]
    public void TimeSignature_AnOverfullBarOrABadSignatureIsRefused()
    {
        AssertRefused(TwoBars, new TimeSignatureCommand(1, 3, 4), "Bar 2 holds 4 beats: shorten it first.");
        AssertRefused(ThreeTracks, new TimeSignatureCommand(0, 3, 4), "Bar 1 holds 4 beats: shorten it first.");
        AssertRefused(TwoBars, new TimeSignatureCommand(1, 33, 4), "A time signature has 1 to 32 beats of a whole, half, quarter, 8th, 16th or 32nd note.");
        AssertRefused(TwoBars, new TimeSignatureCommand(1, 3, 3), "A time signature has 1 to 32 beats of a whole, half, quarter, 8th, 16th or 32nd note.");
        AssertRefused(TwoBars, new TimeSignatureCommand(1, 4, 4), "Bar 2 has this time signature already.");
        AssertRefused(TwoBars, TimeSignatureCommand.Remove(0), "The first bar needs a time signature.");
        AssertRefused(TwoBars, new TimeSignatureCommand(2, 3, 4), "There is no such bar in this song.");
    }

    [Fact]
    public void TimeSignature_PresetsAreAllValid()
    {
        foreach (var (beats, unit) in TimeSignatureCommand.Presets)
        {
            var score = TestSongs.FromAlphaTex(Song("r.1 |"));
            bool isSame = beats == 4 && unit == 4;
            Assert.Equal(!isSame, new TimeSignatureCommand(0, beats, unit).Apply(score).Success);
        }
    }
}
