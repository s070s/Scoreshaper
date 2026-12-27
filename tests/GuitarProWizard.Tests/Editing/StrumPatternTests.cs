using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

public class StrumPatternTests
{
    // A quarter-note chord of E2, B2 and E3, a single note, then a half-note rest.
    private const string Chord = "(0.6 2.5 2.4).4 3.6.4 r.2 |";

    private static List<SelectedItem> Items(params int[] beats) => [.. beats.Select(beat => new SelectedItem(Beat(0, beat), null))];

    private static StrumSettings Settings(StrumDirection direction, int speed = StrumSettings.MediumTicks, LetRingChoice ring = LetRingChoice.Leave) => new(direction, speed, ring);

    private static Beat BeatOf(Score score, int beat) => score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[beat];

    [Theory]
    [InlineData(StrumDirection.Down, BrushType.BrushDown)]
    [InlineData(StrumDirection.Up, BrushType.BrushUp)]
    public void Brush_IsSetOnTheChordWithItsSpeed_AndOtherBeatsAreLeft(StrumDirection direction, BrushType expected)
    {
        var score = TestSongs.FromAlphaTex(Song(Chord));

        var result = new StrumCommand(Items(0, 1, 2), Settings(direction, StrumSettings.SlowTicks)).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(expected, BeatOf(score, 0).BrushType);
        Assert.Equal(StrumSettings.SlowTicks, (int)BeatOf(score, 0).BrushDuration);
        Assert.Equal(BrushType.None, BeatOf(score, 1).BrushType);
        Assert.Equal(BrushType.None, BeatOf(score, 2).BrushType);
    }

    [Fact]
    public void Brush_StaysInAGuitarProSave_AndNoBrushTakesItOff()
    {
        var score = TestSongs.FromAlphaTex(Song(Chord));
        Assert.True(new StrumCommand(Items(0), Settings(StrumDirection.Up)).Apply(score).Success);

        var reopened = ScoreReader.Load(GuitarProWriter.ToBytes(score));
        Assert.Equal(BrushType.BrushUp, BeatOf(reopened, 0).BrushType);

        Assert.True(new StrumCommand(Items(0), Settings(StrumDirection.None)).Apply(score).Success);
        Assert.Equal(BrushType.None, BeatOf(score, 0).BrushType);
    }

    [Fact]
    public void LetRing_TurnsOnAndOff_OnEveryNoteOfTheBeat_AndASingleNoteTakesIt()
    {
        var score = TestSongs.FromAlphaTex(Song(Chord));

        Assert.True(new StrumCommand(Items(0, 1), Settings(StrumDirection.Keep, ring: LetRingChoice.On)).Apply(score).Success);
        Assert.All(BeatOf(score, 0).Notes, note => Assert.True(note.IsLetRing));
        Assert.True(BeatOf(score, 1).Notes[0].IsLetRing);
        Assert.Equal(BrushType.None, BeatOf(score, 0).BrushType);

        Assert.True(new StrumCommand(Items(0, 1), Settings(StrumDirection.Keep, ring: LetRingChoice.Off)).Apply(score).Success);
        Assert.All(BeatOf(score, 0).Notes, note => Assert.False(note.IsLetRing));
        Assert.False(BeatOf(score, 1).Notes[0].IsLetRing);
    }

    [Fact]
    public void Strum_IsRefusedWhenNothingChanges_AndUndoRestoresTheSongExactly()
    {
        AssertRefused(Song(Chord), new StrumCommand(Items(1, 2), Settings(StrumDirection.Down)), "Nothing changes: the selected beats have this strum already, or have no chord.");

        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(Song(Chord)), new StrumCommand(Items(0), Settings(StrumDirection.Down, ring: LetRingChoice.On)));
    }

    // A half-note chord of E2, B2 and E3 (8 slots of sixteenth notes), then two quarter notes.
    private const string HalfChord = "(0.6 2.5 2.4).2 3.6.4 5.6.4 |";
    private const string Chord16 = "(0.6 2.5 2.4)";

    private static StrumCommand Pattern(string rhythm, StrumDirection direction = StrumDirection.Keep) => new(Items(0), new StrumSettings(direction, StrumSettings.FastTicks, LetRingChoice.Leave, rhythm));

    [Fact]
    public void Rhythm_DDUUDU_FillsTheChordLengthWithTheRightBrushAndLengthPerStrum_NoteByNote()
    {
        string bars = $"{Chord16}.8 {Chord16}.16 {Chord16}.8 {Chord16}.16 {Chord16}.16 {Chord16}.16 3.6.4 5.6.4 |";
        AssertProven(Song(HalfChord), () => Pattern("D-DU-UDU"), bars);

        var score = TestSongs.FromAlphaTex(Song(HalfChord));
        Assert.True(Pattern("D-DU-UDU").Apply(score).Success);
        var brushes = Enumerable.Range(0, 6).Select(index => BeatOf(score, index).BrushType).ToList();
        Assert.Equal([BrushType.BrushDown, BrushType.BrushDown, BrushType.BrushUp, BrushType.BrushUp, BrushType.BrushDown, BrushType.BrushUp], brushes);
        Assert.All(Enumerable.Range(0, 6), index => Assert.Equal(StrumSettings.FastTicks, (int)BeatOf(score, index).BrushDuration));
        Assert.Equal(1920, Enumerable.Range(0, 6).Sum(index => (int)Math.Round(BeatOf(score, index).DisplayDuration)));
    }

    [Fact]
    public void Rhythm_AccentMarksTheStrumsNotes_LongStrumsAreTied_AndLetRingReachesEveryPiece()
    {
        var score = TestSongs.FromAlphaTex(Song(HalfChord));
        var settings = new StrumSettings(StrumDirection.Keep, StrumSettings.FastTicks, LetRingChoice.On, "D>----UDU");
        Assert.Equal("Strum rhythm: type D, U and - for a hold (up to 32 of them) starting with D or U, such as D-DU-UDU; a > after a letter accents it.", StrumRhythm.Problem("-D"));

        Assert.True(new StrumCommand(Items(0), settings).Apply(score).Success);

        // D> lasts five slots (1200 ticks): a quarter note tied to a sixteenth.
        Assert.Equal(960, (int)BeatOf(score, 0).DisplayDuration);
        Assert.Equal(240, (int)BeatOf(score, 1).DisplayDuration);
        Assert.All(BeatOf(score, 1).Notes, note => Assert.True(note.IsTieDestination));
        Assert.All(BeatOf(score, 0).Notes, note => Assert.Equal(AccentuationType.Normal, note.Accentuated));
        Assert.All(BeatOf(score, 1).Notes, note => Assert.Equal(AccentuationType.None, note.Accentuated));
        Assert.Equal(BrushType.None, BeatOf(score, 1).BrushType);
        Assert.All(Enumerable.Range(0, 5).SelectMany(index => BeatOf(score, index).Notes), note => Assert.True(note.IsLetRing));
    }

    [Fact]
    public void Rhythm_UndoAndRedoGiveTheSameSongAndNextNoteId()
    {
        EditTestHelper.AssertRedoRepeatsApply(TestSongs.FromAlphaTex(Song(HalfChord)), Pattern("D-DU-UDU"));
    }

    [Fact]
    public void Rhythm_SkipsABeatWhoseLengthDoesNotDivide_AndUndoRestoresTheSongExactly()
    {
        // A quarter note cannot be cut into the three slots of D-U.
        AssertRefused(Song("(0.6 2.5 2.4).4 3.6.4 5.6.4 3.6.4 |"), Pattern("D-U"),
            "Skipped 1 beat whose length does not divide that way: bar 1, beat 1. Choose another grid or number of pieces, or a note whose length divides by it.");

        var score = TestSongs.FromAlphaTex(Song(HalfChord));
        var history = new EditHistory(score);
        var before = EditTestHelper.SavedContent(score);
        Assert.True(history.Do(Pattern("D-DU-UDU")).Success);
        history.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    private static StrumCommand Ordered(string order, StrumDirection direction, string rhythm = "") =>
        new(Items(0), new StrumSettings(direction, StrumSettings.MediumTicks, LetRingChoice.Leave, rhythm, order));

    /// <summary>The MIDI timing offsets of the chord's notes, from the lowest note (E2) up.</summary>
    private static List<int> Offsets(Beat beat) => [.. beat.Notes.OrderBy(note => note.RealValue).Select(note => NotePerformances.Get(note)?.OffsetTicks ?? 0)];

    [Theory]
    [InlineData("6 5 4 3 2 1", StrumDirection.Down, new[] { 0, 60, 120 })]
    [InlineData("1 2 3 4 5 6", StrumDirection.Down, new[] { 120, 60, 0 })]
    [InlineData("4 6 5", StrumDirection.Down, new[] { 60, 120, 0 })]
    [InlineData("4 6 5", StrumDirection.Up, new[] { 60, 0, 120 })]
    [InlineData("5", StrumDirection.Down, new[] { 60, 0, 120 })]
    public void StringOrder_SetsWhichStringSoundsFirst_AnUpstrokePlaysItBackwards_AndUnlistedStringsFollowLowToHigh(string order, StrumDirection direction, int[] expectedOffsets)
    {
        var score = TestSongs.FromAlphaTex(Song(HalfChord));

        Assert.True(Ordered(order, direction).Apply(score).Success);

        Assert.Equal(expectedOffsets, Offsets(BeatOf(score, 0)));
        Assert.Equal(BrushType.None, BeatOf(score, 0).BrushType);
    }

    [Theory]
    [InlineData(StrumDirection.None, BrushType.None)]
    [InlineData(StrumDirection.Down, BrushType.BrushDown)]
    public void AStrumWithoutAStringOrder_TakesTheOldStringOrderOffAgain_SoTheBrushAloneDecidesTheStrum(StrumDirection direction, BrushType brush)
    {
        var score = TestSongs.FromAlphaTex(Song(HalfChord));
        Assert.True(Ordered("6 5 4", StrumDirection.Down).Apply(score).Success);
        Assert.Equal([0, 60, 120], Offsets(BeatOf(score, 0)));

        var result = Ordered("", direction).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal([0, 0, 0], Offsets(BeatOf(score, 0)));
        Assert.Equal(brush, BeatOf(score, 0).BrushType);
        Assert.All(BeatOf(score, 0).Notes, note => Assert.False(NotePerformances.Has(note)));
    }

    [Fact]
    public void KeepBrush_LeavesAnEarlierStringOrderAlone()
    {
        var score = TestSongs.FromAlphaTex(Song(HalfChord));
        Assert.True(Ordered("6 5 4", StrumDirection.Down).Apply(score).Success);

        new StrumCommand(Items(0), new StrumSettings(StrumDirection.Keep, StrumSettings.MediumTicks, LetRingChoice.On)).Apply(score);

        Assert.Equal([0, 60, 120], Offsets(BeatOf(score, 0)));
    }

    [Fact]
    public void StringOrder_WorksInARhythm_IsCheckedInItsText_AndUndoRestoresTheOffsetsExactly()
    {
        var score = TestSongs.FromAlphaTex(Song(HalfChord));
        var history = new EditHistory(score);
        var before = EditTestHelper.SavedContent(score);

        Assert.True(history.Do(Ordered("6 5 4", StrumDirection.Keep, "DU--")).Success);
        Assert.Equal([0, 60, 120], Offsets(BeatOf(score, 0)));
        Assert.Equal([120, 60, 0], Offsets(BeatOf(score, 1)));
        Assert.Equal("", StrumRhythm.OrderProblem(""));
        Assert.Equal("String order: type string numbers from 1 to 12, such as 6 5 4 3 2 1 (1 is the highest string).", StrumRhythm.OrderProblem("6 x"));

        history.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    private static void Swung(Score score, int beat) => Assert.True(new SwingCommand(Items(beat), SwingUnit.Eighth, 66).Apply(score).Success);

    [Theory]
    [InlineData(StrumDirection.Down, new[] { 0, 0, 240, 480 })]
    [InlineData(StrumDirection.Up, new[] { 0, 480, 240, 0 })]
    public void StringOrder_SpreadsTheStruckNotesOnly_AndAHeldNoteGetsNoDelay(StrumDirection direction, int[] expected)
    {
        var score = TestSongs.FromAlphaTex(Song("0.6.4 (-.6 2.5 2.4 1.3).4 r.2 |"));
        var command = new StrumCommand(Items(1), new StrumSettings(direction, StrumSettings.VerySlowTicks, LetRingChoice.Leave, "", "6 5 4 3 2 1"));
        var before = EditTestHelper.SavedContent(score);

        Assert.True(command.Apply(score).Success);

        Assert.Equal(expected, Offsets(BeatOf(score, 1)));
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void StringOrder_WithOneStruckNote_GivesItNoSpread()
    {
        var score = TestSongs.FromAlphaTex(Song("0.6.4 (-.6 2.5).4 r.2 |"));
        var command = new StrumCommand(Items(1), new StrumSettings(StrumDirection.Down, StrumSettings.VerySlowTicks, LetRingChoice.On, "", "6 5"));
        var before = EditTestHelper.SavedContent(score);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal([0, 0], Offsets(BeatOf(score, 1)));
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void APlainStrum_KeepsTheSwingOfTheStruckNotes_WithAHeldBass()
    {
        var score = TestSongs.FromAlphaTex(Song("0.6.8 (-.6 2.5 2.4).8 r.4 r.2 |"));
        Swung(score, 1);
        Assert.Equal([0, 153, 153], Offsets(BeatOf(score, 1)));
        var before = EditTestHelper.SavedContent(score);
        var command = new StrumCommand(Items(1), Settings(StrumDirection.Down));

        Assert.True(command.Apply(score).Success);

        Assert.Equal([0, 153, 153], Offsets(BeatOf(score, 1)));
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void AStrumRhythm_GivesTheSwingToThePiecesOnOffBeatsOnly()
    {
        var score = TestSongs.FromAlphaTex(Song("3.6.8 (0.6 2.5 2.4).4{d} r.2 |"));
        Swung(score, 1);
        var before = EditTestHelper.SavedContent(score);
        var command = new StrumCommand(Items(1), new StrumSettings(StrumDirection.Keep, StrumSettings.FastTicks, LetRingChoice.Leave, "DDD"));

        Assert.True(command.Apply(score).Success);

        Assert.Equal([153, 153, 153], Offsets(BeatOf(score, 1)));
        Assert.Equal([0, 0, 0], Offsets(BeatOf(score, 2)));
        // The third strum stands on an off-beat of the swung bar again.
        Assert.Equal([153, 153, 153], Offsets(BeatOf(score, 3)));
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void AStrum_OfASwungChordAfterAGraceNote_InTwoVoices_IsUndoneExactly()
    {
        var score = TestSongs.FromAlphaTex(Song("3.6.8{gr} 3.6.8 (0.6 2.5).8 r.4 r.2 | 7.5.1 | \\voice 5.4.2 r.2 | 7.5.1 |"));
        Assert.NotEmpty(score.Tracks[0].Staves[0].Bars[0].Voices[1].Beats[0].Notes);
        Swung(score, 2);

        EditTestHelper.AssertUndoRestoresBytes(score, new StrumCommand(Items(2), Settings(StrumDirection.Down)));
        Assert.Equal([153, 153], Offsets(BeatOf(score, 2)));
    }
}
