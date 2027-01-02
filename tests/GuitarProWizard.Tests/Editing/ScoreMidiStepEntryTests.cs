using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Playback;
using GuitarProWizard.Tests.Playback;

namespace GuitarProWizard.Tests.Editing;

/// <summary>
/// SS-ED4-MIDIKEY-STEP: step entry from a MIDI keyboard in the score. The keys come as fed MidiInputEvent lists (no device); the rules are RollMidiStepEntry with no
/// time window, MidiKeyEntry and EnterPlayedKeysCommand.
/// </summary>
public class ScoreMidiStepEntryTests
{
    private const string Guitar = "\\title \"T\" . \\track \"G\" :4 r r r r | r r r r |";
    private const string Piano = "\\title \"T\" . \\track \"K\" \\instrument 0 :4 r r r r | r r r r |";
    private const string Drums = "\\title \"T\" . \\track \"D\" \\instrument percussion :4 r r r r | r r r r |";
    private const string TwoTracks = "\\title \"T\" . \\track \"G\" :4 0.6 r r r | \\track \"K\" \\instrument 0 :4 r r r r |";
    private const int C3 = 48;
    private const int E3 = 52;
    private const int G3 = 55;
    private const int Kick = 36;
    private const int Snare = 38;
    private const int ClosedHiHat = 42;
    private const int Velocity = 90;

    private static EditorScreen Open(string song = Guitar) => new(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));

    private static RollMidiStepEntry TurnedOn() => new(RollMidiStepEntry.NoWindow) { IsOn = true };

    private static MidiInputEvent On(int key, double milliseconds, int velocity = Velocity) => new(MidiInputKind.NoteOn, 0, key, velocity, false, "Keys", milliseconds);

    private static MidiInputEvent Off(int key, double milliseconds) => new(MidiInputKind.NoteOff, 0, key, 0, false, "Keys", milliseconds);

    private static Beat BeatAt(EditorScreen screen, int bar, int beat, int track = 0) => screen.Score.Tracks[track].Staves[0].Bars[bar].Voices[0].Beats[beat];

    private static int[] PitchesOf(Beat beat) => [.. beat.Notes.Select(note => (int)note.RealValue).Order()];

    /// <summary>Plays the events into the entry and enters every chord it finishes, as the Editor does; returns the results of the entries.</summary>
    private static List<EditResult> Play(EditorScreen screen, RollMidiStepEntry entry, params MidiInputEvent[] events)
    {
        var results = new List<EditResult>();
        foreach (var played in events)
        {
            if (entry.Accept(played) is { } chord)
            {
                results.Add(MidiKeyEntry.EnterChord(screen, chord));
            }
        }

        return results;
    }

    [Theory]
    [InlineData(true, 2)]
    [InlineData(false, 1)]
    public void TheRestButton_AfterTheHeldChord_GivesChordThenRest_InSteps(bool isHeld, int steps)
    {
        var screen = Open();
        var entry = TurnedOn();
        if (isHeld)
        {
            Play(screen, entry, On(C3, 0), On(E3, 5), On(G3, 10));
            Assert.True(MidiKeyEntry.EnterChord(screen, entry.Flush()!).Success);
        }

        Assert.True(new EditorToolbar(screen).Rest().Success);

        Assert.Equal(steps, screen.History.UndoSteps);
        Assert.Equal(isHeld ? 3 : 0, BeatAt(screen, 0, 0).Notes.Count);
        Assert.Empty(BeatAt(screen, 0, isHeld ? 1 : 0).Notes);
    }

    // ----- Chords -----

    [Fact]
    public void KeysAfterOpenStrings_ComeAtTheFretsNearTheHandOfTheLastFrettedChord()
    {
        const int DSharp3 = 51;
        const int ASharp3 = 58;
        var screen = Open("\\title \"T\" . \\track \"G\" :4 (7.5 5.6) (x.5 x.6) r r |");
        screen.Cursor.MoveTo(BeatAt(screen, 0, 2), screen.Cursor.Kind, null, null);

        Play(screen, TurnedOn(), On(DSharp3, 0), On(ASharp3, 5), Off(DSharp3, 200), Off(ASharp3, 205));

        Assert.Equal([6, 8], BeatAt(screen, 0, 2).Notes.Select(note => (int)note.Fret).Order().ToArray());
    }

    [Fact]
    public void AChordAfterAHigherOne_ComesWithinTheStretchOfAHand()
    {
        const int F2 = 41;
        const int F3 = 53;
        var screen = Open("\\title \"T\" . \\track \"G\" :4 (5.5 7.4) r r r |");
        screen.Cursor.MoveTo(BeatAt(screen, 0, 1), screen.Cursor.Kind, null, null);

        Play(screen, TurnedOn(), On(F2, 0), On(F3, 5), Off(F2, 200), Off(F3, 205));

        Assert.Equal([1, 3], BeatAt(screen, 0, 1).Notes.Select(note => (int)note.Fret).Order().ToArray());
    }

    [Fact]
    public void KeysHeldTogether_BecomeOneChordInTheCursorsBeat_WhenEveryKeyIsUp_AndTheCursorMovesOn()
    {
        var screen = Open();
        var entry = TurnedOn();

        var results = Play(screen, entry, On(C3, 0), On(E3, 10), On(G3, 20), Off(C3, 400), Off(E3, 410));

        Assert.Empty(results);
        results = Play(screen, entry, Off(G3, 420));

        Assert.Single(results);
        Assert.True(results[0].Success, results[0].Message);
        Assert.Equal([C3, E3, G3], PitchesOf(BeatAt(screen, 0, 0)));
        Assert.Equal(Duration.Quarter, BeatAt(screen, 0, 0).Duration);
        Assert.Equal((0, 1), (screen.Cursor.Bar, screen.Cursor.Beat));
    }

    [Fact]
    public void ThereIsNoTimeWindow_KeysSecondsApartThatAreHeldTogetherAreStillOneChord()
    {
        var screen = Open();
        var entry = TurnedOn();

        Play(screen, entry, On(C3, 0), On(G3, 5000));
        Assert.True(entry.HasOpenChord);
        var results = Play(screen, entry, Off(C3, 5100), Off(G3, 5200));

        Assert.Single(results);
        Assert.Equal([C3, G3], PitchesOf(BeatAt(screen, 0, 0)));
    }

    [Fact]
    public void TwoKeysPlayedOneAfterTheOther_AreTwoBeats_EachInItsOwnUndoStep()
    {
        var screen = Open();
        var entry = TurnedOn();

        var results = Play(screen, entry, On(C3, 0), Off(C3, 100), On(E3, 200), Off(E3, 300));

        Assert.Equal(2, results.Count);
        Assert.Equal([C3], PitchesOf(BeatAt(screen, 0, 0)));
        Assert.Equal([E3], PitchesOf(BeatAt(screen, 0, 1)));
        Assert.Equal(2, screen.History.UndoSteps);
    }

    [Fact]
    public void AChord_IsOneUndoStep_AndUndoPutsTheSongBack_RedoEntersItAgain()
    {
        var screen = Open();
        var empty = EditTestHelper.SavedContent(screen.Score);
        var entry = TurnedOn();

        Play(screen, entry, On(C3, 0), On(E3, 5), On(G3, 10), Off(C3, 200), Off(E3, 205), Off(G3, 210));
        var entered = EditTestHelper.SavedContent(screen.Score);

        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.True(empty.SequenceEqual(EditTestHelper.SavedContent(screen.Score)));
        Assert.Empty(BeatAt(screen, 0, 0).Notes);
        Assert.True(screen.Redo().Success);
        Assert.True(entered.SequenceEqual(EditTestHelper.SavedContent(screen.Score)));
    }

    [Fact]
    public void TheLengthBoxDecidesTheLength_AsForATypedNote()
    {
        var screen = Open();
        Assert.True(screen.Entry.SetLength(Duration.Eighth).Success);

        Play(screen, TurnedOn(), On(C3, 0), Off(C3, 100));

        Assert.Equal(Duration.Eighth, BeatAt(screen, 0, 0).Duration);
        Assert.Equal([C3], PitchesOf(BeatAt(screen, 0, 0)));
    }

    [Fact]
    public void AtTheEndOfTheSong_TheNextChordAddsABarInEveryTrack()
    {
        var screen = Open(TwoTracks);
        var entry = TurnedOn();
        screen.Cursor.LastItem();
        screen.Cursor.NextBeat();
        Assert.True(screen.Cursor.IsAtEnd);
        int barsBefore = screen.Score.MasterBars.Count;

        var results = Play(screen, entry, On(C3, 0), Off(C3, 100));

        Assert.True(results[0].Success, results[0].Message);
        Assert.Equal(barsBefore + 1, screen.Score.MasterBars.Count);
        Assert.All(screen.Score.Tracks, track => Assert.Equal(barsBefore + 1, track.Staves[0].Bars.Count));
        Assert.Equal([C3], PitchesOf(BeatAt(screen, barsBefore, 0)));
    }

    [Fact]
    public void KeysAreOnlyTrackedNotEntered_WhileEntryIsOff()
    {
        var screen = Open();
        var entry = new RollMidiStepEntry(RollMidiStepEntry.NoWindow);

        var results = Play(screen, entry, On(C3, 0), Off(C3, 100));

        Assert.Empty(results);
        Assert.Empty(BeatAt(screen, 0, 0).Notes);
        Assert.Equal(0, entry.Held.Count);
    }

    [Fact]
    public void TheSustainPedal_IsIgnored()
    {
        var screen = Open();
        var entry = TurnedOn();

        var results = Play(screen, entry, PedalEvents.Down(0), On(C3, 10), Off(C3, 100), PedalEvents.Up(200));

        Assert.Single(results);
        Assert.Equal([C3], PitchesOf(BeatAt(screen, 0, 0)));
        Assert.Equal(1, screen.History.UndoSteps);
    }

    // ----- Rests -----

    [Fact]
    public void ARest_BetweenTwoNotes_LeavesAnEmptyBeat_AndTheChordHeldWhenRIsPressedIsEnteredFirst()
    {
        var screen = Open();
        var entry = TurnedOn();

        Play(screen, entry, On(C3, 0), Off(C3, 100));
        Assert.True(screen.Finish(screen.Entry.EnterRest()).Success);
        Play(screen, entry, On(E3, 300), On(G3, 310));

        // R is pressed with two keys still down: the chord so far is entered, then the rest.
        var held = entry.Flush();
        Assert.NotNull(held);
        Assert.True(MidiKeyEntry.EnterChord(screen, held).Success);
        Assert.True(screen.Finish(screen.Entry.EnterRest()).Success);
        var afterRelease = Play(screen, entry, Off(E3, 500), Off(G3, 510));

        Assert.Empty(afterRelease);
        Assert.Equal([C3], PitchesOf(BeatAt(screen, 0, 0)));
        Assert.Empty(BeatAt(screen, 0, 1).Notes);
        Assert.Equal([E3, G3], PitchesOf(BeatAt(screen, 0, 2)));
        Assert.Empty(BeatAt(screen, 0, 3).Notes);
    }

    // ----- Strings -----

    [Fact]
    public void OnAGuitarTrack_EveryKeyLandsOnAFreeStringAtExactlyItsPitch()
    {
        var screen = Open();
        int[] keys = [40, 47, 52, 56, 59, 64];

        Play(screen, TurnedOn(), [.. keys.Select(key => On(key, 0)), .. keys.Select(key => Off(key, 100))]);

        var beat = BeatAt(screen, 0, 0);
        Assert.Equal(keys, PitchesOf(beat));
        Assert.Equal(keys.Length, beat.Notes.Select(note => (int)note.String).Distinct().Count());
    }

    [Theory]
    [InlineData("\\tuning E4 B3 G3 D3 A2 D2", 0)]
    [InlineData("\\tuning E4 B3 G3 D3 A2 E2", 3)]
    [InlineData("\\tuning E4 B3 G3 D3 A2 E2 B1", 0)]
    [InlineData("\\instrument 33 \\tuning G2 D2 A1 E1", 0)]
    [InlineData("\\instrument 33 \\tuning G2 D2 A1 E1", 2)]
    public void EveryPitchOfTheTracksRange_IsEnteredAtExactlyThatPitch_InEveryTuningAndCapo(string setup, int capo)
    {
        var screen = Open($"\\title \"T\" . \\track \"G\" {setup} :4 r r r r | r r r r |");
        var staff = screen.Score.Tracks[0].Staves[0];
        staff.Capo = capo;
        var entry = TurnedOn();
        int lowest = (int)staff.Tuning.Min() + capo;
        int highest = (int)staff.Tuning.Max() + capo + 20;

        for (int pitch = lowest; pitch <= highest; pitch++)
        {
            screen.Cursor.FirstItem();
            var results = Play(screen, entry, On(pitch, 0), Off(pitch, 50));
            Assert.True(results[0].Success, $"{pitch}: {results[0].Message}");
            Assert.Equal([pitch], PitchesOf(BeatAt(screen, 0, 0)));
        }
    }

    [Fact]
    public void AKeyNoStringCanPlay_RefusesTheWholeChord_WithAPlainSentence_AndTheSongStaysAsItWas()
    {
        var screen = Open();
        var before = EditTestHelper.SavedContent(screen.Score);
        var entry = TurnedOn();

        // 20 is below the lowest string; 100 is above the highest fret of the highest string.
        var results = Play(screen, entry, On(C3, 0), On(20, 5), On(100, 10), Off(C3, 100), Off(20, 105), Off(100, 110));

        Assert.Single(results);
        Assert.False(results[0].Success);
        Assert.Contains("G#0", results[0].Message);
        Assert.Contains("E7", results[0].Message);
        Assert.Contains("cannot be played on a free string of this track, so nothing was entered", results[0].Message);
        Assert.True(before.SequenceEqual(EditTestHelper.SavedContent(screen.Score)));
        Assert.Equal(0, screen.History.UndoSteps);
        Assert.Equal((0, 0), (screen.Cursor.Bar, screen.Cursor.Beat));
    }

    [Fact]
    public void ASingleKeyNoStringCanPlay_IsRefusedByName()
    {
        var screen = Open();

        var results = Play(screen, TurnedOn(), On(20, 0), Off(20, 50));

        Assert.False(results[0].Success);
        Assert.StartsWith("The note G#0 cannot be played", results[0].Message);
    }

    [Fact]
    public void AChordWithMoreKeysThanStrings_IsRefused_NotEnteredWithAWrongPitch()
    {
        var screen = Open();
        int[] keys = [40, 41, 42, 43, 44, 45, 46];

        var results = Play(screen, TurnedOn(), [.. keys.Select(key => On(key, 0)), .. keys.Select(key => Off(key, 100))]);

        Assert.False(results[0].Success);
        Assert.Empty(BeatAt(screen, 0, 0).Notes);
    }

    // ----- Velocity -----

    [Fact]
    public void EachNoteKeepsTheVelocityOfItsKey_AndTheBeatTheNearestDynamic()
    {
        var screen = Open();

        Play(screen, TurnedOn(), On(C3, 0, velocity: 40), On(E3, 5, velocity: 120), Off(C3, 100), Off(E3, 110));

        var beat = BeatAt(screen, 0, 0);
        var low = beat.Notes.Single(note => (int)note.RealValue == C3);
        var high = beat.Notes.Single(note => (int)note.RealValue == E3);
        Assert.Equal(40, NotePerformances.Get(low)?.Velocity);
        Assert.Equal(120, NotePerformances.Get(high)?.Velocity);
        // The loudest key decides: the nearest dynamic of 120 is fff, on the beat and on every note.
        Assert.Equal(DynamicValue.FFF, beat.Dynamics);
        Assert.All(beat.Notes, note => Assert.Equal(DynamicValue.FFF, note.Dynamics));
    }

    // ----- Tracks without strings -----

    [Fact]
    public void OnAPianoTrack_TheKeysAreWrittenPitches()
    {
        var screen = Open(Piano);

        var results = Play(screen, TurnedOn(), On(C3, 0), On(E3, 5), On(G3, 10), Off(C3, 100), Off(E3, 105), Off(G3, 110));

        Assert.True(results[0].Success, results[0].Message);
        Assert.Equal([C3, E3, G3], PitchesOf(BeatAt(screen, 0, 0)));
    }

    // ----- Drums -----

    [Fact]
    public void OnADrumTrack_TheKeysAreGeneralMidiDrums_EnteredIntoTheLinesOfTheKit()
    {
        var screen = Open(Drums);

        var results = Play(screen, TurnedOn(), On(Kick, 0), On(Snare, 5), Off(Kick, 100), Off(Snare, 105));

        Assert.True(results[0].Success, results[0].Message);
        Assert.Equal([Kick, Snare], BeatAt(screen, 0, 0).Notes.Select(MusicReader.SoundingPitch).Order());
        Assert.Equal((0, 1), (screen.Cursor.Bar, screen.Cursor.Beat));
        Assert.Equal(1, screen.History.UndoSteps);
    }

    [Fact]
    public void OnADrumTrack_AKeyTheKitDoesNotHave_RefusesTheChord_AndSaysWhich()
    {
        var screen = Open(Drums);
        var list = screen.Score.Tracks[0].PercussionArticulations;
        list.Clear();
        list.Add(new InstrumentArticulation { OutputMidiNumber = Kick });
        var before = EditTestHelper.SavedContent(screen.Score);

        var results = Play(screen, TurnedOn(), On(Kick, 0), On(Snare, 5), Off(Kick, 100), Off(Snare, 105));

        Assert.False(results[0].Success);
        Assert.Equal("MIDI key 38 is not a drum of this track, so nothing was entered.", results[0].Message);
        Assert.True(before.SequenceEqual(EditTestHelper.SavedContent(screen.Score)));
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void ADrumHit_IsOneUndoStep()
    {
        var screen = Open(Drums);
        var empty = EditTestHelper.SavedContent(screen.Score);

        Play(screen, TurnedOn(), On(Kick, 0), Off(Kick, 50));
        Assert.True(screen.Undo().Success);

        Assert.True(empty.SequenceEqual(EditTestHelper.SavedContent(screen.Score)));
    }

    // ----- The keyboard goes away -----

    [Fact]
    public void WhenTheKeyboardIsUnplugged_EveryHeldNoteIsLetGo_NoHalfChordIsEntered_AndTheLineSaysSo()
    {
        var screen = Open();
        var entry = TurnedOn();
        var output = new ListOutput();
        var live = new LiveKeyPlayer(output, () => false);
        var voice = new LiveVoice(Channel: 0, Program: 25, IsDrums: false);
        foreach (var played in new[] { On(C3, 0), On(E3, 5) })
        {
            live.Play(played, voice);
            Assert.Empty(Play(screen, entry, played));
        }

        // The hub lets go of the sounding notes, and the score forgets the held keys.
        output.Sent.Clear();
        live.ReleaseAll();
        entry.Reset();
        var afterwards = Play(screen, entry, Off(C3, 100), Off(E3, 105));

        Assert.Equal([0x80 | C3 << 8, 0x80 | E3 << 8], output.Sent.Order());
        Assert.Equal(0, entry.Held.Count);
        Assert.False(entry.HasOpenChord);
        Assert.Empty(afterwards);
        Assert.Empty(BeatAt(screen, 0, 0).Notes);
        Assert.Equal("MIDI keyboard Keys was unplugged or switched off, so MIDI input from it stopped.", MidiInputDeviceList.LostSentence("Keys"));
    }

    private sealed class ListOutput : ISoundOutput
    {
        public List<int> Sent { get; } = [];

        public void Send(int message) => Sent.Add(message);
    }

    // ----- Notes held over the bar line -----

    /// <summary>The cursor on the last rest of bar 1 with the length chosen at the end of the song, so no beat changes.</summary>
    private static EditorScreen OpenOnTheLastBeat(string song, Duration length)
    {
        var screen = Open(song);
        var last = BeatAt(screen, 0, 3);
        screen.Cursor.LastItem();
        screen.Cursor.NextBeat();
        Assert.True(screen.Entry.SetLength(length).Success);
        screen.Cursor.MoveTo(last, screen.Cursor.Kind, null, null);
        return screen;
    }

    private static int[] HeldPitchesOf(Beat beat) => [.. beat.Notes.Where(note => note.IsTieDestination).Select(note => (int)note.RealValue).Order()];

    [Fact]
    public void APlayedChordHeldOverTheBarLine_IsNotCutByTheNextChord()
    {
        var screen = OpenOnTheLastBeat(Piano, Duration.Half);
        var entry = TurnedOn();

        Play(screen, entry, On(C3, 0), On(E3, 10), Off(C3, 400), Off(E3, 410));
        Play(screen, entry, On(G3, 500), Off(G3, 900));

        Assert.Equal([C3, E3], PitchesOf(BeatAt(screen, 0, 3)));
        Assert.Equal([C3, E3], PitchesOf(BeatAt(screen, 1, 0)));
        Assert.Equal([G3], PitchesOf(BeatAt(screen, 1, 1)));
        Assert.Equal(Duration.Half, BeatAt(screen, 1, 1).Duration);
    }

    [Fact]
    public void APlayedDrumHitLongerThanTheBarHasLeft_IsNotCutByTheNextHit()
    {
        var screen = OpenOnTheLastBeat(Drums, Duration.Half);
        var entry = TurnedOn();

        Play(screen, entry, On(Kick, 0), Off(Kick, 100));
        Play(screen, entry, On(Snare, 500), Off(Snare, 600));

        Assert.Equal(Duration.Quarter, BeatAt(screen, 0, 3).Duration);
        Assert.Single(HeldPitchesOf(BeatAt(screen, 1, 0)));
        Assert.Equal(Duration.Half, BeatAt(screen, 1, 1).Duration);
        Assert.Single(BeatAt(screen, 1, 1).Notes);
    }

    [Theory]
    [InlineData("\\title \"T\" . \\track \"K\" \\instrument 0 \\ts 3 4 :4 r r r |", C3)]
    [InlineData("\\title \"T\" . \\track \"D\" \\instrument percussion \\ts 3 4 :4 r r r |", Kick)]
    public void APlayedKeyAtTheEndWithALengthLongerThanTheBar_IsHeldIntoASecondNewBar(string song, int key)
    {
        var screen = Open(song);
        screen.Cursor.LastItem();
        screen.Cursor.NextBeat();
        Assert.True(screen.Entry.SetLength(Duration.Whole).Success);
        var entry = TurnedOn();

        var results = Play(screen, entry, On(key, 0), Off(key, 100));

        Assert.True(Assert.Single(results).Success, results[0].Message);
        Assert.Equal(3, screen.Score.MasterBars.Count);
        Assert.Single(BeatAt(screen, 1, 0).Notes);
        Assert.Single(HeldPitchesOf(BeatAt(screen, 2, 0)));
        Assert.Equal((2, 1), (screen.Cursor.Bar, screen.Cursor.Beat));
    }

    // ----- Drum hits are joined by time, not by holding (R7-U05-004) -----

    private static RollMidiStepEntry TurnedOnForDrums() => new(RollMidiStepEntry.NoWindow) { IsOn = true, IsDrumTrack = true };

    private static int[] DrumsOf(Beat beat) => [.. beat.Notes.Select(MusicReader.SoundingPitch).Order()];

    [Fact]
    public void OnADrumTrack_AKickLetGoBeforeTheHiHat_StaysOneChord_UntilTheWindowCloses()
    {
        var screen = Open(Drums);
        var entry = TurnedOnForDrums();

        var results = Play(screen, entry, On(Kick, 0), Off(Kick, 5), On(ClosedHiHat, 12), Off(ClosedHiHat, 17));

        Assert.Empty(results);
        // The window's timer closes the chord.
        Assert.True(MidiKeyEntry.EnterChord(screen, entry.Flush()!).Success);
        Assert.Equal([Kick, ClosedHiHat], DrumsOf(BeatAt(screen, 0, 0)));
    }

    [Fact]
    public void OnADrumTrack_HitsAHundredMillisecondsApart_GiveTwoBeats()
    {
        var screen = Open(Drums);
        var entry = TurnedOnForDrums();

        Play(screen, entry, On(Kick, 0), Off(Kick, 5), On(ClosedHiHat, 100), Off(ClosedHiHat, 105));
        MidiKeyEntry.EnterChord(screen, entry.Flush()!);

        Assert.Equal([Kick], DrumsOf(BeatAt(screen, 0, 0)));
        Assert.Equal([ClosedHiHat], DrumsOf(BeatAt(screen, 0, 1)));
    }

    [Theory]
    [InlineData("EditorViewModel.MidiKeyboard.cs", "midiKeys.IsDrumTrack = ")]
    [InlineData("EditorViewModel.MidiKeyboard.cs", "midiChordTimer.Start();")]
    [InlineData("PianoRollViewModel.MidiInput.cs", "midiEntry.IsDrumTrack = IsDrumTrack;")]
    public void BothEditors_TellTheEntryAboutADrumTrack_AndTheScoreHasTheTimer(string file, string wiring) =>
        Assert.Contains(wiring, AppSource.File("ViewModels", file), StringComparison.Ordinal);

    // ----- A pad adds its drum to the beat (R17-W08-003) -----

    private const string KickGroove = "\\title \"T\" . \\track \"D\" \\instrument percussion :4 36 42 r r | r r r r |";

    [Fact]
    public void ADrumPad_AddsItsDrumToTheBeat_AndTheOldHitKeepsItsLoudness()
    {
        var screen = Open(KickGroove);
        var saved = EditTestHelper.SavedContent(screen.Score);
        var before = BeatAt(screen, 0, 0).Dynamics;

        var result = MidiKeyEntry.EnterChord(screen, [new PlayedKey(ClosedHiHat, 40)]);

        Assert.True(result.Success, result.Message);
        var beat = BeatAt(screen, 0, 0);
        Assert.Equal([Kick, ClosedHiHat], DrumsOf(beat));
        Assert.Equal(before, beat.Dynamics);
        Assert.All(beat.Notes, note => Assert.Equal(before, note.Dynamics));
        Assert.Equal(1, screen.Cursor.Beat);
        Assert.True(screen.Undo().Success);
        Assert.Equal(saved, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void ADrumPad_OfADrumThatIsThere_GivesItTheNewLoudness_AndTheCursorGoesOn()
    {
        var screen = Open(KickGroove);

        var result = MidiKeyEntry.EnterChord(screen, [new PlayedKey(Kick, 40)]);

        Assert.True(result.Success, result.Message);
        var kick = Assert.Single(BeatAt(screen, 0, 0).Notes);
        Assert.Equal(40, NotePerformances.Get(kick)!.Velocity);
        Assert.Equal(1, screen.Cursor.Beat);
    }

    [Fact]
    public void ADrumPad_OnARest_TakesTheLengthOfTheLengthButtons()
    {
        var screen = Open(Drums);
        screen.Entry.SetLength(Duration.Eighth);

        var result = MidiKeyEntry.EnterChord(screen, [new PlayedKey(Kick, Velocity)]);

        Assert.True(result.Success, result.Message);
        Assert.Equal(Duration.Eighth, BeatAt(screen, 0, 0).Duration);
        Assert.Equal([Kick], DrumsOf(BeatAt(screen, 0, 0)));
        Assert.Equal(1, screen.Cursor.Beat);
    }

    [Fact]
    public void ADrumPad_AddingASeventhHit_IsRefused()
    {
        var screen = Open(Drums);
        int[] six = [35, 36, 38, 42, 46, 49];
        Assert.True(MidiKeyEntry.EnterChord(screen, [.. six.Select(key => new PlayedKey(key, Velocity))]).Success);
        screen.Cursor.MoveToBeat(BeatAt(screen, 0, 0));

        var result = MidiKeyEntry.EnterChord(screen, [new PlayedKey(51, Velocity)]);

        Assert.False(result.Success);
        Assert.Equal("A drum beat holds up to 6 hits, one for each drum. Take one off first.", result.Message);
        Assert.Equal(six, DrumsOf(BeatAt(screen, 0, 0)));
    }

    [Fact]
    public void AKey_OnAGuitarTrack_StillReplacesTheNote()
    {
        var screen = Open("\\title \"T\" . \\track \"G\" :4 0.6 r r r |");

        Assert.True(MidiKeyEntry.EnterChord(screen, [new PlayedKey(C3, Velocity)]).Success);

        Assert.Equal([C3], PitchesOf(BeatAt(screen, 0, 0)));
    }


    [Fact]
    public void KeysForgottenWhileHeld_BringNoChordWhenTheyAreLetGo()
    {
        var entry = new RollMidiStepEntry(RollMidiStepEntry.NoWindow) { IsOn = true };
        entry.Accept(new MidiInputEvent(MidiInputKind.NoteOn, 0, C3, 90, false, "Keys", 0));
        entry.Accept(new MidiInputEvent(MidiInputKind.NoteOn, 0, E3, 90, false, "Keys", 5));

        entry.Reset();

        Assert.Null(entry.Accept(new MidiInputEvent(MidiInputKind.NoteOff, 0, C3, 0, false, "Keys", 10)));
        Assert.Null(entry.Accept(new MidiInputEvent(MidiInputKind.NoteOff, 0, E3, 0, false, "Keys", 10)));
        Assert.Null(entry.Flush());
    }
}
