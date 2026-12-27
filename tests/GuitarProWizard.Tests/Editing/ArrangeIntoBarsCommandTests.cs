using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Validation;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

public class ArrangeIntoBarsCommandTests
{
    private const int ThreeQuarters = 3;

    /// <summary>A song of 4/4 bars whose bars are then given another time signature by hand, so the music is in the wrong bars.</summary>
    private static Score Open(string song, int numerator, int trackCount = 1)
    {
        var score = TestSongs.FromAlphaTex(song);
        Assert.Equal(trackCount, score.Tracks.Count);
        score.MasterBars.ToList().ForEach(masterBar => masterBar.TimeSignatureNumerator = numerator);
        return score;
    }

    private static ArrangeIntoBarsCommand Arrange(int firstBar, int lastBar, int trackCount = 1) =>
        new([.. Enumerable.Range(0, trackCount).SelectMany(track => Enumerable.Range(firstBar, lastBar - firstBar + 1).Select(bar => new SelectedItem(new BeatPosition(track, 0, bar, 0, 0), null)))]);

    /// <summary>One list per bar of track 0: "fret/duration" per beat, "r/duration" for a rest, a "~" before a note that is tied to the one before.</summary>
    private static List<List<string>> Bars(Score score, int track = 0) =>
        [.. score.Tracks[track].Staves[0].Bars.Select(bar => bar.Voices[0].Beats.Select(beat =>
            beat.Notes.Count == 0 ? $"r/{(int)beat.Duration}" : $"{(beat.Notes[0].IsTieDestination ? "~" : "")}{(int)beat.Notes[0].Fret}/{(int)beat.Duration}").ToList())];

    private static void AssertEveryBarIsFull(Score score) => Assert.Empty(BarRules.FindLengthProblems(score));

    private const string TwoBars = Header + "\\track \"A\" :4 1.6 2.6 3.6 4.6 | 5.6 6.6 7.6 8.6 |";
    private const string Header = "\\title \"T\" . ";

    [Fact]
    public void NotesAreLaidIntoTheNewBars_InOrder_BarsAreAddedForTheLongerMusic_AndEveryBarTotalIsRight()
    {
        var score = Open(TwoBars, ThreeQuarters);

        Assert.True(Arrange(0, 1).Apply(score).Success);

        Assert.Equal([["1/4", "2/4", "3/4"], ["4/4", "5/4", "6/4"], ["7/4", "8/4", "r/4"]], Bars(score));
        Assert.Equal(3, score.MasterBars.Count);
        Assert.Equal(3, score.MasterBars[2].TimeSignatureNumerator);
        AssertEveryBarIsFull(score);
    }

    [Fact]
    public void RepeatsTemposKeysAndSectionsGoWithTheirMusic_AndUndoPutsThemBack()
    {
        var score = TestSongs.FromAlphaTex(TwoBars + " 1.6 2.6 3.6 4.6 |");
        score.MasterBars[1].IsRepeatStart = true;
        score.MasterBars[1].RepeatCount = 2;
        score.RebuildRepeatGroups();
        Assert.True(new TempoCommand(2, 90).Apply(score).Success);
        Assert.True(new KeySignatureCommand(2, new GuitarProWizard.Core.Pitch.MusicalKey(2, 2)).Apply(score).Success);
        Assert.True(new SetSectionCommand(2, new SectionMarker("B", "Chorus")).Apply(score).Success);
        score.MasterBars.ToList().ForEach(masterBar => masterBar.TimeSignatureNumerator = 2);
        var before = EditTestHelper.SavedContent(score);
        var command = Arrange(0, 2);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal([2], score.MasterBars.Where(masterBar => masterBar.IsRepeatStart).Select(masterBar => (int)masterBar.Index));
        Assert.Equal([3], score.MasterBars.Where(masterBar => masterBar.RepeatCount > 0).Select(masterBar => (int)masterBar.Index));
        Assert.Equal(90, score.MasterBars[4].TempoAutomations.Single().Value);
        Assert.Empty(score.MasterBars[2].TempoAutomations);
        Assert.Equal([0, 0, 0, 0, 2, 2], score.MasterBars.Select(masterBar => (int)masterBar.KeySignature));
        Assert.Equal("B", SectionMarker.Of(score.MasterBars[4]).Letter);
        Assert.True(SectionMarker.Of(score.MasterBars[2]).IsEmpty);
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void ANoteOverANewBarLineIsCutAndTied_WithItsPitchAndMidiValuesOnBothPieces()
    {
        var score = Open(Header + "\\track \"A\" :2 1.6 2.6 | 3.6 4.6 |", ThreeQuarters);
        var crossing = ScoreFacts.AllNotes(score).Single(note => note.Fret == 2);
        NotePerformances.Set(crossing, new NotePerformance(Velocity: 90));

        Assert.True(Arrange(0, 1).Apply(score).Success);

        Assert.Equal([["1/2", "2/4"], ["~2/4", "3/2"], ["4/2", "r/4"]], Bars(score));
        var pieces = ScoreFacts.AllNotes(score).Where(note => note.Fret == 2).ToList();
        Assert.Equal(2, pieces.Count);
        Assert.Equal(pieces[0].RealValue, pieces[1].RealValue);
        Assert.All(pieces, note => Assert.Equal(90, NotePerformances.Get(note)!.Velocity));
        AssertEveryBarIsFull(score);
    }

    [Fact]
    public void LongerBarsPullTheMusicTogether_AndTheBarsAtTheEndAreLeftAsRests()
    {
        var score = Open(TwoBars, 8);

        Assert.True(Arrange(0, 1).Apply(score).Success);

        Assert.Equal(["1/4", "2/4", "3/4", "4/4", "5/4", "6/4", "7/4", "8/4"], Bars(score)[0]);
        Assert.All(Bars(score)[1], beat => Assert.StartsWith("r/", beat));
        Assert.Equal(2, score.MasterBars.Count);
        AssertEveryBarIsFull(score);
    }

    [Fact]
    public void EveryTrackOfTheSelectionIsArrangedAndTheAddedBarsAreInEveryTrack()
    {
        const string song = Header + "\\track \"A\" :4 1.6 2.6 3.6 4.6 | 5.6 6.6 7.6 8.6 | \\track \"B\" :4 1.6 1.6 1.6 1.6 | 2.6 2.6 2.6 2.6 |";
        var score = Open(song, ThreeQuarters, 2);

        Assert.True(Arrange(0, 1, 2).Apply(score).Success);

        Assert.Equal([["1/4", "2/4", "3/4"], ["4/4", "5/4", "6/4"], ["7/4", "8/4", "r/4"]], Bars(score));
        Assert.Equal([["1/4", "1/4", "1/4"], ["1/4", "2/4", "2/4"], ["2/4", "2/4", "r/4"]], Bars(score, 1));
        Assert.Equal(3, score.Tracks[1].Staves[0].Bars.Count);
        AssertEveryBarIsFull(score);
    }

    [Fact]
    public void UndoPutsTheMusicBackAndTakesTheAddedBarsOut_AndASongThatSavesStillOpens()
    {
        EditTestHelper.AssertUndoRestoresBytes(Open(TwoBars, ThreeQuarters), Arrange(0, 1));
        EditTestHelper.AssertSavesAsMidi(Open(TwoBars, ThreeQuarters), Arrange(0, 1));

        var score = Open(TwoBars, ThreeQuarters);
        var command = Arrange(0, 1);
        Assert.True(command.Apply(score).Success);
        var content = new ExpectedContent(score.MasterBars.Count, score.Tracks.Count, ScoreFacts.CountNotes(score));
        Assert.Equal("", OutputValidator.CheckGuitarPro(GuitarProWriter.ToBytes(score), content, out _));
        command.Undo(score);
        Assert.Equal(2, score.MasterBars.Count);
    }

    [Fact]
    public void ATripletInsideABarMovesWhole()
    {
        var score = Open(Header + "\\track \"A\" :8 1.6 {tu 3} 2.6 {tu 3} 3.6 {tu 3} r.4 r.2 | 4.6.1 |", ThreeQuarters);

        var result = Arrange(0, 1).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(["1/8", "2/8", "3/8"], Bars(score)[0].Take(3));
        AssertEveryBarIsFull(score);
    }

    [Fact]
    public void ATripletOverANewBarLineRefusesTheWholeChange_AndTheBarsAddedBeforeAreTakenOutAgain()
    {
        var score = Open(Header + "\\track \"A\" :4 1.6 2.6 3.6 {tu 3} 4.6 {tu 3} 5.6 {tu 3} | 4.6.1 |", ThreeQuarters);
        var before = EditTestHelper.SavedContent(score);

        var result = Arrange(0, 1).Apply(score);

        Assert.False(result.Success);
        Assert.Equal("A tuplet in bar 1 of A would be cut by a new bar line, so nothing was changed: move or delete it first.", result.Message);
        Assert.Equal(2, score.MasterBars.Count);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        AssertRefused(TwoBars, new ArrangeIntoBarsCommand([]), "Select notes or rests first.");
    }

    [Fact]
    public void ASlideThatANewBarLineParts_IsTakenOffAndCounted()
    {
        var score = Open(Header + "\\track \"A\" :4 1.5 1.5 3.6{ss} 2.5 | 5.6 r r r |", ThreeQuarters);
        var before = EditTestHelper.SavedContent(score);
        var command = Arrange(0, 1);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Contains("Dropped 1 slide or hammer-on that lost its next note.", result.Message, StringComparison.Ordinal);
        Assert.Equal(SlideOutType.None, score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[2].Notes[0].SlideOutType);
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }
}
