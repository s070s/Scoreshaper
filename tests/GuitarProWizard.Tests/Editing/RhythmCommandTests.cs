using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

public class RhythmCommandTests
{
    private const string FullBar = "0.6 2.6 3.6 0.6 |";
    private const string FullBarRefused = "Bar 1 is full: shorten a note first.";

    private static List<BeatPosition> At(params int[] beats) => beats.Select(beat => Beat(0, beat)).ToList();

    private const string GraceBar = "0.6 3.6.8{gr} 2.6.4 4.6 5.6 |";
    private const string GraceHasNoLength = "A grace note takes no time in the bar, so its length cannot be changed here.";

    private static IEditCommand LengthCommand(string name, List<BeatPosition> positions) => name switch
    {
        "set" => new SetLengthCommand(positions, Duration.Eighth),
        "shorter" => new ScaleLengthsCommand(positions, false),
        "by" => new LengthByCommand(positions, false, LengthByUnit.Percent, 50),
        "split" => new SplitCommand(positions),
        _ => new DotCommand(positions, 1),
    };

    /// <summary>Each beat of the first voice as "fret or r @ start + length"; a grace note has no time of its own and reads "g" and its fret.</summary>
    private static string Times(Score score) => string.Join(" ", score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).Select(beat =>
    {
        string frets = beat.Notes.Count == 0 ? "r" : string.Join("+", beat.Notes.Select(note => note.Fret));
        return beat.GraceType == GraceType.None ? $"{frets}@{beat.DisplayStart}+{beat.DisplayDuration}" : $"g{frets}";
    }));

    [Theory]
    [InlineData("set", "0@0+480 r@480+480 g3 2@960+480 r@1440+480 4@1920+480 r@2400+480 5@2880+480 r@3360+480")]
    [InlineData("shorter", "0@0+480 r@480+480 g3 2@960+480 r@1440+480 4@1920+480 r@2400+480 5@2880+480 r@3360+480")]
    [InlineData("by", "0@0+480 r@480+480 g3 2@960+480 r@1440+480 4@1920+480 r@2400+480 5@2880+480 r@3360+480")]
    [InlineData("split", "0@0+480 0@480+480 g3 2@960+480 2@1440+480 4@1920+480 4@2400+480 5@2880+480 5@3360+480")]
    public void LengthCommands_LeaveAGraceNoteOfTheSelectionOut(string name, string expected)
    {
        var score = TestSongs.FromAlphaTex(Song(GraceBar));
        var command = LengthCommand(name, At(0, 1, 2, 3, 4));

        Assert.True(command.Apply(score).Success);

        Assert.Equal(expected, Times(score));
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(Song(GraceBar)), LengthCommand(name, At(0, 1, 2, 3, 4)));
    }

    [Fact]
    public void Dot_LeavesAGraceNoteOfTheSelectionOut()
    {
        const string song = "0.6 3.6.8{gr} 2.6.4 r.2 |";
        var score = TestSongs.FromAlphaTex(Song(song));

        Assert.True(new DotCommand(At(0, 1, 2), 1).Apply(score).Success);

        Assert.Equal("0@0+1440 g3 2@1440+1440 r@2880+960", Times(score));
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(Song(song)), new DotCommand(At(0, 1, 2), 1));
    }

    [Theory]
    [InlineData("set")]
    [InlineData("shorter")]
    [InlineData("by")]
    [InlineData("split")]
    [InlineData("dot")]
    public void LengthCommands_OnGraceNotesAlone_AreRefusedWithASentence(string name)
    {
        AssertRefused(Song(GraceBar), LengthCommand(name, At(1)), GraceHasNoLength);
    }

    [Fact]
    public void SetLength_ShorterFillsTheBarWithRests()
    {
        AssertProven(Song(FullBar), () => new SetLengthCommand(At(0), Duration.Eighth), "0.6.8 r.8 2.6.4 3.6.4 0.6.4 |");
    }

    [Fact]
    public void SetLength_LongerFitsWhenTheBarHasRoom_ElsePushesTheMusicOn()
    {
        AssertProven(Song("0.6 2.6 |"), () => new SetLengthCommand(At(1), Duration.Half), "0.6.4 2.6.2 |");
        AssertProven(Song(FullBar), () => new SetLengthCommand(At(0), Duration.Half), "0.6.2 2.6.4 3.6.4 | 0.6.4 r.4 r.2 |");
    }

    [Fact]
    public void SetLength_LongerUsesUpTheRestsAfterTheNote_NoteByNote()
    {
        // Quarter to half over two quarter rests: one rest is used, one stays.
        AssertProven(Song("0.6 r.4 r.4 3.6 |"), () => new SetLengthCommand(At(0), Duration.Half), "0.6.2 r.4 3.6.4 |");
        // Two eighth rests give one quarter.
        AssertProven(Song("0.6 r.8 r.8 r.4 3.6.4 |"), () => new SetLengthCommand(At(0), Duration.Half), "0.6.2 r.4 3.6.4 |");
        // A rest used only in part is split: the rest of it stays a rest.
        AssertProven(Song("0.6 r.2 3.6.4 |"), () => new SetLengthCommand(At(0), Duration.Half), "0.6.2 r.4 3.6.4 |");
        // All the rests of the bar go.
        AssertProven(Song("0.6 r.4 r.4 r.4 |"), () => new SetLengthCommand(At(0), Duration.Whole), "0.6.1 |");
        // A later note of the bar grows the same way and every pitch stays.
        AssertProven(Song("0.6 r.4 2.6 r.4 |"), () => new ScaleLengthsCommand(At(2), true), "0.6.4 r.4 2.6.2 |");
    }

    [Fact]
    public void SetLength_LongerWithANoteAfterIt_PushesThatNoteIntoTheRestsLaterOrOn()
    {
        AssertProven(Song("0.6 2.6 r.4 r.4 |"), () => new SetLengthCommand(At(0), Duration.Half), "0.6.2 2.6.4 r.4 |");
        AssertProven(Song("0.6 r.4 2.6 r.4 |"), () => new SetLengthCommand(At(0), Duration.Whole), "0.6.1 | 2.6.4 r.4 r.2 |");
    }

    [Fact]
    public void Dot_UsesUpTheRestAfterTheNote_NoteByNote()
    {
        // A dotted quarter takes an eighth rest whole.
        AssertProven(Song("0.6.4 r.8 r.8 2.6.4 3.6.4 |"), () => new DotCommand(At(0), 1), "0.6.4{d} r.8 2.6.4 3.6.4 |");
        // Part of an eighth rest: the rest of it is a 16th rest.
        AssertProven(Song("0.6.8 r.8 r.4 3.6.2 |"), () => new DotCommand(At(0), 1), "0.6.8{d} r.16 r.4 3.6.2 |");
        // Two dots over a quarter rest: three quarters of a beat are used, a 16th rest stays.
        AssertProven(Song("0.6.4 r.4 2.6.2 |"), () => new DotCommand(At(0), 2), "0.6.4{dd} r.16 2.6.2 |");
        AssertProven(Song("0.6 2.6 r.4 r.4 |"), () => new DotCommand(At(0), 1), "0.6.4{d} 2.6.4 r.4 r.8 |");
    }

    [Fact]
    public void SetLength_SelectedRestsInARow_AreDividedAgainIntoThatLength()
    {
        AssertProven(Song("r r r r |"), () => new SetLengthCommand(At(0, 1, 2, 3), Duration.Eighth), "r.8 r.8 r.8 r.8 r.8 r.8 r.8 r.8 |");
        // Three quarters of time in halves: one half and a quarter that is left.
        AssertProven(Song("r r r 0.6 |"), () => new SetLengthCommand(At(0, 1, 2), Duration.Half), "r.2 r.4 0.6.4 |");
        // A note between the rests makes two runs; each is divided on its own and the note stays.
        AssertProven(Song("r.8 r.8 0.6.4 r.8 r.8 r.4 |"), () => new SetLengthCommand(At(0, 1, 3, 4), Duration.Sixteenth),
            "r.16 r.16 r.16 r.16 0.6.4 r.16 r.16 r.16 r.16 r.4 |");
    }

    [Fact]
    public void SetLength_RestsInARowShorterThanTheLength_BecomeOneRestThatTakesTheRestsAfterIt()
    {
        AssertProven(Song("0.6 r.8 r.8 r.4 2.6.4 |"), () => new SetLengthCommand(At(1, 2), Duration.Half), "0.6.4 r.2 2.6.4 |");
        AssertRefused(Song("0.6 r.8 r.8 2.6.4 3.6.4 |"), new SetLengthCommand(At(1, 2), Duration.Half), FullBarRefused);
    }

    [Fact]
    public void SetLength_SeveralBeatsAtOnce()
    {
        AssertProven(Song(FullBar), () => new SetLengthCommand(At(0, 2), Duration.Sixteenth), "0.6.16 r.8{d} 2.6.4 3.6.16 r.8{d} 0.6.4 |");
    }

    [Fact]
    public void SetLength_OutsideWholeTo64thOrOnANoBeatIsRefused()
    {
        AssertRefused(Song(FullBar), new SetLengthCommand(At(0), Duration.OneHundredTwentyEighth), "A length goes from a 1/1 note to a 1/64 note.");
        AssertRefused(Song(FullBar), new SetLengthCommand(At(9), Duration.Eighth), "There is no such beat in this song.");
        AssertRefused(Song(FullBar), new SetLengthCommand([], Duration.Eighth), "Select a note or rest first.");
    }

    [Fact]
    public void SetLength_ATupletBeatIsRefused()
    {
        AssertRefused(Song("0.6 {tu 3} 2.6 {tu 3} 3.6 {tu 3} 0.6.2 0.6 |"), new SetLengthCommand(At(0), Duration.Eighth), "This beat is part of a tuplet, so its length cannot be changed here.");
    }

    [Fact]
    public void Dot_SetsOneOrTwoDotsAndRemovesThem()
    {
        AssertProven(Song("0.6.8 2.6.8 |"), () => new DotCommand(At(0), 2), "0.6.8{dd} 2.6.8 |");
        AssertProven(Song("0.6.4{d} 2.6.8 3.6.4 0.6.4 |"), () => new DotCommand(At(0), 0), "0.6.4 r.8 2.6.8 3.6.4 0.6.4 |");

        var score = TestSongs.FromAlphaTex(Song("0.6.8 2.6.8 |"));
        Assert.True(new DotCommand(At(0), 2).Apply(score).Success);
        Assert.Equal(2, score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Dots);
    }

    [Fact]
    public void Dot_OnAFullBarPushesAndTiesOverTheBarLine_AndMoreThanTwoIsRefused()
    {
        AssertProven(Song(FullBar), () => new DotCommand(At(0), 1), "0.6.4{d} 2.6.4 3.6.4 0.6.8 | -.6.8 r.8 r.4 r.2 |");
        AssertRefused(Song(FullBar), new DotCommand(At(0), 3), "A note has no dot, one dot or two dots.");
    }

    [Fact]
    public void ScaleLengths_HalvesOneNoteOrARange()
    {
        AssertProven(Song(FullBar), () => new ScaleLengthsCommand(At(1), false), "0.6.4 2.6.8 r.8 3.6.4 0.6.4 |");
        AssertProven(Song(FullBar), () => new ScaleLengthsCommand(At(0, 1), false), "0.6.8 r.8 2.6.8 r.8 3.6.4 0.6.4 |");
    }

    [Fact]
    public void ScaleLengths_DoublesWhenTheBarHasRoomAndRefusesTheLimits()
    {
        AssertProven(Song("0.6 2.6 |"), () => new ScaleLengthsCommand(At(0, 1), true), "0.6.2 2.6.2 |");
        AssertProven(Song(FullBar), () => new ScaleLengthsCommand(At(0), true), "0.6.2 2.6.4 3.6.4 | 0.6.4 r.4 r.2 |");
        AssertRefused(Song("0.6.1 |"), new ScaleLengthsCommand(At(0), true), "This note is already a 1/1 note, the longest length.");
        AssertRefused(Song("0.6.64 r.64 |"), new ScaleLengthsCommand(At(0), false), "This note is already a 1/64 note, the shortest length.");
    }

    [Fact]
    public void Rest_TurnsABeatIntoARestOfTheChosenLength()
    {
        AssertProven(Song(FullBar), () => RestCommand.ToRest(At(1), Duration.Eighth), "0.6 r.8 r.8 3.6.4 0.6.4 |");
        AssertProven(Song("(0.6 3.5) 2.6 3.6 0.6 |"), () => RestCommand.ToRest(At(0), Duration.Quarter), "r 2.6 3.6 0.6 |");
    }

    [Fact]
    public void Rest_InsertNeedsRoomInTheBar()
    {
        AssertProven(Song("0.6 2.6 |"), () => RestCommand.Insert(Beat(0, 1), Duration.Quarter), "0.6 r 2.6 |");
        AssertRefused(Song(FullBar), RestCommand.Insert(Beat(0, 1), Duration.Quarter), FullBarRefused);
    }

    private const string Triplet = "0.6.8 {tu 3} 2.6.8 {tu 3} 3.6.8 {tu 3} 0.6.2 0.6.4 |";

    [Fact]
    public void Tie_TiesANoteToTheNoteBeforeAlsoAcrossABarline()
    {
        const string inBar = "2.6 2.6 3.6 0.6 |";
        AssertProven(Song(inBar), () => new TieCommand(At(1)), "2.6 -.6 3.6 0.6 |");

        const string twoBars = "0.6 2.6 3.6 5.6 | 5.6 2.6 3.6 0.6 |";
        AssertProven(Song(twoBars), () => new TieCommand([Beat(1, 0)]), "0.6 2.6 3.6 5.6 | -.6 2.6 3.6 0.6 |");
    }

    [Fact]
    public void Tie_ARestTakesOverTheWholeChordBefore()
    {
        const string song = "(0.6 3.5) r 3.6 0.6 |";
        AssertProven(Song(song), () => new TieCommand(At(1)), "(0.6 3.5) (-.6 -.5) 3.6 0.6 |");
    }

    [Fact]
    public void Tie_TakesTheStringAndFretOfTheNoteBefore_NoteByNote()
    {
        // The fret differs: the tied note gets the fret (and so the pitch) of the note before.
        AssertProven(Song(FullBar), () => new TieCommand(At(1)), "0.6 -.6 3.6 0.6 |");
        AssertProven(Song("2.6 2.6 3.6 0.6 |"), () => new TieCommand(At(1, 2)), "2.6 -.6 -.6 0.6 |");

        var score = TestSongs.FromAlphaTex(Song(FullBar));
        Assert.True(new TieCommand(At(1)).Apply(score).Success);
        var tied = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[1].Notes[0];
        Assert.Equal((1.0, 0.0), (tied.String, tied.Fret));
        Assert.Equal(score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0].RealValue, tied.RealValue);
    }

    [Fact]
    public void Tie_OnAChordTiesOnlyTheNoteOnTheGivenString()
    {
        // alphaTab numbers strings from the lowest: ".6" is string 1, ".5" is string 2.
        const string song = "(0.6 3.5) (2.6 4.5) 3.6 0.6 |";
        AssertProven(Song(song), () => new TieCommand(At(1), 1), "(0.6 3.5) (-.6 4.5) 3.6 0.6 |");
        AssertProven(Song(song), () => new TieCommand(At(1), 2), "(0.6 3.5) (2.6 -.5) 3.6 0.6 |");
        AssertProven(Song(song), () => new TieCommand(At(1)), "(0.6 3.5) (-.6 -.5) 3.6 0.6 |");
    }

    private const string GraceInTheWay = "This note has a grace note on its string, so it cannot be held from the note before: delete the grace note first.";

    [Theory]
    [InlineData("7.6.4 6.6.8{gr} 7.6.4 3.6 0.6 |", GraceInTheWay)]
    [InlineData("7.6.4 6.6.8{gr} r.4 3.6 0.6 |", GraceInTheWay)]
    [InlineData("7.6.4 3.5.4 5.4.8{gr} 7.6.4 0.6 |", "There is no note on this string before it to tie to.")]
    public void Tie_OverAGraceNoteOnTheStringIsRefused(string bar, string sentence)
    {
        int tied = bar.Contains("3.5.4", StringComparison.Ordinal) ? 3 : 2;

        AssertRefused(Song(bar), new TieCommand(At(tied)), sentence);
    }

    [Theory]
    [InlineData("7.6.4 3.5.8{gr} 7.6.4 3.6 0.6 |")]
    [InlineData("7.6.4 3.5.8{gr} r.4 3.6 0.6 |")]
    [InlineData("7.6.4 7.6.8{gr} 7.6.4 3.6 0.6 |")]
    public void Tie_PastAGraceNoteOnAnotherStringOrWithTheSameFret_HoldsTheNote(string bar)
    {
        var score = TestSongs.FromAlphaTex(Song(bar));

        var result = new TieCommand(At(2)).Apply(score);

        Assert.True(result.Success, result.Message);
        foreach (var song in new[] { score, TestSongs.RoundTrip(score) })
        {
            var held = song.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[2].Notes.Single();
            Assert.Equal((true, 7.0), (held.IsTieDestination, held.Fret));
        }

        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(Song(bar)), new TieCommand(At(2)));
    }

    private static Score WithDeadSlap(string bars, int beat)
    {
        var score = TestSongs.FromAlphaTex(Song(bars));
        score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[beat].DeadSlapped = true;
        return score;
    }

    [Fact]
    public void ALongerNote_StopsAtADeadSlap_AsAtANote()
    {
        var withNote = new SetLengthCommand(At(0), Duration.Half).Apply(TestSongs.FromAlphaTex(Song("0.6 2.6 r r |")));
        var score = WithDeadSlap("0.6 r r r |", 1);

        var result = new SetLengthCommand(At(0), Duration.Half).Apply(score);

        Assert.Equal((withNote.Success, withNote.Message), (result.Success, result.Message));
        Assert.Single(score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats, beat => beat.DeadSlapped);
    }

    [Fact]
    public void Tie_WithoutANoteOnTheStringBeforeOrNoNoteBeforeIsRefused()
    {
        AssertRefused(Song("2.6 2.5 3.6 0.6 |"), new TieCommand(At(1)), "There is no note on this string before it to tie to.");
        AssertRefused(Song("0.6 (2.6 4.5) 3.6 0.6 |"), new TieCommand(At(1), 2), "There is no note on this string before it to tie to.");
        AssertRefused(Song("0.6 (2.6 4.5) 3.6 0.6 |"), new TieCommand(At(1)), "There is no note on this string before it to tie to.");
        AssertRefused(Song(FullBar), new TieCommand(At(0)), "There is no note before this one to tie to.");
    }

    [Fact]
    public void Tuplet_MakesATripletAndLeavesTheTimeItNoLongerNeedsAsARest()
    {
        const string song = "0.6.8 2.6.8 3.6.8 0.6.8 0.6.4 0.6.4 |";
        const string expected = "0.6.8 {tu 3} 2.6.8 {tu 3} 3.6.8 {tu 3} r.8 0.6.8 0.6.4 0.6.4 |";
        AssertProven(Song(song), () => new TupletCommand(At(0, 1, 2), 3, 2), expected);
        AssertProven(Song("0.6.8 2.6.8 3.6.8 0.6.8 0.6.8 0.6.8 0.6.4 |"), () => new TupletCommand(At(0, 1, 2, 3, 4, 5), 3, 2),
            "0.6.8 {tu 3} 2.6.8 {tu 3} 3.6.8 {tu 3} r.8 0.6.8 {tu 3} 0.6.8 {tu 3} 0.6.8 {tu 3} r.8 0.6.4 |");
    }

    [Fact]
    public void Tuplet_FiveInTheTimeOfFourSavesWithItsTiming()
    {
        const string song = "0.6.16 2.6.16 3.6.16 5.6.16 0.6.16 0.6.16 0.6.16 0.6.16 0.6.4 0.6.4 |";
        const string expected = "0.6.16 {tu 5} 2.6.16 {tu 5} 3.6.16 {tu 5} 5.6.16 {tu 5} 0.6.16 {tu 5} r.16 0.6.16 0.6.16 0.6.16 0.6.4 0.6.4 |";
        AssertProven(Song(song), () => new TupletCommand(At(0, 1, 2, 3, 4), 5, 4), expected);
    }

    [Fact]
    public void Tuplet_PartGroupsOtherRatiosAndFullBarsAreRefused()
    {
        string wholeGroups = "Select whole groups of 3 notes in a row with the same length for a 3 in 2 tuplet.";
        AssertRefused(Song(FullBar), new TupletCommand(At(0, 1), 3, 2), wholeGroups);
        AssertRefused(Song(FullBar), new TupletCommand(At(0, 1, 3), 3, 2), wholeGroups);
        AssertRefused(Song("0.6.8 2.6.4 3.6.8 0.6.4 0.6.4 |"), new TupletCommand(At(0, 1, 2), 3, 2), wholeGroups);
        AssertRefused(Song(FullBar), new TupletCommand(At(0, 1, 2), 14, 8), "ScoreShaper makes tuplets from 3:2 to 13:8, and the duplet 2:3.");
        AssertRefused(Song(Triplet), new TupletCommand(At(0, 1, 2), 3, 2), "This beat is part of a tuplet, so its length cannot be changed here.");
        AssertRefused(Song("0.6.8 2.6.8 3.6.4 0.6.4 0.6.4 |"), new TupletCommand(At(0, 1), 2, 3), FullBarRefused);
    }

    [Fact]
    public void ClearBars_TurnsTheBarsIntoWholeBarRests()
    {
        const string song = "0.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 |";
        AssertProven(Song(song), () => new ClearBarsCommand([Beat(0, 2)]), "r.1 | 5.6.4 5.6.4 5.6.4 5.6.4 |");
        AssertProven(Song(song), () => new ClearBarsCommand([Beat(0, 0), Beat(0, 1), Beat(1, 3)]), "r.1 | r.1 |");
        AssertProven(Song(Triplet), () => new ClearBarsCommand(At(1)), "r.1 |");
    }

    [Fact]
    public void ClearBars_ABarWithATieToABarThatStays_UntiesIt()
    {
        AssertProven(Song("0.6 2.6 3.6 5.6 | -.6 2.6 3.6 0.6 |"), () => new ClearBarsCommand(At(0)), "r.1 | 5.6.4 2.6 3.6 0.6 |");
    }

    [Fact]
    public void Delete_LeavesRestsOrClosesTheGap()
    {
        AssertProven(Song(FullBar), () => DeleteBeatsCommand.LeaveRests(At(1)), "0.6 r 3.6 0.6 |");
        AssertProven(Song("(0.6 3.5) 2.6 3.6 0.6 |"), () => DeleteBeatsCommand.LeaveRests(At(0)), "r 2.6 3.6 0.6 |");
    }

    [Fact]
    public void Delete_ANoteInATupletTurnsIntoARestButTheTimeStaysInThatGroup()
    {
        AssertProven(Song(Triplet), () => DeleteBeatsCommand.LeaveRests(At(1)), "0.6.8 {tu 3} r.8 {tu 3} 3.6.8 {tu 3} 0.6.2 0.6.4 |");
    }

    [Fact]
    public void Delete_ATiedNoteUntiesTheNoteThatStays_AndBothTogetherGo()
    {
        AssertProven(Song("2.6 -.6 3.6 0.6 |"), () => DeleteBeatsCommand.LeaveRests(At(0)), "r 2.6 3.6 0.6 |");
        AssertProven(Song("2.6 -.6 3.6 0.6 |"), () => DeleteBeatsCommand.LeaveRests(At(1)), "2.6 r 3.6 0.6 |");
        AssertProven(Song("2.6 -.6 3.6 0.6 |"), () => DeleteBeatsCommand.LeaveRests(At(0, 1)), "r r 3.6 0.6 |");
    }

    [Fact]
    public void Length_OfATiedNote_UntiesItAndChangesItInOneStep()
    {
        AssertProven(Song("2.6 -.6 3.6 0.6 |"), () => new SetLengthCommand(At(1), Duration.Eighth), "2.6 -.6.8 r.8 3.6.4 0.6.4 |");
        AssertProven(Song("2.6 -.6 3.6 0.6 | 5.6.1 |"), () => new SetLengthCommand(At(0), Duration.Half), "2.6.2 -.6.4 3.6.4 | 0.6.4 5.6.2{d} | -.6.4 r.4 r.2 |");
    }

    [Fact]
    public void ARefusedPushInASecondTrackLeavesTheFirstAsItWas()
    {
        AssertRefused("\\title \"T\" . \\track \"Guitar\" :4 0.6 2.6 3.6 0.6 | \\track \"Bass\" :4 0.6 2.6 3.6 |",
            new SetLengthCommand([Beat(0, 0), new BeatPosition(1, 0, 0, 0, 0)], Duration.Half),
            "Bar 1 of Bass does not fill its bar exactly: use Fill with rests or fix that bar first.");
    }

    [Fact]
    public void RemoveTuplet_OfAShuffleTriplet_TakesOnlyAnEighthFromTheRest()
    {
        const string eighthFirst = "0.6.8{tu 3} 2.6.4{tu 3} r.2 3.6.4 |";
        const string quarterFirst = "0.6.4{tu 3} 2.6.8{tu 3} r.2 3.6.4 |";
        foreach (int cursor in new[] { 0, 1 })
        {
            AssertProven(Song(eighthFirst), () => new RemoveTupletCommand(At(cursor)), "0.6.8 2.6.4 r.4{d} 3.6.4 |");
            AssertProven(Song(quarterFirst), () => new RemoveTupletCommand(At(cursor)), "0.6.4 2.6.8 r.4{d} 3.6.4 |");
        }
    }

    [Fact]
    public void RemoveTuplet_OfTheSecondOfTwoShuffleTriplets_LeavesTheFirst()
    {
        const string song = "0.6.4{tu 3} 2.6.8{tu 3} 3.6.4{tu 3} 5.6.8{tu 3} r.4 r.4 |";
        AssertProven(Song(song), () => new RemoveTupletCommand(At(2)), "0.6.4{tu 3} 2.6.8{tu 3} 3.6.4 5.6.8 r.8 r.4 |");
    }

    [Theory]
    [InlineData(6, "r.4 r.2", "r.8 r.2")]
    [InlineData(10, "r.2", "r.4{d}")]
    [InlineData(12, "r.2", "r.4")]
    public void RemoveTuplet_OfALongGroupOfSixteenths_TakesTheWholeGroup(int notes, string restsBefore, string restsAfter)
    {
        string song = string.Join(" ", Enumerable.Repeat($"1.6.16{{tu {notes}}}", notes)) + $" {restsBefore} |";
        string expected = string.Join(" ", Enumerable.Repeat("1.6.16", notes)) + $" {restsAfter} |";
        int[] all = Enumerable.Range(0, notes).ToArray();

        foreach (var chosen in new[] { all, [0], [notes - 1] })
        {
            AssertProven(Song(song), () => new RemoveTupletCommand(At(chosen)), expected);
        }
    }

    [Fact]
    public void RemoveTuplet_OfDottedEighthSixteenthEighth_IsOneGroupFromEveryNote_AlsoTwiceInARow()
    {
        const string group = "0.6.8{d tu 3} 2.6.16{tu 3} 3.6.8{tu 3}";
        foreach (int cursor in new[] { 0, 1, 2 })
        {
            AssertProven(Song(group + " r.4 r.2 |"), () => new RemoveTupletCommand(At(cursor)), "0.6.8{d} 2.6.16 3.6.8 r.8 r.2 |");
        }

        AssertProven(Song($"{group} {group} r.2 |"), () => new RemoveTupletCommand(At(4)), group + " 0.6.8{d} 2.6.16 3.6.8 r.4{d} |");
    }

    [Theory]
    [InlineData("7.6.8{gr}")]
    [InlineData("7.6.8{gr tu 3}")]
    public void RemoveTuplet_PassesOverAGraceNoteInTheGroup(string grace)
    {
        string song = $"0.6.8{{tu 3}} {grace} 2.6.8{{tu 3}} 3.6.8{{tu 3}} r.4 r.2 |";
        foreach (int cursor in new[] { 0, 2, 3 })
        {
            AssertProven(Song(song), () => new RemoveTupletCommand(At(cursor)), "0.6.8 7.6.8{gr} 2.6.8 3.6.8 r.8 r.2 |");
        }
    }

    [Fact]
    public void Push_MovesAShuffleTripletOrASextupletOverTheBarLineWhole()
    {
        const string shuffles = "0.6 2.6 1.6.4{tu 3} 2.6.8{tu 3} 3.6.4{tu 3} 5.6.8{tu 3} |";
        AssertProven(Song(shuffles), () => new InsertBeatCommand(Beat(0, 0), Duration.Quarter), "r 0.6 2.6 1.6.4{tu 3} 2.6.8{tu 3} | 3.6.4{tu 3} 5.6.8{tu 3} r.2{d} |");

        string sextuplet = string.Join(" ", Enumerable.Repeat("1.6.16{tu 6}", 6));
        AssertProven(Song($"0.6 2.6 3.6 {sextuplet} |"), () => new InsertBeatCommand(Beat(0, 0), Duration.Eighth), $"r.8 0.6.4 2.6 3.6 r.8 | {sextuplet} r.2{{d}} |");
    }

    [Theory]
    // A grace note before the first joined note stays.
    [InlineData("0.6 3.6.8{gr} 2.6.4 4.6 5.6 |", new[] { 1, 2, 3 }, "0@0+960 g3 2@960+1920 5@2880+960")]
    [InlineData("3.6.8{gr} 0.6.4 2.6 4.6 5.6 |", new[] { 0, 1, 2 }, "g3 0@0+1920 4@1920+960 5@2880+960")]
    // One between two joined notes goes with the note it belonged to.
    [InlineData("0.6 3.6.8{gr} 2.6.4 4.6 5.6 |", new[] { 0, 1, 2 }, "0@0+1920 4@1920+960 5@2880+960")]
    public void Join_WithAGraceNote_AddsTheTimeOfTheRealNotesOnly(string bar, int[] beats, string expected)
    {
        var score = TestSongs.FromAlphaTex(Song(bar));

        var result = new JoinCommand(At(beats)).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(expected, Times(score));
        EditTestHelper.AssertUndoAndRedo(TestSongs.FromAlphaTex(Song(bar)), new JoinCommand(At(beats)));
    }

    [Fact]
    public void Join_WithNothingSelected_TakesTheNextRealNote_NotTheGraceNoteBetween()
    {
        var song = TestSongs.FromAlphaTex(Song("0.6 3.6.8{gr} 2.6.4 4.6 5.6 |"));
        var screen = new EditorScreen(new EditorSong(song, "", SongPlace.New, [], []));

        var result = new EditorToolbar(screen).Join();

        Assert.True(result.Success, result.Message);
        Assert.Equal("0@0+1920 4@1920+960 5@2880+960", Times(song));
    }

    private const string DupletBar = "\\title \"T\" . \\ts 6 8 :8 ";

    [Fact]
    public void Duplet_TakesItsTimeFromTheRestsBehindIt_AndIsRefusedWithoutThem()
    {
        const string withRests = DupletBar + "0.6 2.6 r r r r |";
        var score = TestSongs.FromAlphaTex(withRests);

        var result = new TupletCommand(At(0, 1), 2, 3).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("0@0+720 2@720+720 r@1440+480 r@1920+480 r@2400+480", Times(score));
        EditTestHelper.AssertUndoAndRedo(TestSongs.FromAlphaTex(withRests), new TupletCommand(At(0, 1), 2, 3));
        AssertRefused(DupletBar + "0.6 2.6 3.6 r r r |", new TupletCommand(At(0, 1), 2, 3), FullBarRefused);
    }

    [Fact]
    public void RemovingADuplet_PutsRestsBehindIt_SoEveryLaterStartStays()
    {
        const string bar = "0.6 {tu (2 3)} 2.6 {tu (2 3)} 3.6 4.6 5.6 |";
        var score = TestSongs.FromAlphaTex(DupletBar + bar);

        var result = new RemoveTupletCommand(At(0)).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("0@0+480 2@480+480 r@960+480 3@1440+480 4@1920+480 5@2400+480", Times(score));
        EditTestHelper.AssertUndoAndRedo(TestSongs.FromAlphaTex(DupletBar + bar), new RemoveTupletCommand(At(0)));
    }

    [Fact]
    public void ADuplet_TypedInTheOtherTupletWindow_IsOneUndoStep_AndIsSaved()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(DupletBar + "0.6 2.6 r r r r |"), "", SongPlace.New, [], []));
        var tool = EditorTools.Registry.ForId("other-tuplet")!;
        var beats = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        screen.Selection.SelectRange(beats[0], beats[1]);
        var values = ToolValues.Defaults(tool.Fields).With("ratio", "2:3");
        Assert.Equal("", values.Problem(tool.Fields));

        var result = tool.Run(screen, values);

        Assert.True(result.Success, result.Message);
        Assert.Equal(1, screen.History.UndoSteps);
        var reopened = TestSongs.RoundTrip(screen.Score).Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        Assert.Equal([(2d, 3d), (2d, 3d)], reopened.Take(2).Select(beat => (beat.TupletNumerator, beat.TupletDenominator)));
        Assert.True(GridTuplet.TryParse("2:3", out var grid));
        Assert.Equal(720, grid.ExactStepTicks(720));
        Assert.Equal(480, grid.PlaceTicksOf(720));
    }

    [Theory]
    [InlineData("14:8")]
    [InlineData("4:4")]
    [InlineData("4:6")]
    public void AnUnknownRatio_IsRefusedWithTheRangeAndTheDuplet(string text)
    {
        Assert.Equal("ScoreShaper makes tuplets from 3:2 to 13:8, and the duplet 2:3.", CustomTuplet.Fields.Single().Problem(text));
    }

    [Fact]
    public void ATripletOverTwelveThousandNotes_DoesNotSearchTheSelectionForEveryNote()
    {
        const int Bars = 2000;
        const int BeatsInBar = 6;
        string song = "\\title \"T\" . \\ts 6 8 :8 " + string.Concat(Enumerable.Repeat("3.6 3.6 3.6 3.6 3.6 3.6 | ", Bars));
        var score = TestSongs.FromAlphaTex(song);
        var positions = Enumerable.Range(0, Bars).SelectMany(bar => Enumerable.Range(0, BeatsInBar).Select(beat => Beat(bar, beat))).ToList();
        var watch = System.Diagnostics.Stopwatch.StartNew();

        var result = new TupletCommand(positions, 3, 2).Apply(score);

        watch.Stop();
        Assert.True(result.Success, result.Message);
        Assert.True(watch.Elapsed.TotalSeconds < 6, $"took {watch.Elapsed.TotalSeconds:0.0} s");
        // Two triplets and a rest behind each, in the first bar as in the last.
        Assert.All([0, Bars - 1], bar => Assert.Equal(8, score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats.Count));
    }

    /// <summary>Bar 1: two half notes; bars 2 and 3: the second one held on. Fret 3 is held over two bar lines.</summary>
    private const string HeldOverThreeBars = "\\title \"T\" . :2 5.6 3.6 | :1 -.6 | -.6 |";

    private static string FretsOfAllBars(Score score) => string.Join(" ", score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats)
        .SelectMany(beat => beat.Notes).Select(note => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{note.Fret}")));

    [Fact]
    public void Tie_OfANoteHeldOverThreeBars_GivesEveryPartTheFret_AndUndoAndRedoGiveTheSameSongs()
    {
        var score = TestSongs.FromAlphaTex(HeldOverThreeBars);
        Assert.Equal("5 3 3 3", FretsOfAllBars(score));
        var history = new EditHistory(score);

        Assert.True(history.Do(new TieCommand(At(1))).Success);
        Assert.Equal("5 5 5 5", FretsOfAllBars(score));
        var tied = EditTestHelper.SavedContent(score);
        Assert.True(history.Undo().Success);
        Assert.Equal("5 3 3 3", FretsOfAllBars(score));
        Assert.True(history.Redo().Success);
        Assert.Equal(tied, EditTestHelper.SavedContent(score));

        Assert.True(history.Do(new UntieCommand([Beat(2, 0)])).Success);
        var last = score.Tracks[0].Staves[0].Bars[2].Voices[0].Beats[0].Notes[0];
        Assert.False(last.IsTieDestination);
        Assert.Equal(score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0].RealValue, last.RealValue);
    }

    [Fact]
    public void Tie_BeforeAHeldNote_HandsTheHarmonicToEveryPart_AndUndoTakesItOffAgain()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :2 5.5{nh} 7.5 | :1 -.5 | -.5 |");
        var command = new TieCommand(At(1));
        var before = EditTestHelper.SavedContent(score);
        string Signs() => string.Join(",", score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).SelectMany(beat => beat.Notes).Select(note => note.HarmonicType));

        Assert.True(command.Apply(score).Success);

        Assert.Equal("Natural,Natural,Natural,Natural", Signs());
        command.Undo(score);
        Assert.Equal("Natural,None,None,None", Signs());
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    private const string DotsOnShortest = "A 1/64 note can have one dot, not two.";
    private const string UnwritableTime = "A 1/64 note with two dots leaves time that no rest can fill, so nothing was changed.";

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(8)]
    [InlineData(16)]
    [InlineData(32)]
    [InlineData(64)]
    public void EveryAllowedLengthAndDots_KeepsTheBarFull(int divisor)
    {
        for (int dots = 0; dots <= 2; dots++)
        {
            var score = TestSongs.FromAlphaTex(Song("3.6 r r r |"));

            var result = new SetLengthCommand(At(0), (Duration)divisor, dots).Apply(score);

            Assert.Equal(divisor != 64 || dots < 2, result.Success);
            Assert.Equal(3840.0, score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Sum(beat => beat.DisplayDuration));
        }
    }

    [Fact]
    public void TwoDotsOnASixtyFourth_AreRefusedByDot_ByHalve_AndByTheLength()
    {
        var score = TestSongs.FromAlphaTex(Song("3.6 r r r |"));
        Assert.True(new SetLengthCommand(At(0), Duration.SixtyFourth, 0).Apply(score).Success);
        AssertUnchanged(score, new DotCommand(At(0), 2), DotsOnShortest);

        var doubleDotted = TestSongs.FromAlphaTex(Song("3.6 r r r |"));
        Assert.True(new SetLengthCommand(At(0), Duration.ThirtySecond, 2).Apply(doubleDotted).Success);
        AssertUnchanged(doubleDotted, new ScaleLengthsCommand(At(0), false), DotsOnShortest);
        AssertUnchanged(doubleDotted, new SetLengthCommand(At(0), Duration.SixtyFourth), DotsOnShortest);
    }

    [Fact]
    public void ShortenByTenPercent_DoesNotPickTheSixtyFourthWithTwoDots()
    {
        var score = TestSongs.FromAlphaTex(Song("3.6 r r r |"));
        Assert.True(new SetLengthCommand(At(0), Duration.ThirtySecond, 0).Apply(score).Success);

        AssertUnchanged(score, new LengthByCommand(At(0), false, LengthByUnit.Percent, 10), "No selected note changes with this amount.");
    }

    [Fact]
    public void ASixtyFourthWithTwoDotsFromAFile_IsNotMadeAThirtySecond_WhenTheTimeCannotBeWritten()
    {
        var score = TestSongs.FromAlphaTex(Song("3.6 r r r |"));
        var bar = score.Tracks[0].Staves[0].Bars[0];
        bar.Voices[0].Beats[0].Duration = Duration.SixtyFourth;
        bar.Voices[0].Beats[0].Dots = 2;
        bar.Voices[0].Beats[1].Duration = Duration.Sixteenth;
        BarRules.Finish([bar]);

        AssertUnchanged(score, new SetLengthCommand(At(0), Duration.ThirtySecond, 0), UnwritableTime);
    }

    private static void AssertUnchanged(Score score, IEditCommand command, string sentence)
    {
        var before = EditTestHelper.SavedContent(score);

        var result = command.Apply(score);

        Assert.False(result.Success);
        Assert.Equal(sentence, result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Theory]
    [InlineData("0.6.8 3.6.8{gr} 2.6.8 4.6.8 r.2 r.8 |", 1, 0, 2, 3)]
    [InlineData("0.6.8 3.6.8{gr ob} 2.6.8 4.6.8 r.2 r.8 |", 1, 0, 1, 2, 3)]
    [InlineData("0.6.8 2.6.8 3.6.8{gr} 4.6.8 r.2 r.8 |", 2, 0, 1, 3)]
    [InlineData("0.6.8 2.6.8 3.6.8{gr ob} 4.6.8 r.2 r.8 |", 2, 0, 1, 2, 3)]
    [InlineData("0.6.4 3.6.8{gr} 2.6.4 4.6.4 r.4 |", 1, 0, 2, 3)]
    [InlineData("0.6.4 3.6.8{gr} 2.6.8 r.2 r.8 |", 1, 0, 2)]
    public void Triplet_WithAGraceNoteBetween_LeavesItOut_AndTakingItOffKeepsTheBar(string bar, int grace, params int[] selected)
    {
        var score = TestSongs.FromAlphaTex(Song(bar));
        var beats = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        var timed = Enumerable.Range(0, beats.Count).Where(index => index != grace && beats[index].Notes.Count > 0).ToArray();
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(Song(bar)), new TupletCommand(At(selected), 3, 2));

        var made = new TupletCommand(At(selected), 3, 2).Apply(score);

        Assert.True(made.Success, made.Message);
        var after = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        Assert.All(timed, index => Assert.Equal(3, after[index].TupletNumerator));
        Assert.True(after[grace].TupletNumerator <= 1);
        Assert.NotEqual(GraceType.None, after[grace].GraceType);
        foreach (int index in timed)
        {
            var copy = TestSongs.FromAlphaTex(Song(bar));
            Assert.True(new TupletCommand(At(selected), 3, 2).Apply(copy).Success);

            var removed = new RemoveTupletCommand(At(index)).Apply(copy);

            Assert.True(removed.Success, removed.Message);
            var plain = copy.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
            Assert.All(plain, beat => Assert.True(beat.TupletNumerator <= 1));
            Assert.NotEqual(GraceType.None, plain[grace].GraceType);
            Assert.Equal(3840.0, plain.Where(beat => beat.GraceType == GraceType.None).Sum(beat => beat.DisplayDuration));
        }
    }

    [Fact]
    public void Dot_ThatWouldPushATiedTupletOutOfTheBar_SaysToUntieAndNamesTheBar_NotInsertMode()
    {
        AssertRefused("\\title \"T\" . \\track \"G\" :2 3.6 :4 -.6{tu 3} 5.6{tu 3} 7.6{tu 3} |", new DotCommand(At(0), 1),
            "Bar 1 of G: the note is tied into a tuplet that no longer fits the bar. Untie it first (L).");
    }

    [Theory]
    [InlineData("r r 0.6 r |", new[] { 0, 1, 2 }, "r.2 0.6.2 |")]
    [InlineData("r r 0.6 2.6 | r.1 |", new[] { 0, 1, 2, 3 }, "r.2 0.6.2 | 2.6.2 r.2 |")]
    [InlineData("r.8 r.8 r.4 0.6 0.6 | r.1 |", new[] { 0, 1, 3 }, "r.2 0.6.2 | 0.6.4 r.4 r.2 |")]
    public void SetLength_DividesARunOfRests_WithRoomInTheBarAndWithAPush(string song, int[] beats, string expected)
    {
        AssertProven(Song(song), () => new SetLengthCommand(At(beats), Duration.Half), expected);
    }

    [Fact]
    public void Tuplet_TheRefusalOfElevenSaysAn()
    {
        AssertRefused(Song(FullBar), new TupletCommand(At(0, 1), 11, 8), "Select whole groups of 11 notes in a row with the same length for an 11 in 8 tuplet.");
    }
}
