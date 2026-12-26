using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Music;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;

namespace GuitarProWizard.Tests.Editing;

public class SwingCommandTests
{
    private const string Eighths = "\\title \"T\" . \\track \"A\" :8 0.6 2.6 3.6 5.6 0.6 2.6 3.6 5.6 |";
    private const string Sixteenths = "\\title \"T\" . \\track \"A\" :16 0.6 2.6 3.6 5.6 0.6 2.6 3.6 5.6 0.6 2.6 3.6 5.6 0.6 2.6 3.6 5.6 |";

    private static List<SelectedItem> Beats(int count) => [.. Enumerable.Range(0, count).Select(beat => new SelectedItem(NoteCommandTests.Beat(0, beat), null))];

    private static SwingCommand Swing(SwingUnit unit, int amount, int count = 8) => new(Beats(count), unit, amount);

    private static int[] Offsets(Score score) => [.. ScoreFacts.AllNotes(score).Select(note => NotePerformances.Get(note)?.OffsetTicks ?? 0)];

    private static string SaveAs(Score score, string path, out string warning) =>
        new SongSaver(file => { File.Delete(file); return ""; }, _ => true, null, false).Save(score, path, null, out warning);

    [Theory]
    [InlineData(50, 0)]
    [InlineData(60, 96)]
    [InlineData(75, 240)]
    public void Swing_OnlyTheOffBeatEighthsGetTheDelay_50PercentChangesNothing(int amount, int delay)
    {
        var score = TestSongs.FromAlphaTex(Eighths);

        var result = Swing(SwingUnit.Eighth, amount).Apply(score);

        Assert.Equal(delay > 0, result.Success);
        Assert.Equal([0, delay, 0, delay, 0, delay, 0, delay], Offsets(score));
    }

    [Fact]
    public void Swing_ASecondSwingReplacesTheEarlierOne_AndFiftyTakesItAway()
    {
        var score = TestSongs.FromAlphaTex(Eighths);
        Assert.True(Swing(SwingUnit.Eighth, 60).Apply(score).Success);

        Assert.True(Swing(SwingUnit.Eighth, 66).Apply(score).Success);
        Assert.Equal([0, 153, 0, 153, 0, 153, 0, 153], Offsets(score));

        Assert.True(Swing(SwingUnit.Eighth, 50).Apply(score).Success);
        Assert.Equal([0, 0, 0, 0, 0, 0, 0, 0], Offsets(score));
    }

    [Fact]
    public void Swing_ASecondSwingOfTheOtherUnitKeepsTheEarlierDelay()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"A\" 0.6.8 2.6.8 3.6.16 5.6.16 0.6.16 2.6.16 3.6.2 |");
        Assert.True(Swing(SwingUnit.Eighth, 60, 7).Apply(score).Success);

        Assert.True(Swing(SwingUnit.Sixteenth, 60, 7).Apply(score).Success);

        Assert.Equal([0, 96, 0, 48, 0, 48, 0], Offsets(score));
    }

    [Fact]
    public void Swing_SixteenthsDelayTheSecondOfEveryPair_AndTheNotationAndPitchStay()
    {
        var score = TestSongs.FromAlphaTex(Sixteenths);
        var factsBefore = EditTestHelper.NoteFacts(score);

        Assert.True(Swing(SwingUnit.Sixteenth, 60, 16).Apply(score).Success);

        Assert.Equal([.. Enumerable.Range(0, 16).Select(index => index % 2 == 1 ? 48 : 0)], Offsets(score));
        Assert.Equal(factsBefore, EditTestHelper.NoteFacts(score));
    }

    [Fact]
    public void Swing_AddsToTheOffsetTheNoteHas_AndOnlyTouchesTheSelectedNotes()
    {
        var score = TestSongs.FromAlphaTex(Eighths);
        NotePerformances.Set(ScoreFacts.AllNotes(score).ElementAt(1), new NotePerformance(OffsetTicks: 10));

        Assert.True(new SwingCommand([new SelectedItem(NoteCommandTests.Beat(0, 1), null), new SelectedItem(NoteCommandTests.Beat(0, 2), null)], SwingUnit.Eighth, 60).Apply(score).Success);

        Assert.Equal([0, 106, 0, 0, 0, 0, 0, 0], Offsets(score));
    }

    [Fact]
    public void Swing_RefusesWhenNoSelectedNoteIsOffBeat_AndWithNothingSelected()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"A\" :4 0.6 2.6 3.6 5.6 |");

        var result = new SwingCommand(Beats(4), SwingUnit.Eighth, 66).Apply(score);

        Assert.False(result.Success);
        Assert.Equal("No selected note is an off-beat note that swings with this amount.", result.Message);
        Assert.Equal("Nothing is selected.", new SwingCommand([], SwingUnit.Eighth, 66).Apply(score).Message);
    }

    [Theory]
    [InlineData(52, TripletFeel.NoTripletFeel)]
    [InlineData(60, TripletFeel.Triplet8th)]
    [InlineData(67, TripletFeel.Triplet8th)]
    [InlineData(75, TripletFeel.Dotted8th)]
    public void Swing_GuitarProSaveCarriesTheNearestTripletFeel_AndWarnsOnce(int amount, TripletFeel expected)
    {
        using var folder = new TempFolder("swinggp");
        var score = TestSongs.FromAlphaTex(Eighths);
        Assert.True(Swing(SwingUnit.Eighth, amount).Apply(score).Success);
        string path = Path.Combine(folder.Path, "swing.gp");

        Assert.Equal("", SaveAs(score, path, out string warning));

        Assert.Equal(expected, ScoreReader.LoadFile(path).MasterBars[0].TripletFeel);
        Assert.Equal(TripletFeel.NoTripletFeel, score.MasterBars[0].TripletFeel);
        Assert.Equal(1, warning.Split("rounded").Length - 1);
        Assert.Equal(expected != TripletFeel.NoTripletFeel, warning.Contains("triplet-feel mark (1 bar)", StringComparison.Ordinal));
    }

    [Fact]
    public void Swing_SixteenthSwingGivesTheSixteenthTripletFeelInGuitarPro()
    {
        using var folder = new TempFolder("swinggp16");
        var score = TestSongs.FromAlphaTex(Sixteenths);
        Assert.True(Swing(SwingUnit.Sixteenth, 67, 16).Apply(score).Success);
        string path = Path.Combine(folder.Path, "swing16.gp");

        Assert.Equal("", SaveAs(score, path, out _));

        Assert.Equal(TripletFeel.Triplet16th, ScoreReader.LoadFile(path).MasterBars[0].TripletFeel);
    }

    [Fact]
    public void Swing_MidiSaveIsExact_NoTripletFeelIsWritten_AndNoWarning()
    {
        using var folder = new TempFolder("swingmidi");
        var score = TestSongs.FromAlphaTex(Eighths);
        string before = Path.Combine(folder.Path, "before.mid");
        Assert.Equal("", SaveAs(score, before, out _));
        Assert.True(Swing(SwingUnit.Eighth, 60).Apply(score).Success);
        string after = Path.Combine(folder.Path, "after.mid");

        Assert.Equal("", SaveAs(score, after, out string warning));

        Assert.Equal("", warning);
        var startsBefore = MidiFile.Read(before).GetTimedEvents().Where(timed => timed.Event is NoteOnEvent).Select(timed => timed.Time).Order().ToList();
        var startsAfter = MidiFile.Read(after).GetTimedEvents().Where(timed => timed.Event is NoteOnEvent).Select(timed => timed.Time).Order().ToList();
        Assert.Equal([0L, 96, 0, 96, 0, 96, 0, 96], startsAfter.Zip(startsBefore, (later, earlier) => later - earlier));
    }

    private const string TwoTracks = "\\title \"T\" . \\track \"A\" :8 0.6 2.6 3.6 5.6 0.6 2.6 3.6 5.6 | \\track \"B\" :8 0.6 2.6 3.6 5.6 0.6 2.6 3.6 5.6 |";

    private static SwingCommand SwingSecondTrack(int amount) =>
        new([.. Enumerable.Range(0, 8).Select(beat => new SelectedItem(new BeatPosition(1, 0, 0, 0, beat), null))], SwingUnit.Eighth, amount);

    private static int[] Delayed(int delay) => [0, delay, 0, delay, 0, delay, 0, delay];

    private static List<NotePerformance?> Values(Score score) => [.. ScoreFacts.AllNotes(score).Select(NotePerformances.Get)];

    private static void AssertUndoRestoresValues(Score score, IEditCommand command)
    {
        var before = Values(score);
        var result = command.Apply(score);
        Assert.True(result.Success, result.Message);
        command.Undo(score);
        Assert.Equal(before, Values(score));
    }

    private static Score Swung(string song)
    {
        var score = TestSongs.FromAlphaTex(song);
        Assert.True(Swing(SwingUnit.Eighth, 66).Apply(score).Success);
        return score;
    }

    [Theory]
    [InlineData(66, 153)]
    [InlineData(60, 96)]
    public void Swing_ASecondTrackOfASwungBar_GetsItsOwnDelay(int amount, int delay)
    {
        var score = Swung(TwoTracks);
        AssertUndoRestoresValues(score, SwingSecondTrack(amount));

        var result = SwingSecondTrack(amount).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal([.. Delayed(153), .. Delayed(delay)], Offsets(score));
    }

    [Theory]
    [InlineData(66, 153)]
    [InlineData(60, 96)]
    public void Swing_HalfABarAndThenTheWholeBar_SwingsEveryOffBeatOnce(int amount, int delay)
    {
        var score = TestSongs.FromAlphaTex(Eighths);
        Assert.True(Swing(SwingUnit.Eighth, 66, 4).Apply(score).Success);

        Assert.True(Swing(SwingUnit.Eighth, amount).Apply(score).Success);

        Assert.Equal(Delayed(delay), Offsets(score));
    }

    [Fact]
    public void Swing_AfterClearExactPlayback_TheFeelIsGoneAndTheNotesSwingAgain()
    {
        var score = Swung(Eighths);
        var everything = Beats(8);
        AssertUndoRestoresValues(score, new ClearPlaybackCommand(everything));

        Assert.True(new ClearPlaybackCommand(everything).Apply(score).Success);

        Assert.Null(SwingMarks.Get(score.MasterBars[0]));
        Assert.True(Swing(SwingUnit.Eighth, 66).Apply(score).Success);
        Assert.Equal(Delayed(153), Offsets(score));
    }

    [Fact]
    public void Swing_AfterAFullQuantize_IsAddedToTheGrid_AndNoTripletFeelIsSaved()
    {
        using var folder = new TempFolder("swingquantize");
        var score = Swung(Eighths);
        var quantize = new QuantizeSettings(QuantizeGrid.Ticks("1/8"), 100);
        AssertUndoRestoresValues(score, new QuantizeCommand(Beats(8), quantize));
        Assert.True(new QuantizeCommand(Beats(8), quantize).Apply(score).Success);
        string path = Path.Combine(folder.Path, "quantized.gp");

        Assert.Equal("", SaveAs(score, path, out _));

        Assert.Equal(TripletFeel.NoTripletFeel, ScoreReader.LoadFile(path).MasterBars[0].TripletFeel);
        Assert.True(Swing(SwingUnit.Eighth, 60).Apply(score).Success);
        Assert.Equal(Delayed(96), Offsets(score));
    }

    [Fact]
    public void Swing_ASwungChordWithAStringOrder_KeepsTheSpreadAndSwingsOnce()
    {
        var score = Swung("\\title \"T\" . \\track \"A\" :8 r (0.6 2.5) r r r r r r |");
        var settings = new StrumSettings(StrumDirection.Down, StrumSettings.MediumTicks, LetRingChoice.Leave, "", "6 5");
        List<SelectedItem> chord = [new SelectedItem(NoteCommandTests.Beat(0, 1), null)];
        AssertUndoRestoresValues(score, new StrumCommand(chord, settings));
        Assert.True(new StrumCommand(chord, settings).Apply(score).Success);

        Assert.True(Swing(SwingUnit.Eighth, 60).Apply(score).Success);

        Assert.Equal([96, 96 + StrumSettings.MediumTicks], Offsets(score));
    }

    /// <summary>Moves the note of the given number to another eighth in the piano roll, with the delay it has.</summary>
    private static RollChangeCommand Move(Score score, int noteNumber, int toTick)
    {
        var note = ScoreFacts.AllNotes(score).ElementAt(noteNumber);
        var item = new SelectedItem(NoteCommandTests.Beat(0, (int)note.Beat.Index), (int)note.String);
        int delay = NotePerformances.Get(note)?.OffsetTicks ?? 0;
        var change = new RollNoteChange(toTick + delay, 480, 480, MusicReader.SoundingPitch(note), item, WrittenStart: toTick);
        return new RollChangeCommand(0, 0, 0, [item], [change], "Move note", 240);
    }

    [Fact]
    public void Swing_ANoteMovedOntoTheBeatAndBack_IsStillKnownAsSwung()
    {
        var score = Swung("\\title \"T\" . \\track \"A\" :8 r 0.6 r r r r r r |");
        AssertUndoRestoresValues(score, Move(score, 0, 960));
        Assert.True(Move(score, 0, 960).Apply(score).Success);
        Assert.Null(SwingMarks.Get(score.MasterBars[0]));
        Assert.True(Move(score, 0, 480).Apply(score).Success);
        var movedBeat = NoteCommandTests.Beat(0, (int)ScoreFacts.AllNotes(score).Single().Beat.Index);

        Assert.True(new SwingCommand([new SelectedItem(movedBeat, null)], SwingUnit.Eighth, 60).Apply(score).Success);

        Assert.Equal([96], Offsets(score));
    }

    [Fact]
    public void Swing_AnEditOfAnotherNoteInTheRoll_KeepsTheSwingAndTheFeel()
    {
        var score = Swung("\\title \"T\" . \\track \"A\" :8 r 0.6 2.6 r r r r r |");

        Assert.True(Move(score, 1, 1440).Apply(score).Success);

        Assert.Equal([153, 0], Offsets(score));
        Assert.Equal(new SwingMark(SwingUnit.Eighth, 66), SwingMarks.Get(score.MasterBars[0]));
    }

    [Fact]
    public void Swing_ARestoredBackupCopy_StillKnowsTheSwing()
    {
        using var folder = new TempFolder("swingbackup");
        var score = Swung(Eighths);
        string path = Path.Combine(folder.Path, "backup.gp");
        File.WriteAllBytes(path, NotePerformanceEntry.AddTo(TestSongs.ToGuitarProBytes(score), score));
        var restored = ScoreReader.LoadFile(path);
        NotePerformanceEntry.ApplyTo(path, restored);

        Assert.True(Swing(SwingUnit.Eighth, 60).Apply(restored).Success);

        Assert.Equal(Delayed(96), Offsets(restored));
    }

    [Fact]
    public void Swing_UndoRestoresTheFileAndTheBarMarks()
    {
        var score = TestSongs.FromAlphaTex(Eighths);

        EditTestHelper.AssertUndoRestoresBytes(score, Swing(SwingUnit.Eighth, 66));

        Assert.Null(SwingMarks.Get(score.MasterBars[0]));
        Assert.DoesNotContain(ScoreFacts.AllNotes(score), NotePerformances.Has);
    }

    // Beat 1: 1/16 sextuplets. Beat 2: two eighths. Beat 3: an eighth and three 1/16 triplets. Beat 4: an eighth and four 1/32 notes.
    private const string FastRuns = "\\title \"T\" . \\track \"A\" 0.6.16{tu 6} 0.6.16{tu 6} 0.6.16{tu 6} 0.6.16{tu 6} 0.6.16{tu 6} 0.6.16{tu 6} "
        + "0.6.8 0.6.8 0.6.8 0.6.16{tu 3} 0.6.16{tu 3} 0.6.16{tu 3} 0.6.8 0.6.32 0.6.32 0.6.32 0.6.32 |";

    [Fact]
    public void Swing_NotesShorterThanTheUnit_AndTuplets_StayStraight()
    {
        var score = TestSongs.FromAlphaTex(FastRuns);

        Assert.True(Swing(SwingUnit.Eighth, 66, 17).Apply(score).Success);

        Assert.Equal([.. Enumerable.Range(0, 17).Select(index => index == 7 ? 153 : 0)], Offsets(score));
    }

    [Theory]
    [InlineData(SwingUnit.Eighth)]
    [InlineData(SwingUnit.Sixteenth)]
    public void Swing_NoNoteStartsAtOrAfterTheNextOne_AtAnyAmount(SwingUnit unit)
    {
        for (int amount = SwingMarks.Straight + 1; amount <= SwingMarks.Hardest; amount++)
        {
            var score = TestSongs.FromAlphaTex(FastRuns);
            new SwingCommand(Beats(17), unit, amount).Apply(score);

            var starts = ScoreFacts.AllNotes(score).Select(note => note.Beat.DisplayStart + (NotePerformances.Get(note)?.OffsetTicks ?? 0)).ToList();

            Assert.Equal(starts.Order().Distinct(), starts);
        }
    }

    [Fact]
    public void Swing_AShortNoteTiedToAnother_CountsBothLengths()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"A\" 0.6.8 0.6.16 -.6.16 0.6.2{d} |");

        Assert.True(Swing(SwingUnit.Eighth, 66, 4).Apply(score).Success);

        Assert.Equal(153, Offsets(score)[1]);
    }

    private const string SwungChord = "\\title \"T\" . \\track \"A\" 3.6.8 (0.6 2.5 2.4).8 r.4 r.2 |";

    private static List<SelectedItem> ChordBeat() => [new SelectedItem(NoteCommandTests.Beat(0, 1), null)];

    private static int[] ChordOffsets(Score score) =>
        [.. score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[1].Notes.Select(note => NotePerformances.Get(note)?.OffsetTicks ?? 0)];

    private static Score ChordSwungAt66()
    {
        var score = TestSongs.FromAlphaTex(SwungChord);
        Assert.True(new SwingCommand(ChordBeat(), SwingUnit.Eighth, 66).Apply(score).Success);
        Assert.Equal([153, 153, 153], ChordOffsets(score));
        return score;
    }

    private static void Strum(Score score, string order)
    {
        var settings = new StrumSettings(StrumDirection.Down, StrumSettings.MediumTicks, LetRingChoice.Leave, "", order);
        new StrumCommand(ChordBeat(), settings).Apply(score);
    }

    private static void SwingTheChordAt60(Score score) => Assert.True(new SwingCommand(ChordBeat(), SwingUnit.Eighth, 60).Apply(score).Success);

    [Theory]
    [InlineData("6 5 4", new[] { 96, 156, 216 })]
    [InlineData("", new[] { 96, 96, 96 })]
    public void ASwungChord_StrummedAndSwungAgain_HasTheNewDelayPlusTheSpread(string order, int[] expected)
    {
        var score = ChordSwungAt66();

        Strum(score, order);
        SwingTheChordAt60(score);

        Assert.Equal(expected, ChordOffsets(score));
    }

    [Fact]
    public void ASwungAndHumanizedChord_KeepsItsHumanDelayThroughAStrum()
    {
        var score = ChordSwungAt66();
        foreach (var note in score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[1].Notes)
        {
            var now = NotePerformances.Get(note)!;
            NotePerformances.Set(note, now with { OffsetTicks = now.OffsetTicks - 13 });
        }

        Strum(score, "");
        SwingTheChordAt60(score);

        Assert.Equal([83, 83, 83], ChordOffsets(score));
    }

    [Fact]
    public void ASwungChord_KeepsTheSwingSignInAGuitarProSave_AfterAStrum()
    {
        var score = ChordSwungAt66();
        using var folder = new TempFolder("swingstrum");
        string path = Path.Combine(folder.Path, "swing.gp");

        Strum(score, "");

        Assert.Equal("", SaveAs(score, path, out _));
        Assert.Equal(TripletFeel.Triplet8th, ScoreReader.LoadFile(path).MasterBars[0].TripletFeel);
    }


    private const string GraceBeforeOffBeat = "\\title \"T\" . \\track \"A\" :8 0.6 1.6{gr} 2.6 3.6 5.6 |";

    private static List<SelectedItem> OnlyTheMainNote() => [new SelectedItem(NoteCommandTests.Beat(0, 2), null)];

    private static int GraceDistance(Score score) => Offsets(score)[2] - Offsets(score)[1];

    [Fact]
    public void Swing_AGraceNoteAddedToASwungNote_MovesByAsMuchAsItsNote()
    {
        var score = TestSongs.FromAlphaTex(GraceBeforeOffBeat);
        Assert.True(Swing(SwingUnit.Eighth, 58, 5).Apply(score).Success);
        NotePerformances.Set(score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[1].Notes[0], new NotePerformance());

        Assert.True(Swing(SwingUnit.Eighth, 66, 5).Apply(score).Success);

        Assert.Equal([0, 77, 153, 0, 153], Offsets(score));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Swing_AGraceNoteKeepsItsDistance_AfterEveryAmount(bool isOnlyTheMainNote)
    {
        var score = TestSongs.FromAlphaTex(GraceBeforeOffBeat);
        var items = isOnlyTheMainNote ? OnlyTheMainNote() : Beats(5);

        foreach (int amount in new[] { 58, 66, 50 })
        {
            Assert.True(new SwingCommand(items, SwingUnit.Eighth, amount).Apply(score).Success);
            Assert.Equal(0, GraceDistance(score));
        }
    }

    [Theory]
    [InlineData(GrooveFeel.LaidBack)]
    [InlineData(GrooveFeel.Pushing)]
    public void Groove_AGraceNoteKeepsItsDistance_WithAFeel_AndUndoGivesTheSongBack(GrooveFeel feel)
    {
        var score = TestSongs.FromAlphaTex(GraceBeforeOffBeat);
        var command = new GrooveCommand(OnlyTheMainNote(), SwingUnit.Eighth, 66, 0, feel);

        Assert.True(command.Apply(score).Success);
        Assert.Equal(0, GraceDistance(score));
        command.Undo(score);

        Assert.Equal([0, 0, 0, 0, 0], Offsets(score));
    }

    // ----- A swing sign on the bar, as a reopened Guitar Pro song has it -----

    private static List<long[]> NoteStarts(Score score) =>
        [.. MidiFile.Read(new MemoryStream(GuitarProWizard.Core.Export.MidiWriter.ToBytes(score))).GetTrackChunks()
            .Select(chunk => chunk.GetTimedEvents().Where(timed => timed.Event is NoteOnEvent).Select(timed => timed.Time).Order().ToArray())
            .Where(starts => starts.Length > 0)];

    private static Score Reopened(string song)
    {
        using var folder = new TempFolder("swingreopen");
        var score = TestSongs.FromAlphaTex(song);
        Assert.True(Swing(SwingUnit.Eighth, 66).Apply(score).Success);
        Assert.True(SwingSecondTrack(66).Apply(score).Success);
        string path = Path.Combine(folder.Path, "swung.gp");
        Assert.Equal("", SaveAs(score, path, out _));
        var reopened = ScoreReader.LoadFile(path);
        Assert.Equal(TripletFeel.Triplet8th, reopened.MasterBars[0].TripletFeel);
        return reopened;
    }

    [Theory]
    [InlineData(50, 480)]
    [InlineData(60, 576)]
    public void Swing_OfAReopenedSong_ReplacesTheSignForTheSelectedNotes_AndTheOtherTrackStaysAsHeard(int amount, long offBeat)
    {
        var score = Reopened(TwoTracks);

        var result = Swing(SwingUnit.Eighth, amount).Apply(score);

        Assert.True(result.Success, result.Message);
        var starts = NoteStarts(score);
        Assert.Equal([offBeat, 960 + offBeat], [starts[0][1], starts[0][3]]);
        Assert.Equal([640L, 1600], [starts[1][1], starts[1][3]]);
        Assert.Equal(TripletFeel.NoTripletFeel, score.MasterBars[0].TripletFeel);
    }

    [Fact]
    public void Swing_OfAReopenedSong_UndoBringsTheSignAndTheStartsBack()
    {
        var score = Reopened(TwoTracks);
        var before = NoteStarts(score);
        var command = Swing(SwingUnit.Eighth, 50);
        Assert.True(command.Apply(score).Success);

        command.Undo(score);

        Assert.Equal(TripletFeel.Triplet8th, score.MasterBars[0].TripletFeel);
        Assert.Equal(before, NoteStarts(score));
    }

    [Fact]
    public void Swing_OverASign_LeavesAQuarterOnTheOffBeatWhereItWas()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"A\" :8 0.6 :4 2.6 :8 3.6 5.6 0.6 :4 2.6 |");
        score.MasterBars[0].TripletFeel = TripletFeel.Triplet8th;

        Assert.True(Swing(SwingUnit.Eighth, 60, 6).Apply(score).Success);

        // The quarter starts at 480 and takes the new amount only, as a selected off-beat note.
        Assert.Equal([0L, 576], NoteStarts(score)[0].Take(2));
        var untouched = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"A\" :8 0.6 :4 2.6 :8 3.6 5.6 0.6 :4 2.6 |");
        untouched.MasterBars[0].TripletFeel = TripletFeel.Triplet8th;
        Assert.True(new SwingCommand([new SelectedItem(NoteCommandTests.Beat(0, 4), null)], SwingUnit.Eighth, 60).Apply(untouched).Success);
        Assert.Equal(480L, NoteStarts(untouched)[0][1]);
        Assert.Equal(TripletFeel.NoTripletFeel, untouched.MasterBars[0].TripletFeel);
    }

    [Theory]
    [InlineData(TripletFeel.Scottish8th, 240)]
    [InlineData(TripletFeel.Dotted8th, 720)]
    public void Swing_OverAScottishOrDottedSign_KeepsTheOtherTrackAsTheSignPlayedIt(TripletFeel sign, long offBeat)
    {
        var score = TestSongs.FromAlphaTex(TwoTracks);
        score.MasterBars[0].TripletFeel = sign;

        Assert.True(Swing(SwingUnit.Eighth, 50).Apply(score).Success);

        Assert.Equal(480, NoteStarts(score)[0][1]);
        Assert.Equal(offBeat, NoteStarts(score)[1][1]);
    }

    [Fact]
    public void Swing_OfTheOtherUnitThanTheSign_DoesNotCountAnythingTwice()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"A\" :8 0.6 2.6 :16 3.6 5.6 0.6 2.6 :2 3.6 |");
        score.MasterBars[0].TripletFeel = TripletFeel.Triplet8th;

        Assert.True(Swing(SwingUnit.Sixteenth, 60, 7).Apply(score).Success);

        Assert.Equal(TripletFeel.NoTripletFeel, score.MasterBars[0].TripletFeel);
        Assert.Equal([0L, 640, 960, 1248, 1440, 1728, 1920], NoteStarts(score)[0]);
    }

}
