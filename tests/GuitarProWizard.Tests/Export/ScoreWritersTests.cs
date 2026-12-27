using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Export;

public sealed class ScoreWritersTests : IDisposable
{
    // Four quarter notes, then four more on another fret: bar 0 beat 1 is the note the tests give values to.
    private const string Song = "\\title \"T\" . :4 0.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 |";
    private const int Quarter = 960;
    private const int ValuedBeat = 1;
    private const int WheelCentre = 8192;
    private const int RpnFine = 100;
    private const int RpnCoarse = 101;
    private const int DataEntryCoarse = 6;
    private const int BendRangeSemitones = 16;

    private readonly TempFolder temp = new("scorewriters");

    public void Dispose() => temp.Dispose();

    private static Score NewScore() => TestSongs.FromAlphaTex(Song);

    private static AlphaTab.Model.Note NoteAt(Score score, int bar, int beat) => score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[beat].Notes[0];

    private static List<Melanchall.DryWetMidi.Interaction.Note> NotesOf(byte[] midi) =>
        [.. MidiFile.Read(new MemoryStream(midi)).GetNotes().OrderBy(note => note.Time).ThenBy(note => note.NoteNumber)];

    private static List<(long Time, int Value)> WheelOf(byte[] midi) =>
        [.. MidiFile.Read(new MemoryStream(midi)).GetTimedEvents().Where(timed => timed.Event is PitchBendEvent)
            .Select(timed => (timed.Time, (int)((PitchBendEvent)timed.Event).PitchValue))];

    private static byte[] WithValues(NotePerformance values)
    {
        var score = NewScore();
        NotePerformances.Set(NoteAt(score, 0, ValuedBeat), values);
        return MidiWriter.ToBytes(score);
    }

    private static Score PickedNote(Action<AlphaTab.Model.Note> mute)
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 0.6 r r r |");
        var item = new SelectedItem(new BeatPosition(0, 0, 0, 0, 0), null);
        Assert.True(new TremoloCommand([item], Duration.ThirtySecond).Apply(score).Success);
        mute(NoteAt(score, 0, 0));
        return score;
    }

    private static (bool, bool, bool) MutesOf(Score score) => (NoteAt(score, 0, 0).IsPalmMute, NoteAt(score, 0, 0).IsDead, NoteAt(score, 0, 0).IsStaccato);

    [Theory]
    // Eight thirty-seconds of 120 ticks at 120 BPM: a palm mute would last longer, a dead note 30 ms, a staccato one half of the way.
    [InlineData("palm mute", 115, 120)]
    [InlineData("dead", 55, 60)]
    [InlineData("staccato", 60, 60)]
    public void TremoloPickingOnAMutedNote_PlaysEveryStroke_EachOneShort(string mark, int shortest, int longest)
    {
        var score = PickedNote(note => (note.IsPalmMute, note.IsDead, note.IsStaccato) = (mark == "palm mute", mark == "dead", mark == "staccato"));
        var mutes = MutesOf(score);

        var strokes = NotesOf(MidiWriter.ToBytes(score));

        Assert.Equal(Enumerable.Range(0, 8).Select(index => index * 120L), strokes.Select(stroke => stroke.Time));
        Assert.All(strokes, stroke => Assert.InRange(stroke.Length, shortest, longest));
        Assert.Equal(mutes, MutesOf(score));
    }

    [Fact]
    public void ATrillOnADeadNote_FillsTheWholeBeat_AndTheMarkStays()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 0.6 r r r |");
        var note = NoteAt(score, 0, 0);
        note.TrillValue = note.StringTuning + 1;
        note.TrillSpeed = Duration.Sixteenth;
        note.IsDead = true;

        var strokes = NotesOf(MidiWriter.ToBytes(score));

        Assert.Equal([0L, 240, 480, 720], strokes.Select(stroke => stroke.Time));
        Assert.Equal([40, 41, 40, 41], strokes.Select(stroke => (int)stroke.NoteNumber));
        Assert.All(strokes, stroke => Assert.InRange(stroke.Length, 55, 60));
        Assert.True(note.IsDead);
    }

    [Fact]
    public void TremoloPickingWithoutAMute_SoundsAllTheWayToTheNextStroke()
    {
        var strokes = NotesOf(MidiWriter.ToBytes(PickedNote(_ => { })));

        Assert.Equal(Enumerable.Range(0, 8).Select(index => index * 120L), strokes.Select(stroke => stroke.Time));
        Assert.All(strokes, stroke => Assert.Equal(120, stroke.Length));
    }

    [Fact]
    public void EveryTrack_TheTempoTrackToo_EndsWithItsEndMarker()
    {
        // Windows' own MIDI player (the Play buttons) refuses a file with a track that has no end marker.
        var strict = new ReadingSettings { MissedEndOfTrackPolicy = MissedEndOfTrackPolicy.Abort, EndOfTrackStoringPolicy = EndOfTrackStoringPolicy.Store };

        var chunks = MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(NewScore())), strict).GetTrackChunks().ToList();

        Assert.Equal(2, chunks.Count);
        Assert.All(chunks, chunk => Assert.IsType<EndOfTrackEvent>(chunk.Events.Last()));
    }

    [Fact]
    public void Velocity_IsWrittenExactly_AndOtherNotesKeepTheirs()
    {
        var plain = NotesOf(MidiWriter.ToBytes(NewScore()));

        var notes = NotesOf(WithValues(new NotePerformance(Velocity: 77)));

        Assert.Equal(plain.Count, notes.Count);
        Assert.Equal(77, notes[ValuedBeat].Velocity);
        Assert.All(notes.Where((_, index) => index != ValuedBeat).Zip(plain.Where((_, index) => index != ValuedBeat)), pair => Assert.Equal(pair.Second.Velocity, pair.First.Velocity));
    }

    private const int KickKey = 36;
    private const int HiHatKey = 42;
    private const string DrumBeat = "\\title \"T\" . \\track \"Drums\" \\instrument percussion :4 (36 38 42) r r r |";
    private const string DrumVoices = "\\title \"T\" . \\track \"Drums\" \\instrument percussion \\voice :4 36 36 r r | \\voice :4 42 42 r r |";

    private static List<(int Key, long Time, int Velocity)> DrumHits(Score score) =>
        [.. NotesOf(MidiWriter.ToBytes(score)).Select(note => ((int)note.NoteNumber, note.Time, (int)note.Velocity)).OrderBy(hit => hit.Item1).ThenBy(hit => hit.Item2)];

    [Fact]
    public void TwoDrumTracks_KeepTheirOwnNamesInTheMidiFile()
    {
        var score = TrackSongs.TwoDrumTracks();
        var file = MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score)));

        var names = file.GetTrackChunks().Skip(1).Select(chunk => chunk.Events.OfType<SequenceTrackNameEvent>().First().Text);

        Assert.Equal(score.Tracks.Select(track => track.Name), names);
    }

    [Fact]
    public void ASheetWithoutSpaceSavers_KeepsConcertPitch()
    {
        var sheet = new SheetSettings { MultiBarRests = true }.WithConcertPitch(true);

        var plainer = sheet.WithoutSpaceSavers();

        Assert.True(plainer.ConcertPitch);
        Assert.False(plainer.MultiBarRests);
    }

    [Theory]
    [InlineData(DrumBeat, 0, 10, 0)]
    [InlineData(DrumBeat, 0, null, 30)]
    [InlineData(DrumVoices, 1, 10, 0)]
    [InlineData(DrumVoices, 1, null, 30)]
    public void OneDrumOfABeat_GetsItsOwnValues_AndNoOther(string song, int voice, int? velocity, int offset)
    {
        var score = TestSongs.FromAlphaTex(song);
        var plain = DrumHits(score);
        var hiHat = score.Tracks[0].Staves[0].Bars[0].Voices[voice].Beats[0].Notes[^1];

        NotePerformances.Set(hiHat, new NotePerformance(Velocity: velocity, OffsetTicks: offset));

        var expected = plain.Select(hit => hit.Key == HiHatKey && hit.Time == 0 ? (hit.Key, hit.Time + offset, velocity ?? hit.Velocity) : hit);
        Assert.Equal(expected, DrumHits(score));
    }

    [Fact]
    public void AHairpinOfOneDrumVoice_LeavesTheDrumOfTheOtherVoiceAlone()
    {
        var score = TestSongs.FromAlphaTex(DrumVoices);
        var plain = DrumHits(score);
        var hairpinBeats = score.Tracks[0].Staves[0].Bars[0].Voices[1].Beats;
        hairpinBeats[0].Crescendo = CrescendoType.Crescendo;
        hairpinBeats[1].Crescendo = CrescendoType.Crescendo;

        var swelled = DrumHits(score);

        Assert.Equal(plain.Where(hit => hit.Key == KickKey), swelled.Where(hit => hit.Key == KickKey));
        Assert.True(swelled[^1].Velocity > plain[^1].Velocity, "the second hi-hat of the hairpin is louder");
    }

    [Theory]
    [InlineData(25)]
    [InlineData(-30)]
    public void Offset_MovesTheWholeNoteByExactlyThatManyTicks(int offset)
    {
        var plain = NotesOf(MidiWriter.ToBytes(NewScore()));

        var notes = NotesOf(WithValues(new NotePerformance(OffsetTicks: offset)));

        Assert.Equal(plain[ValuedBeat].Time + offset, notes[ValuedBeat].Time);
        Assert.Equal(plain[ValuedBeat].Length, notes[ValuedBeat].Length);
        Assert.Equal(plain[ValuedBeat].NoteNumber, notes[ValuedBeat].NoteNumber);
    }

    [Fact]
    public void Length_CanPassTheNextNote()
    {
        const int threeQuarters = 3 * Quarter;

        var notes = NotesOf(WithValues(new NotePerformance(LengthTicks: threeQuarters)));

        Assert.Equal(Quarter, notes[ValuedBeat].Time);
        Assert.Equal(threeQuarters, notes[ValuedBeat].Length);
        Assert.Equal(2 * Quarter, notes[ValuedBeat + 1].Time);
    }

    [Fact]
    public void PitchWheel_WritesEachPointAndCentresAgainBeforeTheNoteEnds()
    {
        var values = new NotePerformance(PitchWheel: [new PitchWheelPoint(0, 0), new PitchWheelPoint(480, 4096), new PitchWheelPoint(720, -8192)]);

        var wheel = WheelOf(WithValues(values));

        Assert.Contains((Quarter, 8192), wheel);
        Assert.Contains((Quarter + 480, 12288), wheel);
        Assert.Contains((Quarter + 720, 0), wheel);
        Assert.Contains((2 * Quarter - 1, 8192), wheel);
    }

    // alphaTab's generator already sets the bend range before any note; the wheel values of the editor's tools count on it (512 per semitone), so a MIDI save and a drag keep it ahead of every wheel event.
    [Fact]
    public void PitchWheel_FollowsTheBendRangeOfSixteenSemitonesThatEveryChannelSetsFirst()
    {
        var values = new NotePerformance(PitchWheel: [new PitchWheelPoint(0, 0), new PitchWheelPoint(480, 4096)]);

        var events = MidiFile.Read(new MemoryStream(WithValues(values))).GetTimedEvents().ToList();

        var wheel = events.First(timed => timed.Event is PitchBendEvent);
        var range = events.Where(timed => timed.Time <= wheel.Time && timed.Event is ControlChangeEvent change && change.Channel == ((PitchBendEvent)wheel.Event).Channel)
            .Select(timed => (ControlChangeEvent)timed.Event).ToList();
        Assert.Contains(range, change => change.ControlNumber == RpnFine && change.ControlValue == 0);
        Assert.Contains(range, change => change.ControlNumber == RpnCoarse && change.ControlValue == 0);
        Assert.Contains(range, change => change.ControlNumber == DataEntryCoarse && change.ControlValue == BendRangeSemitones);
    }

    [Fact]
    public void Keyswitch_SoundsJustBeforeTheNoteOnTheSameChannel()
    {
        const int keyswitchNote = 24;

        var notes = NotesOf(WithValues(new NotePerformance(Keyswitch: keyswitchNote)));

        var keyswitch = Assert.Single(notes, note => note.NoteNumber == keyswitchNote);
        var played = notes.Single(note => note.Time == Quarter && note.NoteNumber != keyswitchNote);
        Assert.True(keyswitch.EndTime < played.Time);
        Assert.Equal(played.Channel, keyswitch.Channel);
        Assert.Equal(notes.Count - 1, NotesOf(MidiWriter.ToBytes(NewScore())).Count);
    }

    [Fact]
    public void AllValuesTogether_AreAllExact()
    {
        var values = new NotePerformance(Velocity: 101, OffsetTicks: 12, LengthTicks: 1500, Keyswitch: 30, PitchWheel: [new PitchWheelPoint(100, 2000)]);

        var notes = NotesOf(WithValues(values));

        var played = notes.Single(note => note.Time == Quarter + 12);
        Assert.Equal(101, played.Velocity);
        Assert.Equal(1500, played.Length);
        Assert.Contains((Quarter + 112, 10192), WheelOf(WithValues(values)));
        Assert.Contains(notes, note => note.NoteNumber == 30);
    }

    [Fact]
    public void ARepeatedNote_GetsTheValuesOnEveryPass()
    {
        var score = NewScore();
        RepeatCommand.End(0, 2).Apply(score);
        RepeatCommand.Start(0, true).Apply(score);
        NotePerformances.Set(NoteAt(score, 0, ValuedBeat), new NotePerformance(Velocity: 55));

        var loud = NotesOf(MidiWriter.ToBytes(score)).Where(note => note.Velocity == 55).ToList();

        Assert.Equal(2, loud.Count);
        Assert.Equal(Quarter, loud[0].Time);
        Assert.Equal(4 * Quarter + Quarter, loud[1].Time);
    }

    [Fact]
    public void NotesWithoutValues_GiveTheSameBytesAsBefore()
    {
        byte[] before = MidiWriter.ToBytes(NewScore());
        var score = NewScore();
        NotePerformances.Set(NoteAt(score, 0, ValuedBeat), new NotePerformance(Velocity: 90));
        NotePerformances.Set(NoteAt(score, 0, ValuedBeat), null);

        Assert.Equal(before, MidiWriter.ToBytes(score));
    }

    [Fact]
    public void Drag_OfASavedMidiFile_IsTheWriterOutputUnchanged()
    {
        var score = NewScore();
        NotePerformances.Set(NoteAt(score, 0, ValuedBeat), new NotePerformance(Velocity: 77, OffsetTicks: 25, LengthTicks: 1500));
        string saveFolder = Path.Combine(temp.Path, "out");
        Directory.CreateDirectory(saveFolder);
        string path = Path.Combine(saveFolder, "song.mid");
        byte[] written = MidiWriter.ToBytes(score);
        File.WriteAllBytes(path, written);

        bool found = DragMidi.TryGetFile([path], saveFolder, out string? dragged, out string problem);

        Assert.True(found, problem);
        Assert.Equal(written, File.ReadAllBytes(dragged!));
        Assert.Equal(25, NotesOf(File.ReadAllBytes(dragged!))[ValuedBeat].Time - Quarter);
    }

    private const string StrumSong = "\\title \"T\" . :4 (0.6 2.5 2.4).4 3.6 5.6 7.6 |";
    private const int StaggerSpeed = 120;

    /// <summary>The MIDI note starts of the chord (the first beat) with the strum applied, as pitch and tick.</summary>
    private static List<(int Pitch, long Time)> ChordStarts(StrumSettings strum)
    {
        var score = TestSongs.FromAlphaTex(StrumSong);
        Assert.True(new StrumCommand([new SelectedItem(new BeatPosition(0, 0, 0, 0, 0), null)], strum).Apply(score).Success);
        return [.. NotesOf(MidiWriter.ToBytes(score)).Where(note => note.Time < Quarter).Select(note => ((int)note.NoteNumber, note.Time))];
    }

    [Theory]
    [InlineData("4 6 5", StrumDirection.Down, new[] { 52, 40, 47 })]
    [InlineData("6 5 4", StrumDirection.Up, new[] { 52, 47, 40 })]
    public void StringOrder_SpreadsTheNotesEvenlyOverTheStrumTime(string order, StrumDirection direction, int[] pitchesInOrder)
    {
        var starts = ChordStarts(new StrumSettings(direction, StaggerSpeed, LetRingChoice.Leave, "", order)).OrderBy(start => start.Time).ToList();

        Assert.Equal(pitchesInOrder, starts.Select(start => start.Pitch));
        Assert.Equal([0, StaggerSpeed / 2, StaggerSpeed], starts.Select(start => start.Time));
    }

    [Fact]
    public void Brush_StartsTheNotesOfTheChordOneAfterTheOther_LowestFirstForADownstroke()
    {
        var down = ChordStarts(new StrumSettings(StrumDirection.Down, StaggerSpeed, LetRingChoice.Leave)).OrderBy(start => start.Time).ToList();
        var up = ChordStarts(new StrumSettings(StrumDirection.Up, StaggerSpeed, LetRingChoice.Leave)).OrderBy(start => start.Time).ToList();

        Assert.Equal([40, 47, 52], down.Select(start => start.Pitch));
        Assert.Equal([52, 47, 40], up.Select(start => start.Pitch));
        Assert.Equal([0, StaggerSpeed / 2, StaggerSpeed], down.Select(start => start.Time));
    }

    [Theory]
    [InlineData(Duration.Sixteenth, 240)]
    [InlineData(Duration.ThirtySecond, 120)]
    public void Trill_PlaysTheNoteAndItsSecondNoteOneAfterTheOther_AtTheSpeed(Duration speed, int step)
    {
        var score = TestSongs.FromAlphaTex(Song);
        var trill = new TrillCommand([new SelectedItem(new BeatPosition(0, 0, 0, 0, 0), null)], new TrillSettings(TrillSecond.SemitoneUp, speed));
        Assert.True(trill.Apply(score).Success);

        var firstBeat = NotesOf(MidiWriter.ToBytes(score)).Where(note => note.Time < Quarter).OrderBy(note => note.Time).ToList();

        Assert.Equal(Quarter / step, firstBeat.Count);
        Assert.All(firstBeat.Select((note, position) => (note, position)), entry =>
        {
            Assert.Equal(entry.position * step, entry.note.Time);
            Assert.Equal(entry.position % 2 == 0 ? 40 : 41, (int)entry.note.NoteNumber);
        });
    }

    [Theory]
    [InlineData(Duration.Eighth, 480)]
    [InlineData(Duration.Sixteenth, 240)]
    [InlineData(Duration.ThirtySecond, 120)]
    public void TremoloPicking_RepeatsTheNoteAtTheSpeedThroughTheBeat(Duration speed, int step)
    {
        var score = TestSongs.FromAlphaTex(Song);
        Assert.True(new TremoloCommand([new SelectedItem(new BeatPosition(0, 0, 0, 0, 0), null)], speed).Apply(score).Success);

        var firstBeat = NotesOf(MidiWriter.ToBytes(score)).Where(note => note.Time < Quarter).OrderBy(note => note.Time).ToList();

        Assert.Equal(Quarter / step, firstBeat.Count);
        Assert.All(firstBeat.Select((note, position) => (note, position)), entry =>
        {
            Assert.Equal(entry.position * step, entry.note.Time);
            Assert.Equal(40, (int)entry.note.NoteNumber);
        });
    }

    [Theory]
    [InlineData(SlideKind.InFromBelow, -1, 8)]
    [InlineData(SlideKind.InFromAbove, 1, 8)]
    [InlineData(SlideKind.OutDown, -1, 8)]
    [InlineData(SlideKind.OutUp, 1, 8)]
    [InlineData(SlideKind.Shift, 1, 8)]
    [InlineData(SlideKind.Legato, 1, 7)]
    public void Slide_MovesThePitchWheelTowardsTheSlideDirection_AndALegatoSlideDoesNotPickTheNextNoteAgain(SlideKind kind, int direction, int noteCount)
    {
        var score = TestSongs.FromAlphaTex(Song);
        Assert.True(new SlideCommand([new SelectedItem(new BeatPosition(0, 0, 0, 0, 0), null)], kind).Apply(score).Success);

        byte[] midi = MidiWriter.ToBytes(score);
        var wheel = WheelOf(midi).Where(point => point.Time < 2 * Quarter).ToList();

        Assert.Equal(noteCount, NotesOf(midi).Count);
        Assert.NotEmpty(wheel);
        Assert.Contains(wheel, point => Math.Sign(point.Value - WheelCentre) == direction);
        Assert.DoesNotContain(wheel, point => Math.Sign(point.Value - WheelCentre) == -direction);
    }

    [Fact]
    public void TracksThatShareAChannel_KeepTheirOwnNamesInTheMidiFile()
    {
        var score = Tracks.TrackSongs.ManyGuitars(17);

        // Behind the first track, which holds the tempos and the song's title.
        var names = MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetTrackChunks().Skip(1)
            .SelectMany(chunk => chunk.Events.OfType<SequenceTrackNameEvent>().Take(1)).Select(name => name.Text);

        Assert.Equal(score.Tracks.Select(track => track.Name), names);
    }
}
