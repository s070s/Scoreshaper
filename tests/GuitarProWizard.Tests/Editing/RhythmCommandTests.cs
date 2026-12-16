using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Validation;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

public class RhythmCommandTests
{
    private const string FullBar = "0.6 2.6 3.6 0.6 |";
    private const string FullBarRefused = "Bar 1 is full: shorten a note first.";

    private static List<BeatPosition> At(params int[] beats) => beats.Select(beat => Beat(0, beat)).ToList();

    [Fact]
    public void SetLength_ShorterFillsTheBarWithRests()
    {
        AssertProven(Song(FullBar), () => new SetLengthCommand(At(0), Duration.Eighth), "0.6.8 r.8 2.6.4 3.6.4 0.6.4 |");
    }

    [Fact]
    public void SetLength_LongerFitsWhenTheBarHasRoom_ElsePushesTheMusicOn()
    {
        AssertProven(Song("0.6 2.6 |"), () => new SetLengthCommand(At(1), Duration.Half), "0.6.4 2.6.2 |");
        AssertProven(Song(FullBar), () => new SetLengthCommand(At(0), Duration.Half), "0.6.2 2.6.4 3.6.4 | 0.6.4 r.2{d} |");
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
        AssertTimed(Song("0.6 r.2 3.6.4 |"), () => new SetLengthCommand(At(0), Duration.Half), "0.6.2 r.4 3.6.4 |");
        AssertTimed(Song("0.6.8 r.8 r.4 3.6.2 |"), () => new DotCommand(At(0), 1), "0.6.8{d} r.16 r.4 3.6.2 |");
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
        AssertProven(Song("0.6.8 2.6.8 |"), () => new DotCommand(At(0), 2), "0.6.8 2.6.8 |");
        AssertProven(Song("0.6.4{d} 2.6.8 3.6.4 0.6.4 |"), () => new DotCommand(At(0), 0), "0.6.4 r.8 2.6.8 3.6.4 0.6.4 |");

        var score = TestSongs.FromAlphaTex(Song("0.6.8 2.6.8 |"));
        Assert.True(new DotCommand(At(0), 2).Apply(score).Success);
        Assert.Equal(2, score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Dots);
    }

    [Fact]
    public void Dot_OnAFullBarPushesAndTiesOverTheBarLine_AndMoreThanTwoIsRefused()
    {
        AssertProven(Song(FullBar), () => new DotCommand(At(0), 1), "0.6.4{d} 2.6.4 3.6.4 0.6.8 | -.6.8 r.2{d} r.8 |");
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
        AssertProven(Song(FullBar), () => new ScaleLengthsCommand(At(0), true), "0.6.2 2.6.4 3.6.4 | 0.6.4 r.2{d} |");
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

    /// <summary>The edited song, saved and reopened, must have the beat times, tuplets and ties of the expected song.</summary>
    private static void AssertTimed(string song, Func<IEditCommand> command, string expectedBars)
    {
        var score = TestSongs.FromAlphaTex(song);
        Assert.True(command().Apply(score).Success);
        var expected = TestSongs.FromAlphaTex(Song(expectedBars));
        var content = new ExpectedContent(expected.MasterBars.Count, expected.Tracks.Count, ScoreFacts.CountNotes(expected));
        Assert.Equal("", OutputValidator.CheckGuitarPro(GuitarProWriter.ToBytes(score), content, out var reopened));
        Assert.Equal(BeatFacts(expected), BeatFacts(reopened!));
    }

    private static List<(int Bar, double Start, double Length, double Numerator, double Denominator, int TiedNotes)> BeatFacts(Score score) =>
        score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).Select(beat =>
            ((int)beat.Voice.Bar.Index, beat.AbsolutePlaybackStart, beat.PlaybackDuration, beat.TupletNumerator, beat.TupletDenominator,
                beat.Notes.Count(note => note.IsTieDestination))).ToList();

    [Fact]
    public void Tie_TiesANoteToTheNoteBeforeAlsoAcrossABarline()
    {
        const string inBar = "2.6 2.6 3.6 0.6 |";
        AssertProven(Song(inBar), () => new TieCommand(At(1)), "2.6 -.6 3.6 0.6 |");
        AssertTimed(Song(inBar), () => new TieCommand(At(1)), "2.6 -.6 3.6 0.6 |");

        const string twoBars = "0.6 2.6 3.6 5.6 | 5.6 2.6 3.6 0.6 |";
        AssertProven(Song(twoBars), () => new TieCommand([Beat(1, 0)]), "0.6 2.6 3.6 5.6 | -.6 2.6 3.6 0.6 |");
        AssertTimed(Song(twoBars), () => new TieCommand([Beat(1, 0)]), "0.6 2.6 3.6 5.6 | -.6 2.6 3.6 0.6 |");
    }

    [Fact]
    public void Tie_ARestTakesOverTheWholeChordBefore()
    {
        const string song = "(0.6 3.5) r 3.6 0.6 |";
        AssertProven(Song(song), () => new TieCommand(At(1)), "(0.6 3.5) (-.6 -.5) 3.6 0.6 |");
        AssertTimed(Song(song), () => new TieCommand(At(1)), "(0.6 3.5) (-.6 -.5) 3.6 0.6 |");
    }

    [Fact]
    public void Tie_TakesTheStringAndFretOfTheNoteBefore_NoteByNote()
    {
        // The fret differs: the tied note gets the fret (and so the pitch) of the note before.
        AssertProven(Song(FullBar), () => new TieCommand(At(1)), "0.6 -.6 3.6 0.6 |");
        AssertProven(Song("2.6 2.6 3.6 0.6 |"), () => new TieCommand(At(1, 2)), "2.6 -.6 -.6 0.6 |");
        AssertTimed(Song(FullBar), () => new TieCommand(At(1)), "0.6 -.6 3.6 0.6 |");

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
        AssertTimed(Song(song), () => new TupletCommand(At(0, 1, 2), 3, 2), expected);
        AssertProven(Song("0.6.8 2.6.8 3.6.8 0.6.8 0.6.8 0.6.8 0.6.4 |"), () => new TupletCommand(At(0, 1, 2, 3, 4, 5), 3, 2),
            "0.6.8 {tu 3} 2.6.8 {tu 3} 3.6.8 {tu 3} r.8 0.6.8 {tu 3} 0.6.8 {tu 3} 0.6.8 {tu 3} r.8 0.6.4 |");
    }

    [Fact]
    public void Tuplet_FiveInTheTimeOfFourSavesWithItsTiming()
    {
        const string song = "0.6.16 2.6.16 3.6.16 5.6.16 0.6.16 0.6.16 0.6.16 0.6.16 0.6.4 0.6.4 |";
        const string expected = "0.6.16 {tu 5} 2.6.16 {tu 5} 3.6.16 {tu 5} 5.6.16 {tu 5} 0.6.16 {tu 5} r.16 0.6.16 0.6.16 0.6.16 0.6.4 0.6.4 |";
        AssertProven(Song(song), () => new TupletCommand(At(0, 1, 2, 3, 4), 5, 4), expected);
        AssertTimed(Song(song), () => new TupletCommand(At(0, 1, 2, 3, 4), 5, 4), expected);
    }

    [Fact]
    public void Tuplet_PartGroupsOtherRatiosAndFullBarsAreRefused()
    {
        string wholeGroups = "Select whole groups of 3 notes in a row with the same length for a 3 in 2 tuplet.";
        AssertRefused(Song(FullBar), new TupletCommand(At(0, 1), 3, 2), wholeGroups);
        AssertRefused(Song(FullBar), new TupletCommand(At(0, 1, 3), 3, 2), wholeGroups);
        AssertRefused(Song("0.6.8 2.6.4 3.6.8 0.6.4 0.6.4 |"), new TupletCommand(At(0, 1, 2), 3, 2), wholeGroups);
        AssertRefused(Song(FullBar), new TupletCommand(At(0, 1, 2), 14, 8), "A Guitar Pro file keeps ratios from 3:2 to 13:8: 3 to 13 notes in the time of 2 to 8.");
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
        AssertProven(Song(FullBar), () => DeleteBeatsCommand.CloseGap(At(1)), "0.6 3.6 0.6 r |");
        AssertProven(Song(FullBar), () => DeleteBeatsCommand.CloseGap(At(0, 1)), "3.6 0.6 r r |");
        AssertProven(Song("0.6.8 2.6.8 3.6.4 0.6.4 0.6.4 |"), () => DeleteBeatsCommand.CloseGap(At(0)), "2.6.8 3.6.4 0.6.4 0.6.4 r.8 |");
    }

    [Fact]
    public void Delete_ANoteInATupletTurnsIntoARestButTheTimeStaysInThatGroup()
    {
        AssertProven(Song(Triplet), () => DeleteBeatsCommand.LeaveRests(At(1)), "0.6.8 {tu 3} r.8 {tu 3} 3.6.8 {tu 3} 0.6.2 0.6.4 |");
        AssertRefused(Song(Triplet), DeleteBeatsCommand.CloseGap(At(1)), "This beat is part of a tuplet, so its length cannot be changed here.");
    }

    [Fact]
    public void Delete_ATiedNoteUntiesTheNoteThatStays_AndBothTogetherGo()
    {
        AssertProven(Song("2.6 -.6 3.6 0.6 |"), () => DeleteBeatsCommand.LeaveRests(At(0)), "r 2.6 3.6 0.6 |");
        AssertProven(Song("2.6 -.6 3.6 0.6 |"), () => DeleteBeatsCommand.LeaveRests(At(1)), "2.6 r 3.6 0.6 |");
        AssertProven(Song("2.6 -.6 3.6 0.6 |"), () => DeleteBeatsCommand.LeaveRests(At(0, 1)), "r r 3.6 0.6 |");
        AssertProven(Song("2.6 -.6 3.6 0.6 |"), () => DeleteBeatsCommand.CloseGap(At(0)), "2.6 3.6 0.6 r |");
    }

    [Fact]
    public void Length_OfATiedNote_UntiesItAndChangesItInOneStep()
    {
        AssertProven(Song("2.6 -.6 3.6 0.6 |"), () => new SetLengthCommand(At(1), Duration.Eighth), "2.6 2.6.8 r.8 3.6.4 0.6.4 |");
        AssertProven(Song("2.6 -.6 3.6 0.6 | 5.6.1 |"), () => new SetLengthCommand(At(0), Duration.Half), "2.6.2 2.6.4 3.6.4 | 0.6.4 5.6.2{d} | -.6.4 r.2{d} |");
    }

    [Fact]
    public void ARefusedPushInASecondTrackLeavesTheFirstAsItWas()
    {
        AssertRefused("\\title \"T\" . \\track \"Guitar\" :4 0.6 2.6 3.6 0.6 | \\track \"Bass\" :4 0.6 2.6 3.6 |",
            new SetLengthCommand([Beat(0, 0), new BeatPosition(1, 0, 0, 0, 0)], Duration.Half),
            "Bar 1 of Bass does not fill its bar exactly: use Fill with rests or fix that bar first.");
    }
}
