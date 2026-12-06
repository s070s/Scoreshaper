using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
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
    public void SetLength_LongerFitsOnlyWhenTheBarHasRoom()
    {
        AssertProven(Song("0.6 2.6 |"), () => new SetLengthCommand(At(1), Duration.Half), "0.6.4 2.6.2 |");
        AssertRefused(Song(FullBar), new SetLengthCommand(At(0), Duration.Half), FullBarRefused);
    }

    [Fact]
    public void SetLength_SeveralBeatsAtOnce()
    {
        AssertProven(Song(FullBar), () => new SetLengthCommand(At(0, 2), Duration.Sixteenth), "0.6.16 r.8{d} 2.6.4 3.6.16 r.8{d} 0.6.4 |");
    }

    [Fact]
    public void SetLength_OutsideWholeTo64thOrOnANoBeatIsRefused()
    {
        AssertRefused(Song(FullBar), new SetLengthCommand(At(0), Duration.OneHundredTwentyEighth), "A length goes from a whole note to a 64th note.");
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
    public void Dot_OnAFullBarOrMoreThanTwoIsRefused()
    {
        AssertRefused(Song(FullBar), new DotCommand(At(0), 1), FullBarRefused);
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
        AssertRefused(Song(FullBar), new ScaleLengthsCommand(At(0), true), FullBarRefused);
        AssertRefused(Song("0.6.1 |"), new ScaleLengthsCommand(At(0), true), "This note is already a whole note, the longest length.");
        AssertRefused(Song("0.6.64 r.64 |"), new ScaleLengthsCommand(At(0), false), "This note is already a 64th note, the shortest length.");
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

    [Fact]
    public void ARefusedChangeInASecondBarLeavesTheFirstAsItWas()
    {
        AssertRefused(Song("0.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 |"),
            new SetLengthCommand([Beat(0, 0), Beat(1, 0)], Duration.Half), FullBarRefused);
    }
}
