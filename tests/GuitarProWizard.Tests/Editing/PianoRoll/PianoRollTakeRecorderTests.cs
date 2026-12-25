using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>Recording a take from MIDI input events, with no device (FR-N08, N09, N25, N26, N27, N32; BR-GH12, GH15, GH16, GH17, GH24). At 120 bpm one tick is 500/960 ms.</summary>
public class PianoRollTakeRecorderTests
{
    private const int Step = 240;
    private const int Quarter = 960;
    private const double StartClock = 1000;
    private const int C4 = 60;

    /// <summary>The milliseconds that are exactly this many ticks at 120 bpm.</summary>
    private static double Ms(double ticks) => ticks * 500.0 / Quarter;

    private static RollTakeRecorder Started(int offset = 0, RollTidying tidying = RollTidying.Light, long startTick = 0, RollTempoMap? tempo = null, double clock = StartClock)
    {
        var recorder = new RollTakeRecorder();
        recorder.Start(tempo ?? RollTempoMap.Steady(120), startTick, clock, Step, offset, tidying);
        return recorder;
    }

    private static RollTake Play(RollTakeRecorder recorder, double onClock, double offClock, int pitch = C4, int velocity = 90, double? stopClock = null)
    {
        recorder.Feed(MidiInputEvent.NoteOn(pitch, velocity, onClock));
        recorder.Feed(MidiInputEvent.NoteOff(pitch, offClock));
        return recorder.Stop(stopClock ?? offClock + 100);
    }

    [Fact]
    public void A_note_on_the_grid_keeps_exact_and_written_values_the_same()
    {
        var take = Play(Started(), StartClock + 500, StartClock + 1000);

        var note = Assert.Single(take.Notes);
        Assert.Equal(new RecordedNote(C4, 90, 960, 960, 960, 960), note);
        Assert.Equal(0, note.StartOffsetTicks);
        Assert.Equal(0, note.LengthOffsetTicks);
    }

    [Fact]
    public void Written_values_round_to_the_grid_and_the_exact_timing_is_kept_when_tidying_is_off()
    {
        // Start 250 ticks, length 500 ticks: written start 240 (nearest line), written length 480 (two steps).
        var take = Play(Started(tidying: RollTidying.Off), StartClock + Ms(250), StartClock + Ms(750));

        var note = Assert.Single(take.Notes);
        Assert.Equal(new RecordedNote(C4, 90, 250, 500, 240, 480), note);
        Assert.Equal(10, note.StartOffsetTicks);
        Assert.Equal(20, note.LengthOffsetTicks);
    }

    [Fact]
    public void Half_a_step_rounds_up_and_a_very_short_note_is_written_one_step_long()
    {
        var recorder = Started(tidying: RollTidying.Off);
        var take = Play(recorder, StartClock + Ms(120), StartClock + Ms(120 + 50));

        var note = Assert.Single(take.Notes);
        Assert.Equal(240, note.WrittenStartTick);
        Assert.Equal(Step, note.WrittenLengthTicks);
        Assert.Equal(50, note.ExactLengthTicks);
    }

    [Theory]
    [InlineData(300, 240, true)]
    [InlineData(301, 301, false)]
    [InlineData(180, 240, true)]
    [InlineData(179, 179, false)]
    public void Light_tidying_snaps_only_starts_within_a_quarter_of_the_step(long playedStart, long expectedExactStart, bool snapped)
    {
        var take = Play(Started(tidying: RollTidying.Light), StartClock + Ms(playedStart), StartClock + Ms(playedStart + 480));

        var note = Assert.Single(take.Notes);
        Assert.Equal(expectedExactStart, note.ExactStartTick);
        Assert.Equal(snapped, note.ExactStartTick == note.WrittenStartTick);
        Assert.Equal(480, note.ExactLengthTicks);
    }

    [Fact]
    public void Light_tidying_is_the_default()
    {
        var recorder = new RollTakeRecorder();
        recorder.Start(RollTempoMap.Steady(120), 0, StartClock, Step);

        var take = Play(recorder, StartClock + Ms(250), StartClock + Ms(730));

        Assert.Equal(240, Assert.Single(take.Notes).ExactStartTick);
    }

    [Theory]
    [InlineData(100, 1152)]
    [InlineData(-100, 768)]
    [InlineData(150, 1248)]
    [InlineData(-150, 672)]
    public void The_timing_offset_moves_recorded_notes_later_or_earlier(int offset, long expectedStart)
    {
        var take = Play(Started(offset, RollTidying.Off), StartClock + 500, StartClock + 1000);

        var note = Assert.Single(take.Notes);
        Assert.Equal(expectedStart, note.ExactStartTick);
        Assert.Equal(960, note.ExactLengthTicks);
    }

    [Theory]
    [InlineData(151, 150)]
    [InlineData(5000, 150)]
    [InlineData(-151, -150)]
    [InlineData(-5000, -150)]
    [InlineData(0, 0)]
    [InlineData(-150, -150)]
    [InlineData(150, 150)]
    public void The_offset_stays_between_minus_150_and_plus_150_ms(int asked, int expected)
    {
        Assert.Equal(expected, RollTakeRecorder.ClampOffset(asked));

        var take = Play(Started(asked, RollTidying.Off), StartClock + 500, StartClock + 1000);

        Assert.Equal(960L + expected * Quarter / 500, Assert.Single(take.Notes).ExactStartTick);
    }

    [Fact]
    public void A_note_moved_before_the_take_start_begins_at_the_start()
    {
        // Played 10 ms after the start, 150 ms earlier: starts at the take start and ends at 510 - 150 = 360 ms = 691 ticks.
        var take = Play(Started(-150, RollTidying.Off), StartClock + 10, StartClock + 510);

        var note = Assert.Single(take.Notes);
        Assert.Equal(0, note.ExactStartTick);
        Assert.Equal(691, note.ExactLengthTicks);
    }

    [Fact]
    public void A_key_held_for_less_than_20_ms_is_ignored_and_20_ms_is_kept()
    {
        var recorder = Started();
        recorder.Feed(MidiInputEvent.NoteOn(C4, 90, StartClock + 500));
        recorder.Feed(MidiInputEvent.NoteOff(C4, StartClock + 519.9));
        recorder.Feed(MidiInputEvent.NoteOn(62, 90, StartClock + 600));
        recorder.Feed(MidiInputEvent.NoteOff(62, StartClock + 620));

        var take = recorder.Stop(StartClock + 700);

        Assert.Equal(62, Assert.Single(take.Notes).Pitch);
    }

    [Fact]
    public void The_20_ms_rule_ignores_the_timing_offset()
    {
        var recorder = Started(150);
        recorder.Feed(MidiInputEvent.NoteOn(C4, 90, StartClock + 500));
        recorder.Feed(MidiInputEvent.NoteOff(C4, StartClock + 515));

        Assert.Empty(recorder.Stop(StartClock + 700).Notes);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(64)]
    [InlineData(127)]
    public void Velocity_is_kept_exactly_as_played(int velocity)
    {
        var take = Play(Started(), StartClock + 500, StartClock + 1000, velocity: velocity);

        Assert.Equal(velocity, Assert.Single(take.Notes).Velocity);
    }

    [Fact]
    public void A_note_still_held_at_stop_ends_at_the_stop_time()
    {
        var recorder = Started(tidying: RollTidying.Off);
        recorder.Feed(MidiInputEvent.NoteOn(C4, 90, StartClock + 500));

        var take = recorder.Stop(StartClock + 1500);

        var note = Assert.Single(take.Notes);
        Assert.Equal(960, note.ExactStartTick);
        Assert.Equal(1920, note.ExactLengthTicks);
        Assert.Equal(2880, take.EndTick);
        Assert.False(recorder.IsRecording);
    }

    [Fact]
    public void A_note_held_less_than_20_ms_at_stop_is_ignored()
    {
        var recorder = Started();
        recorder.Feed(MidiInputEvent.NoteOn(C4, 90, StartClock + 500));

        Assert.Empty(recorder.Stop(StartClock + 510).Notes);
    }

    [Fact]
    public void A_tempo_change_inside_the_take_is_followed()
    {
        // 120 bpm for the first quarter, then 60 bpm. The note starts at 250 ms (tick 480) and ends at 1000 ms: 500 ms to tick 960, then 500 ms of 60 bpm = 480 ticks.
        var tempo = new RollTempoMap([new RollTempoPoint(0, 120), new RollTempoPoint(Quarter, 60)]);
        var recorder = Started(tidying: RollTidying.Off, tempo: tempo, clock: 0);
        recorder.Feed(MidiInputEvent.NoteOn(C4, 80, 250));
        recorder.Feed(MidiInputEvent.NoteOff(C4, 1000));
        recorder.Feed(MidiInputEvent.NoteOn(62, 80, 1500));
        recorder.Feed(MidiInputEvent.NoteOff(62, 2500));

        var take = recorder.Stop(2600);

        Assert.Equal(new RecordedNote(C4, 80, 480, 960, 480, 960), take.Notes[0]);
        Assert.Equal(new RecordedNote(62, 80, 1920, 960, 1920, 960), take.Notes[1]);
    }

    [Fact]
    public void A_take_starting_after_a_tempo_change_counts_from_its_start_tick()
    {
        // Tick 960 is 500 ms into the song; from there 60 bpm: a quarter takes 1000 ms.
        var tempo = new RollTempoMap([new RollTempoPoint(0, 120), new RollTempoPoint(Quarter, 60)]);
        var recorder = Started(tidying: RollTidying.Off, startTick: Quarter, tempo: tempo, clock: 5000);

        var take = Play(recorder, 6000, 7000);

        Assert.Equal(Quarter, take.StartTick);
        var note = Assert.Single(take.Notes);
        Assert.Equal(1920, note.ExactStartTick);
        Assert.Equal(960, note.ExactLengthTicks);
    }

    [Fact]
    public void A_chord_gives_one_note_per_key_in_pitch_order_each_with_its_own_velocity_and_length()
    {
        var recorder = Started(tidying: RollTidying.Off);
        recorder.Feed(MidiInputEvent.NoteOn(67, 70, StartClock + 500));
        recorder.Feed(MidiInputEvent.NoteOn(60, 90, StartClock + 500));
        recorder.Feed(MidiInputEvent.NoteOn(64, 100, StartClock + Ms(962)));
        recorder.Feed(MidiInputEvent.NoteOff(60, StartClock + 1000));
        recorder.Feed(MidiInputEvent.NoteOff(64, StartClock + 1500));

        var take = recorder.Stop(StartClock + 2000);

        Assert.Equal([60, 67, 64], take.Notes.Select(note => note.Pitch));
        Assert.Equal([90, 70, 100], take.Notes.Select(note => note.Velocity));
        Assert.Equal([960L, 960, 962], take.Notes.Select(note => note.ExactStartTick));
        Assert.Equal([960, 2880, 1918], take.Notes.Select(note => note.ExactLengthTicks));
    }

    [Fact]
    public void The_same_key_on_two_devices_at_one_place_is_one_note_with_the_louder_velocity()
    {
        // No finer step down to 1/64 can tell hits 5 ms apart.
        var recorder = Started();
        recorder.Feed(MidiInputEvent.NoteOn(C4, 80, StartClock + 500, "A"));
        recorder.Feed(MidiInputEvent.NoteOn(C4, 90, StartClock + 505, "B"));
        recorder.Feed(MidiInputEvent.NoteOff(C4, StartClock + 1000, "A"));

        var note = Assert.Single(recorder.Stop(StartClock + 1500).Notes);

        Assert.Equal((90, 960L), (note.Velocity, note.WrittenStartTick));
    }

    [Fact]
    public void A_key_pressed_again_while_held_ends_the_first_note_where_the_second_begins()
    {
        var recorder = Started(tidying: RollTidying.Off);
        recorder.Feed(MidiInputEvent.NoteOn(C4, 90, StartClock + 500));
        recorder.Feed(MidiInputEvent.NoteOn(C4, 60, StartClock + 1000));

        var take = recorder.Stop(StartClock + 1500);

        Assert.Equal([960L, 1920], take.Notes.Select(note => note.ExactStartTick));
        Assert.Equal([960, 960], take.Notes.Select(note => note.ExactLengthTicks));
    }

    [Fact]
    public void Events_outside_a_take_and_a_key_up_without_a_key_down_are_ignored()
    {
        var recorder = new RollTakeRecorder();
        recorder.Feed(MidiInputEvent.NoteOn(C4, 90, 10));
        Assert.False(recorder.IsRecording);
        Assert.Empty(recorder.Stop(100).Notes);

        recorder.Start(RollTempoMap.Steady(120), 0, 0, Step);
        recorder.Feed(MidiInputEvent.NoteOff(C4, 50));
        recorder.Feed(MidiInputEvent.SustainOff(60));

        var take = recorder.Stop(500);
        Assert.Empty(take.Notes);
        Assert.Empty(take.Pedals);
    }

    [Fact]
    public void The_sustain_pedal_is_kept_in_exact_ticks_and_a_pedal_held_at_stop_ends_there()
    {
        var recorder = Started();
        recorder.Feed(MidiInputEvent.SustainOn(StartClock + 500));
        recorder.Feed(MidiInputEvent.SustainOff(StartClock + 1000));
        recorder.Feed(MidiInputEvent.SustainOn(StartClock + 1500));

        var take = recorder.Stop(StartClock + 2000);

        Assert.Equal([new RecordedPedal(960, 960), new RecordedPedal(2880, 960)], take.Pedals);
    }

    [Fact]
    public void Starting_again_drops_what_the_last_take_held()
    {
        var recorder = Started();
        recorder.Feed(MidiInputEvent.NoteOn(C4, 90, StartClock + 500));
        recorder.Start(RollTempoMap.Steady(120), 0, StartClock, Step);

        Assert.Empty(recorder.Stop(StartClock + 2000).Notes);
    }

    [Fact]
    public void A_grid_step_of_zero_uses_a_sixteenth_note()
    {
        var recorder = new RollTakeRecorder();
        recorder.Start(RollTempoMap.Steady(120), 0, 0, 0, tidying: RollTidying.Off);

        var take = Play(recorder, Ms(250), Ms(750));

        Assert.Equal(new RecordedNote(C4, 90, 250, 500, 240, 480), Assert.Single(take.Notes));
    }

    [Theory]
    [InlineData(-1, 90)]
    [InlineData(128, 90)]
    [InlineData(60, 0)]
    [InlineData(60, 128)]
    public void An_event_with_a_pitch_or_velocity_out_of_range_is_refused(int pitch, int velocity)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => MidiInputEvent.NoteOn(pitch, velocity, 0));
    }

    /// <summary>A take on the grid with hits of one key at these ticks, each held for 50 ticks.</summary>
    private static RollTake Hits(int gridStep, params (long Tick, int Velocity)[] hits)
    {
        var recorder = new RollTakeRecorder();
        recorder.Start(RollTempoMap.Steady(120), 0, StartClock, gridStep);
        foreach (var (tick, velocity) in hits)
        {
            recorder.Feed(MidiInputEvent.NoteOn(C4, velocity, StartClock + Ms(tick)));
            recorder.Feed(MidiInputEvent.NoteOff(C4, StartClock + Ms(tick + 50)));
        }

        return recorder.Stop(StartClock + Ms(4000));
    }

    [Fact]
    public void Faster_hits_of_one_key_than_the_grid_are_written_finer()
    {
        var take = Hits(480, (0, 90), (240, 90), (480, 90), (720, 90));

        Assert.Equal([0L, 240, 480, 960], take.Notes.Select(note => note.WrittenStartTick));
        Assert.Equal([0L, 240, 480, 720], take.Notes.Select(note => note.ExactStartTick));
    }

    [Fact]
    public void Two_eighths_on_one_key_with_a_quarter_grid_are_both_written()
    {
        var take = Hits(960, (480, 90), (960, 90));

        Assert.Equal([480L, 960], take.Notes.Select(note => note.WrittenStartTick));
    }

    [Theory]
    [InlineData("\\title \"T\" . :4 r r r r |")]
    [InlineData("\\title \"T\" . \\track \"K\" \\instrument 0 :4 r r r r |")]
    [InlineData("\\title \"T\" . \\track \"D\" \\instrument percussion :4 r r r r |")]
    public void A_take_faster_than_the_grid_is_not_refused(string alphaTex)
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], []));
        // Sixteenths on one key with a grid of an eighth; 38 is the snare on a drum track.
        var recorder = new RollTakeRecorder();
        recorder.Start(RollTempoMap.Steady(120), 0, StartClock, 480);
        foreach (long tick in new long[] { 0, 240, 480, 720 })
        {
            recorder.Feed(MidiInputEvent.NoteOn(screen.Score.Tracks[0].Staves[0].IsPercussion ? 38 : C4, 90, StartClock + Ms(tick)));
            recorder.Feed(MidiInputEvent.NoteOff(screen.Score.Tracks[0].Staves[0].IsPercussion ? 38 : C4, StartClock + Ms(tick + 200)));
        }

        var result = screen.Apply(new RollRecordTakeCommand(0, 0, 0, recorder.Stop(StartClock + Ms(1000)), 480));

        Assert.True(result.Success, result.Message);
        var written = RollKeyEdits.EditedNotes(RollModel.Build(screen.Score, 0, 0));
        Assert.Equal(4, written.Count);
        Assert.Equal(4, written.Select(note => note.WrittenStart).Distinct().Count());
        Assert.DoesNotContain(screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.SelectMany(beat => beat.Notes), note => note.IsTieDestination);
    }

    [Fact]
    public void The_tempo_map_of_a_song_reads_its_first_tempo_and_the_marks_in_its_bars()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" \\tempo 120 . :4 r r r r | r {tempo 60} r r r |");
        var time = RollTimeMap.From(score);

        var tempo = RollTempoMap.From(score, time);

        Assert.Equal(500, tempo.MillisecondsAt(Quarter), 3);
        Assert.Equal(3000, tempo.MillisecondsAt(3840 + Quarter), 3);
        Assert.Equal(4000, tempo.MillisecondsAt(3840 + 2 * Quarter), 3);
        Assert.Equal(2 * Quarter, tempo.TickAt(1000), 6);
    }

    // ----- The grid counts from the start of each bar -----

    private static RollTake PlayInSong(string bars, int step, params (long Start, int Length)[] keys)
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . " + bars);
        var recorder = new RollTakeRecorder();
        recorder.Start(RollTempoMap.From(score, RollTimeMap.From(score)), 0, StartClock, step, 0, RollTidying.Off);
        foreach (var (start, length) in keys)
        {
            recorder.Feed(MidiInputEvent.NoteOn(C4, 90, StartClock + Ms(start)));
            recorder.Feed(MidiInputEvent.NoteOff(C4, StartClock + Ms(start + length)));
        }

        return recorder.Stop(StartClock + Ms(keys[^1].Start + keys[^1].Length + Quarter));
    }

    [Theory]
    [InlineData("\\ts 7 8 r.2 {dd} | \\ts 4 4 r.1 |", Quarter, 3360L)]
    [InlineData("\\ac :4 r | r r r r |", 2 * Quarter, 960L)]
    [InlineData(":4 r r r r | r r r r |", Quarter * 3 / 2, 3840L)]
    // 20 ticks before the next bar of 7/8, past the last step of the bar.
    [InlineData("\\ts 7 8 r.2 {dd} | r.2 {dd} |", Quarter, 3360L, 20)]
    public void AKeyOnABarStart_IsWrittenThere_AfterAShortBarAndWithADottedGrid(string bars, int step, long barStart, int early = 0)
    {
        var take = PlayInSong(bars, step, (barStart - early, Quarter), (barStart + step, Quarter));

        Assert.Equal([barStart, barStart + step], take.Notes.Select(note => note.WrittenStartTick));
    }

    [Fact]
    public void TheWrittenLength_IsAWholeNumberOfSteps_WhereverTheNoteStarts()
    {
        var take = PlayInSong("\\ts 7 8 r.2 {dd} | \\ts 4 4 r.1 |", Quarter, (3360, 3900));

        Assert.Equal(3840, Assert.Single(take.Notes).WrittenLengthTicks);
    }

    [Theory]
    [InlineData(":4 r r r r |", 3840L)]
    [InlineData("\\ts 7 8 r.2 {dd} |", 3360L)]
    public void ATakePastTheLastBar_IsWrittenOnTheBeatsOfTheAddedBar(string bars, long songEnd)
    {
        var take = PlayInSong(bars, Quarter, (songEnd, 480), (songEnd + Quarter, 480), (songEnd + (2 * Quarter), 480));

        Assert.Equal([songEnd, songEnd + Quarter, songEnd + (2 * Quarter)], take.Notes.Select(note => note.WrittenStartTick));
    }

    [Fact]
    public void AnUnevenGrid_UsesItsExactStep()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 r r r r |");
        var session = new RollRecordingSession();
        var target = new RollRecordingTarget(0, 0, 0, 137, new GridTuplet(7, 4));
        session.Start(RollTempoMap.From(score, RollTimeMap.From(score)), 0, 0, 0, StartClock, 100, target, 0, RollTidying.Off);
        session.Feed(MidiInputEvent.NoteOn(C4, 90, StartClock + Ms(1920)));
        session.Feed(MidiInputEvent.NoteOff(C4, StartClock + Ms(2400)));

        var take = session.Stop(StartClock + Ms(2880)).Command!.Take;

        Assert.Equal(1920, Assert.Single(take.Notes).WrittenStartTick);
    }
}
