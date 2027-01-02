using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Midi;
using GuitarProWizard.Core.Music;
using Melanchall.DryWetMidi.Core;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>The computer keyboard as a piano, step entry, and MIDI files into the roll (FR-N01, N02, N03, N21, N22, N29, N30).</summary>
public class PianoRollInputTests
{
    private const int Bar = 3840;
    private const int Quarter = 960;
    private const int Eighth = 480;
    private const int C3 = 48;
    private const int C4 = 60;
    private const string Header = "\\title \"T\" . ";
    private const string Empty = Header + ":4 r r r r | r r r r | r r r r | r r r r |";
    private const string OneNote = Header + ":4 r 3.5 r r | r r r r | r r r r | r r r r |";
    private static readonly int[] MergedVelocities = [80, 110];
    private const string Drums = Header + "\\track \"Drums\" \\instrument percussion :4 36 38 42 49 | r r r r | r r r r | r r r r |";

    private sealed class Rig
    {
        public Rig(string alphaTex, bool isDrumStaff = false)
        {
            Screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], []));
            Context = new RollKeyContext(0, 0, 0, isDrumStaff, Eighth, false);
            Model = RollModel.Build(Screen.Score, 0, 0);
        }

        public EditorScreen Screen { get; }

        public RollModel Model { get; private set; }

        public RollKeyContext Context { get; }

        /// <summary>Applies the edit's command the way the Editor does (one undo step) and reads the model again.</summary>
        public void Apply(RollKeyEdit edit)
        {
            var command = Assert.IsType<RollChangeCommand>(edit.Command);
            var result = Screen.Apply(command);
            Assert.True(result.Success, result.Message);
            Model = RollModel.Build(Screen.Score, 0, 0);
        }

        public string Notes() => string.Join(" ", RollKeyEdits.EditedNotes(Model).Select(note => $"{note.Start}+{note.SoundTicks}:{note.Pitch}"));
    }

    // ----- FR-N01: the key map -----

    [Fact]
    public void PianoKeys_AreTwoOctavesOfDistinctPitchesFromTheStartingOctave()
    {
        const string lowestFirst = "ZSXDCVGBHNJMQ2W3ER5T6Y7U";
        var pitches = lowestFirst.Select(key => RollComputerKeyboard.PitchOf(key.ToString(), RollComputerKeyboard.DefaultOctave)!.Value).ToList();

        Assert.Equal(RollComputerKeyboard.KeyCount, pitches.Count);
        Assert.Equal(Enumerable.Range(C3, 24), pitches);
    }

    [Theory]
    [InlineData("Z", 48)]
    [InlineData("S", 49)]
    [InlineData("M", 59)]
    [InlineData("Q", 60)]
    [InlineData("D2", 61)]
    [InlineData("U", 71)]
    public void PitchOf_GivesTheKeysNote_InTheStartingOctaveC3(string key, int pitch)
    {
        Assert.Equal(pitch, RollComputerKeyboard.PitchOf(key, RollComputerKeyboard.DefaultOctave));
    }

    [Theory]
    [InlineData("A")]
    [InlineData("Space")]
    [InlineData("D1")]
    [InlineData("OemMinus")]
    public void PitchOf_AKeyOutsideTheTwoOctaves_IsNoNote(string key)
    {
        Assert.False(RollComputerKeyboard.IsPianoKey(key));
        Assert.Null(RollComputerKeyboard.PitchOf(key, RollComputerKeyboard.DefaultOctave));
    }

    // ----- FR-N02: octave keys -----

    [Fact]
    public void ShiftOctave_MovesEveryKeyByTwelveSemitones()
    {
        var keyboard = new RollComputerKeyboard();

        Assert.True(keyboard.ShiftOctave(1));

        Assert.Equal(4, keyboard.Octave);
        Assert.Equal(C4, keyboard.KeyDown("Z"));
    }

    [Fact]
    public void ShiftOctave_StopsWhereAKeyWouldLeaveMidi()
    {
        var keyboard = new RollComputerKeyboard();
        while (keyboard.ShiftOctave(1))
        {
        }

        Assert.Equal(RollComputerKeyboard.HighestOctave, keyboard.Octave);
        Assert.True(keyboard.LowestPitch + RollComputerKeyboard.KeyCount - 1 <= RollViewport.MaxPitch);
        while (keyboard.ShiftOctave(-1))
        {
        }

        Assert.Equal(RollComputerKeyboard.LowestOctave, keyboard.Octave);
        Assert.Equal(0, keyboard.LowestPitch);
    }

    [Fact]
    public void OctaveKeys_AreRollKeysThatLeaveTheEditorsMinusAndPlusAlone()
    {
        Assert.Equal(EditorAction.RollOctaveDown, EditorKeys.Find("OemMinus", false, false, EditorKeyScope.Roll)?.Action);
        Assert.Equal(EditorAction.RollOctaveUp, EditorKeys.Find("OemPlus", false, false, EditorKeyScope.Roll)?.Action);
        Assert.Equal(EditorAction.LongerNote, EditorKeys.Find("OemMinus", false, false)?.Action);
        Assert.Equal(EditorAction.ShorterNote, EditorKeys.Find("OemPlus", false, false)?.Action);
    }

    [Fact]
    public void OctaveUpKey_IsListedAsEqualsAndAnswersToTheEqualsKeyAndTheNumberPadPlus()
    {
        Assert.Equal("=", EditorKeys.ShortcutOf(EditorAction.RollOctaveUp));
        Assert.Equal(EditorAction.RollOctaveUp, EditorKeys.Find("Add", false, false, EditorKeyScope.Roll)?.Action);
        Assert.Equal(EditorAction.RollOctaveUp, EditorKeys.Find("OemPlus", false, true, EditorKeyScope.Roll)?.Action);
    }

    // ----- FR-N29: velocity -----

    [Fact]
    public void Velocity_StartsAt100_AndIsCutToTheMidiRange()
    {
        var keyboard = new RollComputerKeyboard();
        Assert.Equal(100, keyboard.Velocity);

        keyboard.SetVelocity(0);
        Assert.Equal(1, keyboard.Velocity);

        keyboard.SetVelocity(300);
        Assert.Equal(127, keyboard.Velocity);
    }

    // ----- FR-N30: chords -----

    [Fact]
    public void KeysHeldTogether_AreOneChord_FinishedWhenTheLastKeyIsUp()
    {
        var keyboard = new RollComputerKeyboard();

        Assert.Equal(C3, keyboard.KeyDown("Z"));
        Assert.Equal(C3 + 7, keyboard.KeyDown("B"));
        Assert.Equal(C3 + 4, keyboard.KeyDown("C"));

        Assert.Null(keyboard.KeyUp("B"));
        Assert.Null(keyboard.KeyUp("Z"));
        Assert.Equal(new[] { C3, C3 + 4, C3 + 7 }, keyboard.KeyUp("C"));
    }

    [Fact]
    public void AHeldKey_NamesItsPitchUntilItGoesUp_EvenAfterTheOctaveMoved()
    {
        var keyboard = new RollComputerKeyboard();
        keyboard.KeyDown("Z");
        keyboard.ShiftOctave(1);

        Assert.Equal(C3, keyboard.HeldPitchOf("Z"));
        Assert.Null(keyboard.HeldPitchOf("X"));
        keyboard.KeyUp("Z");
        Assert.Null(keyboard.HeldPitchOf("Z"));
    }

    [Fact]
    public void AKeyThatIsAlreadyDown_PlaysNothingAgain_SoTheRepeatOfAHeldKeyIsQuiet()
    {
        var keyboard = new RollComputerKeyboard();
        keyboard.KeyDown("Z");

        Assert.Null(keyboard.KeyDown("Z"));
        Assert.Equal(new[] { C3 }, keyboard.KeyUp("Z"));
    }

    [Fact]
    public void AKeyThatWasPressedAlone_IsAChordOfOne()
    {
        var keyboard = new RollComputerKeyboard();
        keyboard.KeyDown("Q");

        Assert.Equal(new[] { C4 }, keyboard.KeyUp("Q"));
        Assert.Null(keyboard.KeyUp("Q"));
    }

    [Fact]
    public void ChangingTheOctaveWhileAKeyIsHeld_KeepsThatKeysPitch()
    {
        var keyboard = new RollComputerKeyboard();
        keyboard.KeyDown("Z");
        keyboard.ShiftOctave(1);
        keyboard.KeyDown("C");

        Assert.Null(keyboard.KeyUp("Z"));
        Assert.Equal(new[] { C3, C4 + 4 }, keyboard.KeyUp("C"));
    }

    [Fact]
    public void ReleaseAll_ForgetsHeldKeys_SoNoHalfChordIsEntered()
    {
        var keyboard = new RollComputerKeyboard();
        keyboard.KeyDown("Z");
        keyboard.KeyDown("C");

        keyboard.ReleaseAll();

        Assert.Empty(keyboard.HeldPitches);
        Assert.Null(keyboard.KeyUp("Z"));
        Assert.Null(keyboard.KeyUp("C"));
    }

    // ----- FR-N03: step entry -----

    [Fact]
    public void EnterChord_AddsANoteOfTheGridStepAtTheCursor_WithTheKeyboardsVelocity_AsOneExactUndoStep()
    {
        var rig = new Rig(Empty);
        var before = EditTestHelper.SavedContent(rig.Screen.Score);

        rig.Apply(RollStepEntry.EnterChord(rig.Model, rig.Context, Quarter, [C4], velocity: 90));

        Assert.Equal($"{Quarter}+{Eighth}:{C4}", rig.Notes());
        Assert.Equal(90, RollKeyEdits.EditedNotes(rig.Model).Single().Velocity);
        Assert.Equal(1, rig.Screen.History.UndoSteps);
        rig.Screen.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(rig.Screen.Score));
    }

    [Fact]
    public void StepPlace_FollowsTheLastChordWhileTheCursorStays_AndTheCursorWhenItMoved()
    {
        var entry = new RollStepEntry();
        Assert.Equal(Quarter, entry.TickFor(Quarter));

        entry.Entered(cursorTickNow: Quarter, nextChordTick: Quarter + Eighth);

        Assert.Equal(Quarter + Eighth, entry.TickFor(Quarter));
        Assert.Equal(2 * Quarter, entry.TickFor(2 * Quarter));
        entry.Reset();
        Assert.Equal(Quarter, entry.TickFor(Quarter));
    }

    [Fact]
    public void KeysPlayedOneAfterAnother_GoOneGridStepOnEachTime_OneUndoStepEach()
    {
        var rig = new Rig(Empty);
        var entry = new RollStepEntry();
        long cursor = 0;
        int[][] played = [[C4], [C4 + 2], [C4 + 4, C4 + 7, C4 - 12]];

        foreach (var chord in played)
        {
            long tick = entry.TickFor(cursor);
            rig.Apply(RollStepEntry.EnterChord(rig.Model, rig.Context, tick, chord, velocity: 100));
            entry.Entered(cursor, tick + RollStepEntry.StepTicks(rig.Context));
        }

        Assert.Equal($"0+{Eighth}:{C4} {Eighth}+{Eighth}:{C4 + 2} {2 * Eighth}+{Eighth}:{C4 - 12} {2 * Eighth}+{Eighth}:{C4 + 4} {2 * Eighth}+{Eighth}:{C4 + 7}", rig.Notes());
        Assert.Equal(3, rig.Screen.History.UndoSteps);
    }

    [Fact]
    public void AChord_IsOneUndoStep_ThatTakesAllItsNotesOut()
    {
        var rig = new Rig(Empty);
        var before = EditTestHelper.SavedContent(rig.Screen.Score);

        rig.Apply(RollStepEntry.EnterChord(rig.Model, rig.Context, 0, [C4, C4 + 4, C4 + 7], velocity: 100));

        Assert.Equal(3, RollKeyEdits.EditedNotes(rig.Model).Count);
        Assert.Equal(1, rig.Screen.History.UndoSteps);
        rig.Screen.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(rig.Screen.Score));
    }

    [Fact]
    public void AChord_LeavesOutAPitchThatAlreadySoundsThere_AndIsRefusedWhenAllAreThere()
    {
        var rig = new Rig(OneNote);
        int existing = RollKeyEdits.EditedNotes(rig.Model).Single().Pitch;

        rig.Apply(RollStepEntry.EnterChord(rig.Model, rig.Context, Quarter, [existing, C4], velocity: 100));
        Assert.Equal(2, RollKeyEdits.EditedNotes(rig.Model).Count);

        var allThere = RollStepEntry.EnterChord(rig.Model, rig.Context, Quarter, [existing], velocity: 100);
        Assert.Null(allThere.Command);
        Assert.Equal("These notes are already there.", allThere.Message);
    }

    [Fact]
    public void EnterChord_OnADrumTrack_IsRefusedInPlainWords()
    {
        var rig = new Rig(Drums, isDrumStaff: true);

        var edit = RollStepEntry.EnterChord(rig.Model, rig.Context, 0, [C4], velocity: 100);

        Assert.Null(edit.Command);
        Assert.Contains("not drums", edit.Message, StringComparison.Ordinal);
    }

    private static RollKeyEdit EnterDrums(Rig rig, long tick, RollKeySource source, params (int Key, int Velocity)[] keys) =>
        RollStepEntry.EnterChord(
            rig.Model, rig.Context, tick, [.. keys.Select(key => new PlayedKey(key.Key, key.Velocity))], source, rig.Screen.Score.Tracks[0].Staves[0]);

    private static string HitsAt(Rig rig, int bar) => string.Join(" ", rig.Screen.Score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[0].Notes
        .Select(note => $"{MusicReader.SoundingPitch(note)}:{NotePerformances.Get(note)?.Velocity}").Order(StringComparer.Ordinal));

    [Fact]
    public void EnterChord_FromAMidiKeyboardOnADrumTrack_AddsTheHitsOfOneStep_AsOneUndoStep()
    {
        var rig = new Rig(Drums, isDrumStaff: true);
        var before = EditTestHelper.SavedContent(rig.Screen.Score);

        rig.Apply(EnterDrums(rig, Bar, RollKeySource.MidiKeyboard, (36, 70), (42, 100)));

        Assert.Equal("36:70 42:100", HitsAt(rig, 1));
        Assert.Equal(1, rig.Screen.History.UndoSteps);
        rig.Screen.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(rig.Screen.Score));
    }

    [Fact]
    public void EnterChord_FromAMidiKeyboardOnADrumTrack_LeavesOutAHitThatIsThere()
    {
        var rig = new Rig(Drums, isDrumStaff: true);

        rig.Apply(EnterDrums(rig, 0, RollKeySource.MidiKeyboard, (36, 70), (42, 100)));

        Assert.Equal(2, rig.Screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes.Count);
    }

    [Theory]
    [InlineData("MIDI key 58 is not a drum of this track, so nothing was entered.", new[] { 36, 58 })]
    [InlineData("MIDI keys 57, 58 are not drums of this track, so nothing was entered.", new[] { 57, 58 })]
    public void EnterChord_FromAMidiKeyboard_WithAKeyTheKitDoesNotHave_IsRefusedByNumber(string sentence, int[] keys)
    {
        var rig = new Rig(Drums, isDrumStaff: true);

        var edit = EnterDrums(rig, Bar, RollKeySource.MidiKeyboard, [.. keys.Select(key => (key, 90))]);

        Assert.Null(edit.Command);
        Assert.Equal(sentence, edit.Message);
    }

    [Fact]
    public void EnterChord_FromTheChordLibraryOnADrumTrack_SaysWhereAChordGoes()
    {
        var rig = new Rig(Drums, isDrumStaff: true);

        var edit = EnterDrums(rig, Bar, RollKeySource.ChordLibrary, (C4, 90));

        Assert.Null(edit.Command);
        Assert.Equal("A chord goes into a track that is not drums.", edit.Message);
    }

    [Fact]
    public void EnterChord_AfterTheLastBar_AddsTheBarItNeeds_AndUndoTakesThemBothAway()
    {
        var rig = new Rig(Empty);
        var before = EditTestHelper.SavedContent(rig.Screen.Score);

        rig.Apply(RollStepEntry.EnterChord(rig.Model, rig.Context, 4 * Bar, [C4], velocity: 100));

        Assert.Equal(5, rig.Screen.Score.MasterBars.Count);
        Assert.Equal($"{4 * Bar}+{Eighth}:{C4}", rig.Notes());
        rig.Screen.Undo();
        Assert.Equal(4, rig.Screen.Score.MasterBars.Count);
        Assert.Equal(before, EditTestHelper.SavedContent(rig.Screen.Score));
    }

    [Fact]
    public void StepTicks_IsTheGridStep_AndASixteenthWhenTheRollHasNone()
    {
        Assert.Equal(Eighth, RollStepEntry.StepTicks(new RollKeyContext(0, 0, 0, false, Eighth, false)));
        Assert.Equal(240, RollStepEntry.StepTicks(new RollKeyContext(0, 0, 0, false, 0, false)));
    }

    // ----- FR-N21, N22: MIDI files -----

    private static MidiSong Song(int ticksPerQuarter, params (long Start, long End, int Pitch, int Velocity)[][] parts)
    {
        var song = new MidiSong { TicksPerQuarter = ticksPerQuarter };
        foreach (var notes in parts)
        {
            var part = new MidiPart { Name = "Part" };
            part.Notes.AddRange(notes.Select(note => new MidiNote(note.Start, note.End, note.Pitch, note.Velocity)));
            song.Parts.Add(part);
        }

        return song;
    }

    [Fact]
    public void Merge_AddsTheNotesAtTheirOwnTime_InTheRollsTicks_WithTheirVelocity_AsOneExactUndoStep()
    {
        var rig = new Rig(Empty);
        var before = EditTestHelper.SavedContent(rig.Screen.Score);
        var song = Song(480, [(0, 480, 60, 80), (480, 960, 62, 110)]);

        rig.Apply(RollMidiImport.Merge(rig.Model, rig.Context, song, rig.Screen.Score));

        Assert.Equal($"0+{Quarter}:60 {Quarter}+{Quarter}:62", rig.Notes());
        Assert.Equal(MergedVelocities, RollKeyEdits.EditedNotes(rig.Model).Select(note => note.Velocity).ToArray());
        Assert.Equal(1, rig.Screen.History.UndoSteps);
        rig.Screen.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(rig.Screen.Score));
    }

    [Fact]
    public void Merge_PutsStartsAndLengthsOnTheGrid()
    {
        var rig = new Rig(Empty);
        var song = Song(960, [(100, 700, 60, 64), (1000, 1100, 64, 64)]);

        rig.Apply(RollMidiImport.Merge(rig.Model, rig.Context, song, rig.Screen.Score));

        Assert.Equal($"0+{Eighth}:60 {Quarter}+{Eighth}:64", rig.Notes());
    }

    [Fact]
    public void Merge_TakesEveryPartOfTheFile_ButDrop_OnlyTheFirst()
    {
        var song = Song(960, [(0, 960, 60, 64)], [(0, 960, 67, 64)]);
        var merged = new Rig(Empty);
        var dropped = new Rig(Empty);

        merged.Apply(RollMidiImport.Merge(merged.Model, merged.Context, song, merged.Screen.Score));
        dropped.Apply(RollMidiImport.Drop(dropped.Model, dropped.Context, song, 0));

        Assert.Equal($"0+{Quarter}:60 0+{Quarter}:67", merged.Notes());
        Assert.Equal($"0+{Quarter}:60", dropped.Notes());
    }

    [Fact]
    public void Drop_PutsTheFirstNoteAtTheDropPoint_AndKeepsTheSpacingOfTheOthers()
    {
        var rig = new Rig(Empty);
        var song = Song(960, [(960, 1440, 60, 64), (1920, 2400, 64, 64)]);

        rig.Apply(RollMidiImport.Drop(rig.Model, rig.Context, song, Bar));

        Assert.Equal($"{Bar}+{Eighth}:60 {Bar + Quarter}+{Eighth}:64", rig.Notes());
        Assert.Equal(1, rig.Screen.History.UndoSteps);
    }

    [Fact]
    public void Drop_PastTheLastBar_AddsBars_AndOneUndoTakesThemAway()
    {
        var rig = new Rig(Empty);
        var before = EditTestHelper.SavedContent(rig.Screen.Score);

        rig.Apply(RollMidiImport.Drop(rig.Model, rig.Context, Song(960, [(0, 960, 60, 64)]), 4 * Bar));

        Assert.Equal(5, rig.Screen.Score.MasterBars.Count);
        rig.Screen.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(rig.Screen.Score));
    }

    [Fact]
    public void Merge_LeavesOutNotesThatAreThere_AndIsRefusedWhenNothingIsNew()
    {
        var rig = new Rig(OneNote);
        int existing = RollKeyEdits.EditedNotes(rig.Model).Single().Pitch;
        var song = Song(960, [(Quarter, 2 * Quarter, existing, 64)]);

        var edit = RollMidiImport.Merge(rig.Model, rig.Context, song, rig.Screen.Score);

        Assert.Null(edit.Command);
        Assert.Equal("These notes are already in the track.", edit.Message);
    }

    [Fact]
    public void Merge_OfAFlam_KeepsTheLoudHit()
    {
        var rig = new Rig(Drums, isDrumStaff: true);
        var song = new MidiSong { TicksPerQuarter = 480 };
        var drums = new MidiPart { IsDrums = true };
        drums.Notes.AddRange([new MidiNote(1901, 1911, 38, 30), new MidiNote(1920, 1930, 38, 115)]);
        song.Parts.Add(drums);

        rig.Apply(RollMidiImport.Merge(rig.Model, rig.Context, song, rig.Screen.Score));

        var added = Assert.Single(RollKeyEdits.EditedNotes(rig.Model), note => note.Start == Bar);
        Assert.Equal(115, added.Velocity);
    }

    [Fact]
    public void Merge_OnASongWithNoNotesForThisKindOfTrack_IsRefusedInPlainWords()
    {
        var pitchedRig = new Rig(Empty);
        var drumSong = new MidiSong { TicksPerQuarter = 960 };
        var drumPart = new MidiPart { IsDrums = true };
        drumPart.Notes.Add(new MidiNote(0, 960, 38));
        drumSong.Parts.Add(drumPart);

        Assert.Equal("This MIDI file has no notes for this track.", RollMidiImport.Merge(pitchedRig.Model, pitchedRig.Context, drumSong, pitchedRig.Screen.Score).Message);
    }

    [Fact]
    public void Read_AFileThatIsNoMidiFile_GivesAPlainSentenceAndNoSong()
    {
        string path = Path.Combine(Path.GetTempPath(), $"roll-input-{Guid.NewGuid():N}.mid");
        File.WriteAllText(path, "this is not a MIDI file");
        try
        {
            var read = RollMidiImport.Read(path);

            Assert.Null(read.Song);
            Assert.StartsWith(Path.GetFileName(path) + ": ", read.Problem, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Read_ARealMidiFile_GivesItsNotes()
    {
        string path = Path.Combine(Path.GetTempPath(), $"roll-input-{Guid.NewGuid():N}.mid");
        var file = new MidiFile(new TrackChunk(
            new NoteOnEvent((Melanchall.DryWetMidi.Common.SevenBitNumber)60, (Melanchall.DryWetMidi.Common.SevenBitNumber)90) { DeltaTime = 0 },
            new NoteOffEvent((Melanchall.DryWetMidi.Common.SevenBitNumber)60, (Melanchall.DryWetMidi.Common.SevenBitNumber)0) { DeltaTime = 480 }))
        {
            TimeDivision = new TicksPerQuarterNoteTimeDivision(480),
        };
        file.Write(path);
        try
        {
            var read = RollMidiImport.Read(path);

            var note = Assert.Single(Assert.Single(read.Song!.Parts).Notes);
            Assert.Equal((0L, 480L, 60, 90), (note.StartTick, note.EndTick, note.Pitch, note.Velocity));
            Assert.True(RollMidiImport.HasMidiEnding(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    // ----- The tools -----

    private sealed class FakeRoll : IRollViewHost
    {
        public int PianoToggles { get; private set; }

        public int EntryToggles { get; private set; }

        public int Merges { get; private set; }

        public List<int> Velocities { get; } = [];

        public EditResult ToggleComputerKeyboard()
        {
            PianoToggles++;
            return EditResult.Done([]);
        }

        public EditResult ToggleKeyboardEntry()
        {
            EntryToggles++;
            return EditResult.Done([]);
        }

        public EditResult SetKeyboardVelocity(int velocity)
        {
            Velocities.Add(velocity);
            return EditResult.Done([]);
        }

        public EditResult MergeMidiFile()
        {
            Merges++;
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

    private static EditResult RunTool(EditorScreen screen, string id, ToolValues values) => EditorTools.Registry.ForId(id)!.Run(screen, values);

    [Fact]
    public void TheKeyboardAndMergeTools_RunThroughTheRoll_WithoutAKey()
    {
        var rig = new Rig(Empty);
        var roll = new FakeRoll();
        rig.Screen.RollView = roll;

        RunTool(rig.Screen, "computer-keyboard-piano", new ToolValues());
        RunTool(rig.Screen, "computer-keyboard-entry", new ToolValues());
        RunTool(rig.Screen, "merge-midi", new ToolValues());
        RunTool(rig.Screen, "computer-keyboard-velocity", ToolValues.Defaults(RollViewTools.KeyboardVelocityFields).With(RollViewTools.KeyboardVelocityKey, "70"));

        Assert.Equal((1, 1, 1), (roll.PianoToggles, roll.EntryToggles, roll.Merges));
        Assert.Equal([70], roll.Velocities);
        Assert.All(
            new[] { EditorAction.ComputerKeyboardPiano, EditorAction.ComputerKeyboardStepEntry, EditorAction.ComputerKeyboardVelocity, EditorAction.MergeMidi },
            action => Assert.Equal("", EditorKeys.ShortcutOf(action)));
    }

    [Fact]
    public void TheKeyboardTools_WithoutARoll_SayWhyAndChangeNothing()
    {
        var rig = new Rig(Empty);

        var result = RunTool(rig.Screen, "computer-keyboard-piano", new ToolValues());

        Assert.False(result.Success);
        Assert.Equal("Show the piano roll first (F3).", result.Message);
    }

    [Fact]
    public void AMergeHandsBack_TheRefusalAsItIs_OrHowManyNotesWentIn()
    {
        var refused = EditMessage.Of(RollMidiImport.AddedResult(isDone: false, "That note is too high.", 0, "song.mid", ""));
        var added = EditMessage.Of(RollMidiImport.AddedResult(isDone: true, "A note is out of range.", 3, "song.mid", ""));

        Assert.Equal(("That note is too high.", true), (refused.Text, refused.IsError));
        Assert.Equal(("A note is out of range. Added 3 notes from song.mid.", false), (added.Text, added.IsError));
    }

    // ----- Merge MIDI on a song with repeats (SS-QB12-C04-B01) -----

    // Written bars 1 to 5, played 1 2 3 2 3 4 5: written bar 4 is heard as the sixth bar.
    private const string Repeated = Header + ":4 r r r r | \\ro r r r r | \\rc 2 r r r r | r r r r | r r r r |";
    // Played 1 2 3 2 4 5: bar 3 is the first ending and bar 4 the second.
    private const string Endings = Header + ":4 r r r r | \\ro r r r r | \\ae 1 \\rc 2 r r r r | \\ae 2 r r r r | r r r r |";
    private const string ReadAsPlayed = "The file was read with the repeats written out, as the song plays.";

    private static RollKeyEdit MergeInto(Rig rig, params (long Start, int Pitch)[] notes)
    {
        var song = Song(960, [.. notes.Select(note => (note.Start, note.Start + Quarter, note.Pitch, 64))]);
        var edit = RollMidiImport.Merge(rig.Model, rig.Context, song, rig.Screen.Score);
        rig.Apply(edit);
        return edit;
    }

    [Fact]
    public void Merge_OnARepeatedSong_PutsANoteBehindTheRepeatInItsWrittenBar_AndAddsNoBar()
    {
        var rig = new Rig(Repeated);

        var edit = MergeInto(rig, (5 * Bar, C4));

        Assert.Equal($"{3 * Bar}+{Quarter}:60", rig.Notes());
        Assert.Equal(5, rig.Screen.Score.MasterBars.Count);
        Assert.Equal(ReadAsPlayed, edit.Message);
    }

    [Fact]
    public void Merge_TheSameNoteInBothPasses_IsWrittenOnce_AndNothingIsLeftOut()
    {
        var rig = new Rig(Repeated);

        var edit = MergeInto(rig, (Bar, C4), (3 * Bar, C4));

        Assert.Equal($"{Bar}+{Quarter}:60", rig.Notes());
        Assert.Equal(ReadAsPlayed, edit.Message);
    }

    [Fact]
    public void Merge_OtherNotesOfALaterPass_AreLeftOutAndCounted()
    {
        var one = MergeInto(new Rig(Repeated), (Bar, C4), (3 * Bar, C4), (3 * Bar + Quarter, 64));
        var rig = new Rig(Repeated);
        var two = MergeInto(rig, (Bar, C4), (3 * Bar, 62), (3 * Bar + Quarter, 64));

        Assert.Equal($"{Bar}+{Quarter}:60", rig.Notes());
        Assert.Equal($"{ReadAsPlayed} 1 note of later repeats was different and was left out. To keep it, write the repeats out first with the preset Whole songs, repeat signs written out.", one.Message);
        Assert.Equal($"{ReadAsPlayed} 2 notes of later repeats were different and were left out. To keep them, write the repeats out first with the preset Whole songs, repeat signs written out.", two.Message);
    }

    [Fact]
    public void Merge_NotesOnlyInTheSecondPass_AreTaken()
    {
        var rig = new Rig(Repeated);

        var edit = MergeInto(rig, (3 * Bar, 67));

        Assert.Equal($"{Bar}+{Quarter}:67", rig.Notes());
        Assert.Equal(ReadAsPlayed, edit.Message);
    }

    [Fact]
    public void Merge_WithAFirstAndASecondEnding_FollowsTheOrderThatIsPlayed()
    {
        var rig = new Rig(Endings);

        MergeInto(rig, (2 * Bar, C4), (4 * Bar, 62), (5 * Bar, 64));

        Assert.Equal($"{2 * Bar}+{Quarter}:60 {3 * Bar}+{Quarter}:62 {4 * Bar}+{Quarter}:64", rig.Notes());
    }

    [Fact]
    public void Merge_BehindTheLastPlayedBar_GoesBehindTheLastWrittenBar_AtTheSameDistance()
    {
        var rig = new Rig(Repeated);

        MergeInto(rig, (7 * Bar + Quarter, C4));

        Assert.Equal($"{5 * Bar + Quarter}+{Quarter}:60", rig.Notes());
    }

    [Fact]
    public void Merge_ANoteAHairEarlyForARepeatedDownbeat_StaysWithThatDownbeat()
    {
        var rig = new Rig(Repeated);

        MergeInto(rig, (3 * Bar - 5, C4));

        Assert.Equal($"{Bar}+{Quarter}:60", rig.Notes());
    }

    [Fact]
    public void Drop_OnARepeatedSong_KeepsItsPlace_AsBefore()
    {
        var rig = new Rig(Repeated);

        rig.Apply(RollMidiImport.Drop(rig.Model, rig.Context, Song(960, [(0, 960, C4, 64), (5 * Bar, 5 * Bar + 960, 62, 64)]), 0));

        Assert.Equal($"0+{Quarter}:60 {5 * Bar}+{Quarter}:62", rig.Notes());
    }
}
