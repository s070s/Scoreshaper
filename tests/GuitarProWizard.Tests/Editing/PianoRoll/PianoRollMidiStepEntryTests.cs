using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>Step entry from a MIDI keyboard (FR-N05, BR-GH9 to GH11, GH34) and the name of the held chord (FR-N28).</summary>
public class PianoRollMidiStepEntryTests
{
    private const int Eighth = 480;
    private const int C4 = 60;
    private const int E4 = 64;
    private const int G4 = 67;
    private const int A3 = 57;
    private const int D4 = 62;
    private const string Empty = "\\title \"T\" . :4 r r r r | r r r r | r r r r | r r r r |";

    private sealed class Rig
    {
        private readonly RollStepEntry place = new();

        public Rig()
        {
            Screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(Empty), "", SongPlace.New, [], []));
            Context = new RollKeyContext(0, 0, 0, false, Eighth, false);
            Model = RollModel.Build(Screen.Score, 0, 0);
        }

        public EditorScreen Screen { get; }

        public RollModel Model { get; private set; }

        public RollKeyContext Context { get; }

        /// <summary>Enters the chord at the step place with the cursor at the start of the song, as the roll does.</summary>
        public void Enter(IReadOnlyList<PlayedKey> chord)
        {
            long tick = place.TickFor(0);
            var edit = RollStepEntry.EnterChord(Model, Context, tick, chord);
            var result = Screen.Apply(Assert.IsType<RollChangeCommand>(edit.Command));
            Assert.True(result.Success, result.Message);
            Model = RollModel.Build(Screen.Score, 0, 0);
            place.Entered(0, tick + RollStepEntry.StepTicks(Context));
        }

        public void Rest() => place.Entered(0, RollStepEntry.TickAfterRest(RollTimeMap.From(new AlphaTab.Model.Score()), place.TickFor(0), Context));

        public string Notes() => string.Join(" ", RollKeyEdits.EditedNotes(Model).Select(note => $"{note.Start}+{note.SoundTicks}:{note.Pitch}@{note.Velocity}"));
    }

    private static MidiInputEvent On(int key, int velocity, double milliseconds) => new(MidiInputKind.NoteOn, 0, key, velocity, false, "Keys", milliseconds);

    private static MidiInputEvent Off(int key, double milliseconds) => new(MidiInputKind.NoteOff, 0, key, 0, false, "Keys", milliseconds);

    private static MidiInputEvent Pedal(bool isDown, double milliseconds) => new(MidiInputKind.Sustain, 0, 0, 0, isDown, "Keys", milliseconds);

    private static RollMidiStepEntry TurnedOn() => new() { IsOn = true };

    // ----- Chords -----

    [Fact]
    public void KeysPressedWithinTheWindow_AreOneChord_EnteredWhenAllAreUp_AsOneUndoStep_WithEachKeysVelocity()
    {
        var entry = TurnedOn();
        var rig = new Rig();

        Assert.Null(entry.Accept(On(C4, 80, 0)));
        Assert.Null(entry.Accept(On(E4, 91, 25)));
        Assert.Null(entry.Accept(On(G4, 102, RollMidiStepEntry.ChordWindowMilliseconds - 1)));
        Assert.Null(entry.Accept(Off(C4, 200)));
        Assert.Null(entry.Accept(Off(E4, 210)));
        var chord = entry.Accept(Off(G4, 220));

        Assert.NotNull(chord);
        rig.Enter(chord);
        Assert.Equal($"0+{Eighth}:{C4}@80 0+{Eighth}:{E4}@91 0+{Eighth}:{G4}@102", rig.Notes());
        Assert.Equal(1, rig.Screen.History.UndoSteps);
        Assert.False(entry.HasOpenChord);
    }

    [Fact]
    public void AKeyPressedAfterTheWindow_StartsANewChord_AndFinishesTheOpenOne()
    {
        var entry = TurnedOn();
        var rig = new Rig();
        entry.Accept(On(C4, 70, 0));

        var first = entry.Accept(On(E4, 90, RollMidiStepEntry.ChordWindowMilliseconds));
        Assert.Equal([new PlayedKey(C4, 70)], first);
        rig.Enter(first!);
        entry.Accept(Off(C4, 300));
        var second = entry.Accept(Off(E4, 310));
        rig.Enter(second!);

        Assert.Equal($"0+{Eighth}:{C4}@70 {Eighth}+{Eighth}:{E4}@90", rig.Notes());
        Assert.Equal(2, rig.Screen.History.UndoSteps);
    }

    [Fact]
    public void ASingleHeldKey_IsEnteredWhenTheWindowHasClosed_NotWhenItIsLetGo()
    {
        var entry = TurnedOn();
        entry.Accept(On(C4, 64, 0));

        var chord = entry.Flush();

        Assert.Equal([new PlayedKey(C4, 64)], chord);
        Assert.Null(entry.Accept(Off(C4, 900)));
        Assert.Null(entry.Flush());
    }

    [Fact]
    public void TwoSeparateNotes_AreTwoUndoSteps_OneStepApart()
    {
        var entry = TurnedOn();
        var rig = new Rig();

        entry.Accept(On(C4, 100, 0));
        rig.Enter(entry.Accept(Off(C4, 120))!);
        entry.Accept(On(D4, 55, 400));
        rig.Enter(entry.Accept(Off(D4, 520))!);

        Assert.Equal($"0+{Eighth}:{C4}@100 {Eighth}+{Eighth}:{D4}@55", rig.Notes());
        Assert.Equal(2, rig.Screen.History.UndoSteps);
    }

    // ----- Rests and the pedal -----

    [Fact]
    public void ARest_EntersTheOpenChordAndMovesOneStepOnWithNoNote()
    {
        var entry = TurnedOn();
        var rig = new Rig();
        entry.Accept(On(C4, 100, 0));

        rig.Enter(entry.Flush()!);
        rig.Rest();
        entry.Accept(On(D4, 100, 600));
        rig.Enter(entry.Flush()!);

        Assert.Equal($"0+{Eighth}:{C4}@100 {2 * Eighth}+{Eighth}:{D4}@100", rig.Notes());
        Assert.Equal(2, rig.Screen.History.UndoSteps);
    }

    [Fact]
    public void TheSustainPedal_IsIgnored_AndNeverMakesOrFinishesAChord()
    {
        var entry = TurnedOn();
        entry.Accept(On(C4, 100, 0));

        Assert.Null(entry.Accept(Pedal(isDown: true, 10)));
        Assert.Null(entry.Accept(Pedal(isDown: false, 20)));
        Assert.True(entry.HasOpenChord);
        Assert.Equal([new PlayedKey(C4, 100)], entry.Flush());

        Assert.Null(entry.Accept(Pedal(isDown: true, 500)));
        Assert.False(entry.HasOpenChord);
    }

    [Fact]
    public void WithEntryOff_NothingIsCollected_ButHeldKeysAreStillTracked()
    {
        var entry = new RollMidiStepEntry();

        Assert.Null(entry.Accept(On(C4, 100, 0)));
        Assert.False(entry.HasOpenChord);
        Assert.Equal(1, entry.Held.Count);
        entry.Accept(Off(C4, 50));
        Assert.Equal(0, entry.Held.Count);
    }

    // ----- FR-N28: the name of the held chord -----

    [Fact]
    public void HeldKeys_NameTheChord_AndNothingForOneKey()
    {
        var held = new RollHeldKeys();
        held.Press(C4);
        Assert.Equal("", held.ChordName([]));
        held.Press(E4);
        held.Press(G4);
        Assert.Equal("C", held.ChordName([]));

        held.Release(C4);
        held.Release(E4);
        held.Release(G4);
        Assert.Equal("", held.ChordName([]));
        held.Press(A3);
        held.Press(C4);
        held.Press(E4);
        Assert.Equal("Am", held.ChordName([]));
    }

    [Fact]
    public void HeldKeys_JoinTheComputerKeyboardsHeldKeys_AndSpellWithFlatsInAFlatKey()
    {
        var held = new RollHeldKeys();
        held.Press(C4);

        Assert.Equal("C", held.ChordName([E4, G4]));
        Assert.Equal("Bb", new RollHeldKeys().ChordName([58, D4, 65], keySignature: -2));
    }

    [Fact]
    public void StepEntry_OnATripletGrid_WritesOneTripletGroup()
    {
        const int TripletStep = 320;
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(Empty), "", SongPlace.New, [], []));
        var context = new RollKeyContext(0, 0, 0, false, TripletStep, new GridTuplet(3, 2));

        for (int step = 0; step < 3; step++)
        {
            var edit = RollStepEntry.EnterChord(RollModel.Build(screen.Score, 0, 0), context, step * TripletStep, [new PlayedKey(C4, 90)]);
            Assert.True(screen.Apply(Assert.IsType<RollChangeCommand>(edit.Command)).Success);
        }

        var notes = RollKeyEdits.EditedNotes(RollModel.Build(screen.Score, 0, 0)).ToList();
        Assert.Equal([(0L, 0L), (320L, 320L), (640L, 640L)], notes.Select(note => (note.Start, note.WrittenStart)));
        Assert.All(notes, note => Assert.True(note.InTuplet));
    }
}
