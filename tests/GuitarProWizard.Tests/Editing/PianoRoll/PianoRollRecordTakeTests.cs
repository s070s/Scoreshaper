using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Playback;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>A recorded take goes into the active track as one undo step (FR-N06, N18, N19, N23, N32; BR-GH19 to GH22, GH33). No device: the takes are made by hand.</summary>
public class PianoRollRecordTakeTests
{
    private const int Quarter = 960;
    private const int Bar = 4 * Quarter;
    private const int Step = 240;
    private const int LowE = 40;
    private const int Velocity = 96;
    private const int Snare = 38;
    private const int Kick = 36;
    private const int NoDrumKey = 20;

    private const string Header = "\\title \"T\" . ";
    private const string TwoEmptyBars = Header + ":4 r r r r | r r r r |";
    private const string TwoBarsWithNotes = Header + ":4 3.5 3.5 3.5 3.5 | 5.5 5.5 5.5 5.5 |";
    private const string Keys = Header + "\\track \"K\" \\instrument 0 :4 r r r r | r r r r |";
    private const string Drums = Header + "\\track \"D\" \\instrument percussion :4 r r r r | r r r r |";

    private static EditorScreen Open(string alphaTex) => new(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], []));

    private static RecordedNote OnGrid(int pitch, long start, int length) => new(pitch, Velocity, start, length, start, length);

    private static RollTake TakeOf(long start, long end, params RecordedNote[] notes) => new(start, end, notes, []);

    private static RollRecordTakeCommand Command(RollTake take) => new(0, 0, 0, take, Step);

    private static List<RollNote> Written(EditorScreen screen) =>
        [.. RollKeyEdits.EditedNotes(RollModel.Build(screen.Score, 0, 0))];

    private static NotePerformance? PerformanceOfFirst(EditorScreen screen) =>
        NotePerformances.Get(screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.First(beat => beat.Notes.Count > 0).Notes[0]);

    [Fact]
    public void ATake_IsWrittenAsNotes_WithTheVelocityAsPlayed()
    {
        var screen = Open(TwoEmptyBars);
        var take = TakeOf(0, Bar, OnGrid(LowE + 12, 0, Quarter), OnGrid(LowE + 14, Quarter, Quarter));

        var result = screen.Apply(Command(take));

        Assert.True(result.Success, result.Message);
        var notes = Written(screen);
        Assert.Equal([(0L, LowE + 12), (Quarter, LowE + 14)], notes.Select(note => (note.Start, note.Pitch)));
        Assert.All(notes, note => Assert.Equal(Velocity, note.Velocity));
    }

    [Fact]
    public void ATake_IsOneUndoStep_AndUndoRestoresTheSongExactly()
    {
        var screen = Open(TwoBarsWithNotes);
        var before = EditTestHelper.SavedContent(screen.Score);
        var take = TakeOf(Quarter, Bar + Quarter, OnGrid(LowE + 12, Quarter, Quarter), OnGrid(LowE + 14, Bar, Quarter), OnGrid(LowE + 16, Bar + Quarter, 2 * Quarter));

        Assert.True(screen.Apply(Command(take)).Success);
        var after = EditTestHelper.SavedContent(screen.Score);

        Assert.Equal(1, screen.History.UndoSteps);
        screen.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        screen.Redo();
        Assert.Equal(after, EditTestHelper.SavedContent(screen.Score));
        screen.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void ATake_ReplacesTheNotesInTheRecordedTime_AndKeepsTheOthers()
    {
        var screen = Open(TwoBarsWithNotes);
        var take = TakeOf(Quarter, 3 * Quarter, OnGrid(LowE + 12, Quarter, Quarter));

        Assert.True(screen.Apply(Command(take)).Success);

        // Beats 2 and 3 of bar 1 were recorded over: beat 2 holds the new note, beat 3 is a rest. Beat 1 and 4 and all of bar 2 stay.
        var starts = Written(screen).Select(note => (note.Start, note.Pitch)).ToList();
        Assert.Contains((0L, LowE + 8), starts);
        Assert.Contains((Quarter, LowE + 12), starts);
        Assert.DoesNotContain(starts, entry => entry.Item1 == 2 * Quarter);
        Assert.Contains((3L * Quarter, LowE + 8), starts);
        Assert.Equal(4, starts.Count(entry => entry.Item1 >= Bar));
    }

    [Fact]
    public void ANoteOverABarLine_IsWrittenAsTiedNotes()
    {
        var screen = Open(TwoEmptyBars);
        var take = TakeOf(0, 2 * Bar, OnGrid(LowE + 12, Bar - Quarter, 2 * Quarter));

        Assert.True(screen.Apply(Command(take)).Success);

        var note = Assert.Single(Written(screen));
        Assert.Equal(Bar - Quarter, note.Start);
        Assert.Equal(2 * Quarter, note.WrittenTicks);
        Assert.True(note.IsTiedChain);
    }

    [Fact]
    public void ATakePastTheSongEnd_AddsBars_AndUndoRemovesThem()
    {
        var screen = Open(TwoEmptyBars);
        var before = EditTestHelper.SavedContent(screen.Score);
        var take = TakeOf(0, 3 * Bar, OnGrid(LowE + 12, 2 * Bar, Quarter));

        Assert.True(screen.Apply(Command(take)).Success);

        Assert.Equal(3, screen.Score.MasterBars.Count);
        Assert.Equal(1, screen.History.UndoSteps);
        screen.Undo();
        Assert.Equal(2, screen.Score.MasterBars.Count);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void ExactTimingAndLength_AreKeptAsTheNotesOwnValues()
    {
        var screen = Open(TwoEmptyBars);
        var played = new RecordedNote(LowE + 12, 77, ExactStartTick: 250, ExactLengthTicks: 500, WrittenStartTick: 240, WrittenLengthTicks: 480);

        Assert.True(screen.Apply(Command(TakeOf(0, Bar, played))).Success);

        var note = Assert.Single(Written(screen));
        Assert.Equal(250, note.Start);
        Assert.Equal(240, note.WrittenStart);
        Assert.Equal(480, note.WrittenTicks);
        Assert.Equal(500, note.SoundTicks);
        var values = PerformanceOfFirst(screen)!;
        Assert.Equal(new NotePerformance(77, 10, 500), values with { PitchWheel = null });
    }

    [Fact]
    public void ATakeOnTheGrid_StoresNoTimingValues_AndTheSaveWarnsOnlyAboutVelocity()
    {
        var screen = Open(TwoEmptyBars);

        Assert.True(screen.Apply(Command(TakeOf(0, Bar, OnGrid(LowE + 12, Quarter, Quarter)))).Success);

        var values = PerformanceOfFirst(screen)!;
        Assert.Equal(0, values.OffsetTicks);
        Assert.Null(values.LengthTicks);
        string warning = NotePerformances.RoundingWarning(screen.Score);
        Assert.Contains("velocity became dynamics", warning);
        Assert.DoesNotContain("timing offset dropped", warning);
    }

    [Fact]
    public void ATakeOffTheGrid_MakesTheSaveWarnAboutTheDroppedTiming()
    {
        var screen = Open(TwoEmptyBars);
        var played = new RecordedNote(LowE + 12, 77, 250, 500, 240, 480);

        Assert.True(screen.Apply(Command(TakeOf(0, Bar, played))).Success);

        Assert.Contains("timing offset dropped", NotePerformances.RoundingWarning(screen.Score));
    }

    [Fact]
    public void OnAGuitar_EveryNoteGetsAStringAndFret_AndTheLowestOpenStringStaysOpen()
    {
        var screen = Open(TwoEmptyBars);
        var take = TakeOf(0, Bar, OnGrid(LowE, 0, Quarter), OnGrid(LowE + 7, Quarter, Quarter));

        Assert.True(screen.Apply(Command(take)).Success);

        var notes = Written(screen);
        Assert.All(notes, note => Assert.NotNull(note.StringNumber));
        Assert.Equal(0, notes[0].Fret);
    }

    [Fact]
    public void ANoteNoStringCanPlay_RefusesTheTake_AndLeavesTheSongAsItWas()
    {
        var screen = Open(TwoEmptyBars);
        var before = EditTestHelper.SavedContent(screen.Score);

        var result = screen.Apply(Command(TakeOf(0, Bar, OnGrid(LowE - 20, 0, Quarter))));

        Assert.False(result.Success);
        Assert.NotEqual("", result.Message);
        Assert.Equal(0, screen.History.UndoSteps);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void ATakeWithoutNotes_IsRefused_AndMakesNoUndoStep()
    {
        var screen = Open(TwoBarsWithNotes);
        var before = EditTestHelper.SavedContent(screen.Score);

        var result = screen.Apply(Command(TakeOf(0, Bar)));

        Assert.False(result.Success);
        Assert.Equal(0, screen.History.UndoSteps);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void OnADrumTrack_KeysAreDrumSounds_AndKeysWithoutADrumAreLeftOut()
    {
        var screen = Open(Drums);
        var command = new RollRecordTakeCommand(0, 0, 0, TakeOf(0, Bar, OnGrid(Kick, 0, Quarter), OnGrid(Snare, Quarter, Quarter), OnGrid(NoDrumKey, 2 * Quarter, Quarter)), Step);

        var result = screen.Apply(command);

        Assert.True(result.Success, result.Message);
        Assert.Equal([(0L, Kick), (Quarter, Snare)], Written(screen).Select(note => (note.Start, note.Pitch)));
        Assert.Contains("1 hit was left out: this track has no drum for MIDI key 20.", command.Notice);
        Assert.Equal(2, command.WrittenCount);
        Assert.StartsWith("Recorded 2 notes. 1 hit was left out", command.Summary);
    }

    [Theory]
    [InlineData(Drums, Kick, Snare)]
    [InlineData(TwoEmptyBars, LowE, LowE + 2)]
    public void ATakeThatIsWrittenWhole_CountsEveryNote(string song, int first, int second)
    {
        var screen = Open(song);
        var command = new RollRecordTakeCommand(0, 0, 0, TakeOf(0, Bar, OnGrid(first, 0, Quarter), OnGrid(second, Quarter, Quarter)), Step);

        Assert.True(screen.Apply(command).Success);

        Assert.Equal("Recorded 2 notes.", command.Summary);
        Assert.Contains("command.Summary", AppSource.File("ViewModels", "PianoRollViewModel.Recording.cs"), StringComparison.Ordinal);
        Assert.Contains("command.Summary", AppSource.File("ViewModels", "EditorViewModel.MidiKeyboard.cs"), StringComparison.Ordinal);
        Assert.Contains("ShowNotice(command.Summary);", AppSource.File("ViewModels", "EditorViewModel.PianoRollRecording.cs"), StringComparison.Ordinal);
    }

    [Fact]
    public void OnADrumTrack_ATakeOfKeysWithoutADrum_IsRefused()
    {
        var screen = Open(Drums);

        var result = screen.Apply(new RollRecordTakeCommand(0, 0, 0, TakeOf(0, Bar, OnGrid(NoDrumKey, 0, Quarter)), Step));

        Assert.False(result.Success);
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void OnAKeyboard_ThePedalOfTheTakeIsWrittenAsPedalMarks_AndUndoTakesThemAway()
    {
        var screen = Open(Keys);
        var before = EditTestHelper.SavedContent(screen.Score);
        var take = new RollTake(0, Bar, [OnGrid(60, 0, Quarter)], [new RecordedPedal(Quarter, 2 * Quarter)]);

        Assert.True(screen.Apply(Command(take)).Success);

        var spans = RollSustainPedals.SpansOf(screen.Score, 0, 0, RollTimeMap.From(screen.Score));
        var span = Assert.Single(spans);
        Assert.Equal((Quarter, 3L * Quarter), (span.Start, span.End));
        Assert.Equal(1, screen.History.UndoSteps);
        screen.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    private const string KeysWithNotes = Header + "\\track \"K\" \\instrument 0 :4 c4 c4 c4 c4 | r r r r |";

    private static List<(long Start, long? End)> Pedals(EditorScreen screen) =>
        [.. RollSustainPedals.SpansOf(screen.Score, 0, 0, RollTimeMap.From(screen.Score)).Select(span => (span.Start, span.End))];

    private static void SetPedal(EditorScreen screen, long start, long end) =>
        Assert.True(screen.Apply(new SustainPedalCommand(0, 0, start, end, isOn: true)).Success);

    private static RollTake PedalTake(long start, long end, params RecordedPedal[] pedals) => new(start, end, [OnGrid(60, start, Quarter)], pedals);

    [Fact]
    public void ASecondTake_ReplacesThePedalOfTheFirst()
    {
        var screen = Open(Keys);
        Assert.True(screen.Apply(Command(PedalTake(0, Bar, new RecordedPedal(0, 1900), new RecordedPedal(1950, 1850)))).Success);

        Assert.True(screen.Apply(Command(PedalTake(0, Bar, new RecordedPedal(10, 1950), new RecordedPedal(2010, 1780)))).Success);

        Assert.Equal([(10L, 1960L), (2010L, 3790L)], Pedals(screen));
    }

    [Fact]
    public void ATakeWithoutAPress_InTheOnlyVoice_ClearsThePedalOfItsTime_AndUndoGivesItBack()
    {
        var screen = Open(Keys);
        SetPedal(screen, 0, 2 * Bar);
        var before = EditTestHelper.SavedContent(screen.Score);

        Assert.True(screen.Apply(Command(PedalTake(Quarter * 2, Bar))).Success);

        Assert.Equal([(0L, 2L * Quarter), ((long)Bar, 2L * Bar)], Pedals(screen));
        screen.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void ATakeWithoutAPress_InAnotherVoiceThanTheNotes_KeepsThePedal()
    {
        var screen = Open(KeysWithNotes);
        SetPedal(screen, 0, Bar);

        var result = screen.Apply(new RollRecordTakeCommand(0, 0, 1, PedalTake(0, Bar), Step));

        Assert.True(result.Success, result.Message);
        Assert.Equal([(0L, (long)Bar)], Pedals(screen));
    }

    [Fact]
    public void ThePressesOfATake_AreNotJoinedWithAPedalThatTheyOnlyTouch()
    {
        var screen = Open(Keys);
        SetPedal(screen, 0, 2 * Bar);
        var before = EditTestHelper.SavedContent(screen.Score);

        Assert.True(screen.Apply(Command(PedalTake(Bar, Bar + (2 * Quarter), new RecordedPedal(Bar, Quarter), new RecordedPedal(Bar + Quarter + 100, Quarter - 100)))).Success);

        List<(long, long?)> expected = [(0, Bar), (Bar, Bar + Quarter), (Bar + Quarter + 100, Bar + (2 * Quarter)), (Bar + (2 * Quarter), 2 * Bar)];
        Assert.Equal(expected, Pedals(screen));
        var reopened = new EditorScreen(new EditorSong(TestSongs.RoundTrip(screen.Score), "", SongPlace.New, [], []));
        Assert.Equal(expected, Pedals(reopened));
        screen.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void OnAGuitar_ThePedalIsDropped_AndTheNoticeSaysSo()
    {
        var screen = Open(TwoEmptyBars);
        var command = Command(new RollTake(0, Bar, [OnGrid(LowE + 12, 0, Quarter)], [new RecordedPedal(0, Quarter)]));

        Assert.True(screen.Apply(command).Success);

        Assert.Contains("only keyboard tracks have a pedal", command.Notice);
    }

    [Fact]
    public void TheTool_IsRegisteredAsRecordWhilePlaying_WithNoKeyAndNoTrial()
    {
        var tool = EditorTools.Registry.ForId("record-while-playing")!;

        Assert.Equal("Record while playing", tool.Label);
        Assert.Equal(RollNoteTools.TimingGroup, tool.Group);
        Assert.True(tool.NoTrial);
        Assert.Equal(EditorAction.RecordWhilePlaying, tool.Key.Action);
        Assert.Equal(ToolNeeds.Song, tool.Needs);
    }

    [Fact]
    public void TheTool_AsksTheRollToToggleRecording_AndRefusesWithoutARoll()
    {
        var screen = Open(TwoEmptyBars);
        var tool = EditorTools.Registry.ForId("record-while-playing")!;
        Assert.False(tool.Run(screen, new ToolValues()).Success);

        var roll = new FakeRoll();
        screen.RollView = roll;
        Assert.True(tool.Run(screen, new ToolValues()).Success);

        Assert.Equal(1, roll.Toggles);
    }

    private static EditorMenuState StateWith(bool hasSong) => new(hasSong, true, true, true, false, false, false, false, true);

    [Fact]
    public void TheTool_IsOffWithoutASong()
    {
        var tool = EditorTools.Registry.ForId("record-while-playing")!;

        Assert.False(EditorTools.IsEnabled(tool, StateWith(hasSong: false)));
        Assert.True(EditorTools.IsEnabled(tool, StateWith(hasSong: true)));
    }

    /// <summary>A roll that counts the toggles; every other member is the interface's own default.</summary>
    private sealed class FakeRoll : IRollViewHost
    {
        public int Toggles { get; private set; }

        public EditResult ToggleRecording()
        {
            Toggles++;
            return EditResult.Done([]);
        }

        public EditResult LoopTimeSelection() => EditResult.Done([]);

        public EditResult ClearLoop() => EditResult.Done([]);

        public EditResult StopAllSound() => EditResult.Done([]);

        public EditResult ToggleHideEmptyDrumRows() => EditResult.Done([]);

        public EditResult ShowKeyGuesses() => EditResult.Done([]);

        public EditResult ShowOutOfScaleList() => EditResult.Done([]);

        public EditResult ToggleFoldToScale() => EditResult.Done([]);
    }

    // ----- Old notes are chosen by where they are written -----

    private static EditorScreen OpenWithOffset(int bar, int beat, int offsetTicks)
    {
        var screen = Open(TwoBarsWithNotes);
        var note = screen.Score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[beat].Notes[0];
        NotePerformances.Set(note, new NotePerformance(OffsetTicks: offsetTicks));
        return screen;
    }

    private static List<int> PitchesWrittenAt(EditorScreen screen, long writtenStart) =>
        [.. Written(screen).Where(note => note.WrittenStart == writtenStart).Select(note => note.Pitch)];

    [Theory]
    [InlineData(-10, LowE + 10)]
    [InlineData(10, LowE + 10)]
    [InlineData(-10, LowE + 12)]
    [InlineData(10, LowE + 12)]
    public void ATake_ReplacesAnOldNoteThatSoundsALittleEarlyOrLate(int offsetTicks, int pitch)
    {
        var screen = OpenWithOffset(1, 0, offsetTicks);
        var before = EditTestHelper.SavedContent(screen.Score);

        var result = screen.Apply(Command(TakeOf(Bar, Bar + Quarter, OnGrid(pitch, Bar, Quarter))));

        Assert.True(result.Success, result.Message);
        Assert.Equal([pitch], PitchesWrittenAt(screen, Bar));
        screen.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void ATake_KeepsAnOldNoteWrittenBeforeIt_ThatSoundsInsideIt()
    {
        var screen = OpenWithOffset(0, 3, 10);
        long takeStart = (3 * Quarter) + 5;

        Assert.True(screen.Apply(Command(TakeOf(takeStart, Bar + Quarter, OnGrid(LowE + 12, Bar, Quarter)))).Success);

        Assert.Equal([LowE + 8], PitchesWrittenAt(screen, 3 * Quarter));
    }

    [Fact]
    public void ANoteRoundedUpPastTheEndOfTheTake_ReplacesTheSamePitchThere()
    {
        var screen = Open(TwoBarsWithNotes);
        var played = new RecordedNote(LowE + 8, Velocity, (2 * Quarter) - 100, Quarter, 2 * Quarter, Quarter);

        var result = screen.Apply(Command(TakeOf(Quarter, (2 * Quarter) - 60, played)));

        Assert.True(result.Success, result.Message);
        Assert.Equal([LowE + 8], PitchesWrittenAt(screen, 2 * Quarter));
    }

    // ----- A swing sign on the bar (R12-N12-001): the take was played along with the swung song -----

    private const int EighthStep = 480;

    /// <summary>A take of one key pressed at each tick and held as long as given, at 120 beats per minute (a quarter note is 500 ms).</summary>
    private static RollTake Played(int gridStep, RollTidying tidying, int heldTicks, params long[] pressedTicks)
    {
        const double MillisecondsPerTick = 500.0 / Quarter;
        var recorder = new RollTakeRecorder();
        recorder.Start(RollTempoMap.Steady(120), 0, 0, gridStep, 0, tidying);
        foreach (long tick in pressedTicks)
        {
            recorder.Feed(MidiInputEvent.NoteOn(LowE + 12, Velocity, tick * MillisecondsPerTick));
            recorder.Feed(MidiInputEvent.NoteOff(LowE + 12, (tick + heldTicks) * MillisecondsPerTick));
        }

        return recorder.Stop(Bar * MillisecondsPerTick);
    }

    /// <summary>Records into a song with this sign on its first bar and reads the note starts of the MIDI file.</summary>
    private static long[] SoundingStarts(TripletFeel sign, int gridStep, RollTake take)
    {
        var screen = Open(TwoEmptyBars);
        screen.Score.MasterBars[0].TripletFeel = sign;
        var result = screen.Apply(new RollRecordTakeCommand(0, 0, 0, take, gridStep));
        Assert.True(result.Success, result.Message);
        using var bytes = new MemoryStream(GuitarProWizard.Core.Export.MidiWriter.ToBytes(screen.Score));
        return [.. MidiFile.Read(bytes).GetTrackChunks()
            .SelectMany(chunk => chunk.GetTimedEvents())
            .Where(timed => timed.Event is NoteOnEvent)
            .Select(timed => timed.Time)
            .Order()];
    }

    [Theory]
    [InlineData(TripletFeel.Triplet8th, EighthStep, EighthStep, 576)]
    [InlineData(TripletFeel.Triplet8th, Step, EighthStep, 576)]
    [InlineData(TripletFeel.Triplet8th, EighthStep, EighthStep, 640)]
    [InlineData(TripletFeel.Triplet8th, Step, EighthStep, 640)]
    [InlineData(TripletFeel.Triplet16th, Step, Step, 320)]
    [InlineData(TripletFeel.Scottish8th, EighthStep, EighthStep, 260)]
    public void ASwungNote_SoundsWhereItWasPlayed_InABarWithASwingSign(TripletFeel sign, int gridStep, int unit, long played)
    {
        var take = Played(gridStep, RollTidying.Off, unit, 0, played);

        Assert.Equal([0L, played], SoundingStarts(sign, gridStep, take));
    }

    [Theory]
    [InlineData(EighthStep, 576)]
    [InlineData(Step, 590)]
    public void LightTidying_MovesANoteCloseToTheSwungPlaceOntoIt(int gridStep, long played)
    {
        var take = Played(gridStep, RollTidying.Light, EighthStep, 0, played);

        Assert.Equal([0L, 640], SoundingStarts(TripletFeel.Triplet8th, gridStep, take));
    }

    [Theory]
    [InlineData(TripletFeel.Triplet8th, Quarter)]
    [InlineData(TripletFeel.NoTripletFeel, EighthStep)]
    public void ANoteTheSignDoesNotMove_SoundsWhereItWasPlayed(TripletFeel sign, int heldTicks)
    {
        var take = Played(EighthStep, RollTidying.Off, heldTicks, 0, 576);

        Assert.Equal([0L, 576], SoundingStarts(sign, EighthStep, take));
    }

    [Fact]
    public void ATakeInASwungBar_UndoesToTheSongAsItWas()
    {
        var screen = Open(TwoEmptyBars);
        screen.Score.MasterBars[0].TripletFeel = TripletFeel.Triplet8th;
        var before = EditTestHelper.SavedContent(screen.Score);

        Assert.True(screen.Apply(Command(Played(Step, RollTidying.Off, EighthStep, 0, 640))).Success);
        screen.Undo();

        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    // ----- A triplet grid (R16-T11-002) -----

    [Fact]
    public void ATakeOnATripletGrid_IsOneTripletGroupWithoutATimingShift()
    {
        const int TripletStep = 320;
        var screen = Open(TwoEmptyBars);
        var take = Played(TripletStep, RollTidying.Light, TripletStep, 0, TripletStep, 2 * TripletStep);

        Assert.True(screen.Apply(new RollRecordTakeCommand(0, 0, 0, take, TripletStep, new GridTuplet(3, 2))).Success);

        var notes = Written(screen);
        Assert.Equal([(0L, 0L), (320L, 320L), (640L, 640L)], notes.Select(note => (note.Start, note.WrittenStart)));
        Assert.All(notes, note => Assert.True(note.InTuplet));
    }

    /// <summary>The keyboard, the pads and Record hand the triplet of the grid on, also while Snap is off.</summary>
    [Theory]
    [InlineData("PianoRollViewModel.Keys.cs")]
    [InlineData("PianoRollViewModel.Recording.cs")]
    public void TheTripletOfTheGrid_IsHandedOnWithSnapOffToo(string fileName)
    {
        string source = AppSource.File("ViewModels", fileName);

        Assert.Contains("step.Tuplet", source);
        Assert.DoesNotContain("SnapsToGrid ? step.Tuplet", source);
    }
}
