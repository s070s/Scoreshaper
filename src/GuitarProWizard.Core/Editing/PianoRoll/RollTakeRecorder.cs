using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>FR-N26 "Recorded takes cleaned up": how much the exact timing of a take is tidied.</summary>
public enum RollTidying
{
    /// <summary>The exact timing stays as played.</summary>
    Off,

    /// <summary>A note that starts close to a grid line (within <see cref="RollTakeRecorder.CloseFraction"/> of the step) also plays exactly on it. The default.</summary>
    Light,
}

/// <summary>
/// A note of a take. The exact values are for playback (stored as the note's start offset and length later, FR-N32): <see cref="ExactStartTick"/> and
/// <see cref="ExactLengthTicks"/>. The written values are rounded to the grid for the score (BR-GH15). <see cref="Velocity"/> is exactly as played (BR-GH17).
/// </summary>
public readonly record struct RecordedNote(int Pitch, int Velocity, long ExactStartTick, int ExactLengthTicks, long WrittenStartTick, int WrittenLengthTicks)
{
    /// <summary>How far the exact start is from the written start, in ticks: negative when played early, positive when late.</summary>
    public int StartOffsetTicks => (int)(ExactStartTick - WrittenStartTick);

    /// <summary>How far light tidying moved the exact start: the key went down at <see cref="ExactStartTick"/> plus this.</summary>
    public int TidiedTicks { get; init; }

    /// <summary>Set for a hit played just before a jump: the first tick of the run it was meant for, where it stays written.</summary>
    internal long? RunStartTick { get; init; }

    /// <summary>How much longer the exact note is than the written one, in ticks (negative when shorter).</summary>
    public int LengthOffsetTicks => ExactLengthTicks - WrittenLengthTicks;
}

/// <summary>A stretch where the sustain pedal was down, in exact ticks.</summary>
public readonly record struct RecordedPedal(long StartTick, int LengthTicks);

/// <summary>A note of a take that is still being played or just finished, for drawing: exact ticks (FR-N16).</summary>
public readonly record struct RollLiveNote(int Pitch, int Velocity, long StartTick, long EndTick);

/// <summary>
/// One take, from record start to stop (BR-GH12). Notes are in the order they start, then by pitch. <paramref name="PlayedSpans"/> are the written stretches the
/// take played, without overlaps, when the song plays its bars in another order than written (repeats); null means the one stretch from the start to the end tick.
/// </summary>
public sealed record RollTake(
    long StartTick, long EndTick, IReadOnlyList<RecordedNote> Notes, IReadOnlyList<RecordedPedal> Pedals, IReadOnlyList<RollTickSpan>? PlayedSpans = null)
{
    /// <summary>How close to its place a start must be for light tidying to move it there; 0 when tidying is off.</summary>
    internal int TidyReachTicks { get; init; }
}

/// <summary>
/// Records a take from MIDI input events (FR-N06, N08, N09, N25, N26, N27, N32; BR-GH12, 15, 16, 17). It has no device and no song: the caller gives the
/// clock times with each event and the tempo map, so tests feed exact numbers (BR-GH24). It changes nothing in the song; the edit comes later.
/// </summary>
public sealed class RollTakeRecorder
{
    public const int LowestOffsetMilliseconds = -150;
    public const int HighestOffsetMilliseconds = 150;

    /// <summary>A key held for less than this is an accidental touch and is ignored (BR-GH16).</summary>
    public const double ShortestNoteMilliseconds = 20;

    /// <summary>"Close" for light tidying: a start at most 1/4 of the grid step from a grid line (FR-N26).</summary>
    public const int CloseFraction = 4;

    private const int DefaultStepTicks = 240;
    private const int FinestStepTicks = 60; // a 64th note

    private readonly Dictionary<(string Device, int Pitch), HeldNote> heldNotes = [];
    private readonly List<(double On, double Off, int Pitch, int Velocity)> finishedNotes = [];
    private readonly List<(double Down, double Up)> finishedPedals = [];
    private double? pedalDownAt;

    private RollTempoMap tempo = RollTempoMap.Steady(120);
    private double startClock;
    private double startSongMilliseconds;
    private long startTick;
    private double stepTicks = DefaultStepTicks;
    private int offsetMilliseconds;
    private double clockSpeed = 1;
    private RollTidying tidying = RollTidying.Light;
    private RollPlayOrder? playOrder;
    private double playStartMilliseconds;
    private bool isDrumTake;

    private readonly record struct HeldNote(double On, int Velocity);

    /// <summary>A note of the take with the run it was meant for (0 is the first).</summary>
    private readonly record struct TakenNote(RecordedNote Note, int Round);

    public bool IsRecording { get; private set; }

    /// <summary>The offset kept inside -150 to +150 ms (FR-N09).</summary>
    public static int ClampOffset(int milliseconds) => Math.Clamp(milliseconds, LowestOffsetMilliseconds, HighestOffsetMilliseconds);

    /// <summary>
    /// Starts a take at <paramref name="startTickInSong"/>, where the device clock reads <paramref name="clockMilliseconds"/>. A positive
    /// <paramref name="offsetMilliseconds"/> moves the recorded notes later, a negative one earlier (FR-N09). A grid step of 0 or less uses a sixteenth note.
    /// Starting again drops what the last take held. With a <paramref name="playOrderOfSong"/> (the song plays its bars in the order the play line follows) the
    /// take starts at the song time <paramref name="playStartSongMilliseconds"/> and every clock time becomes the written tick that was sounding; without one the
    /// song is taken as played in its written order, at the tempos of the map. <paramref name="clockSpeedFactor"/> is how much faster the song runs than the
    /// clock (play speed 150 percent = 1.5): the offset and the 20 ms rule are real time, so they are measured on the clock and not in song time.
    /// On a drum take (<paramref name="isDrumTake"/>) a key counts however short it was held, and two hits of one drum under 20 ms apart are one.
    /// </summary>
    public void Start(
        RollTempoMap tempoMap, long startTickInSong, double clockMilliseconds, double gridStepTicks, int offsetMilliseconds = 0, RollTidying tidying = RollTidying.Light,
        RollPlayOrder? playOrderOfSong = null, double playStartSongMilliseconds = 0, double clockSpeedFactor = 1, bool isDrumTake = false)
    {
        ArgumentNullException.ThrowIfNull(tempoMap);
        tempo = tempoMap;
        startTick = Math.Max(0, startTickInSong);
        startClock = clockMilliseconds;
        startSongMilliseconds = tempoMap.MillisecondsAt(startTick);
        stepTicks = gridStepTicks > 0 ? gridStepTicks : DefaultStepTicks;
        this.offsetMilliseconds = ClampOffset(offsetMilliseconds);
        clockSpeed = clockSpeedFactor > 0 ? clockSpeedFactor : 1;
        this.tidying = tidying;
        playOrder = playOrderOfSong;
        playStartMilliseconds = playStartSongMilliseconds;
        this.isDrumTake = isDrumTake;
        heldNotes.Clear();
        finishedNotes.Clear();
        finishedPedals.Clear();
        pedalDownAt = null;
        IsRecording = true;
    }

    /// <summary>One event of the device. Ignored when no take runs, when a key goes up that was never down, and when a pedal moves to where it already is.</summary>
    public void Feed(MidiInputEvent input)
    {
        if (!IsRecording)
        {
            return;
        }

        switch (input.Kind)
        {
            case MidiInputKind.NoteOn:
                KeyDown(input);
                break;
            case MidiInputKind.NoteOff:
                KeyUp(input.DeviceName, input.Key, input.Milliseconds);
                break;
            case MidiInputKind.Sustain when input.IsSustainDown:
                pedalDownAt ??= input.Milliseconds;
                break;
            case MidiInputKind.Sustain:
                PedalUp(input.Milliseconds);
                break;
        }
    }

    /// <summary>
    /// Ends the take at the clock time. Keys and the pedal still held end at the stop time (FR-N27). Returns an empty take when none was started.
    /// </summary>
    public RollTake Stop(double clockMilliseconds)
    {
        if (!IsRecording)
        {
            return new RollTake(startTick, startTick, [], []);
        }

        foreach (var held in heldNotes.ToList())
        {
            KeyUp(held.Key.Device, held.Key.Pitch, clockMilliseconds);
        }

        PedalUp(clockMilliseconds);
        IsRecording = false;
        var runs = RunsUntil(clockMilliseconds);
        var taken = Presses().Select(finished => TakeNote(finished, runs)).OfType<TakenNote>().ToList();
        var playedBars = taken.SelectMany(BarsPlayedBy).ToHashSet();
        var kept = taken.Where(entry => !IsPlayedAgain(entry.Note.WrittenStartTick, entry.Round, runs, playedBars)).Select(entry => entry.Note);
        var notes = SeparateSharedPlaces([.. kept]).OrderBy(note => note.ExactStartTick).ThenBy(note => note.Pitch).ToList();
        var pedals = finishedPedals.SelectMany(pedal => PressesPerRun(pedal, runs))
            .Where(press => !IsPlayedAgain(press.Pedal.StartTick, press.Round, runs, playedBars))
            .Select(press => press.Pedal).ToList();
        var spans = playOrder is null ? null : RollPlayOrder.SpansOf(runs);
        int tidyReach = tidying == RollTidying.Light ? (int)(stepTicks / CloseFraction) : 0;
        return new RollTake(startTick, ExactTick(clockMilliseconds), notes, pedals, spans) { TidyReachTicks = tidyReach };
    }

    /// <summary>The unbroken stretches of written ticks the take played, in play order; empty when the song is taken in its written order.</summary>
    private IReadOnlyList<RollPlayedRun> RunsUntil(double stopClockMilliseconds) =>
        playOrder?.RunsBetween(playStartMilliseconds, SongMilliseconds(stopClockMilliseconds)) ?? [];

    /// <summary>
    /// The note of a finished key press and the run it was meant for; null when it has no length. A hit just before a jump that rounds up to the end of its
    /// run is meant for the first beat played next, not for the next bar on paper.
    /// </summary>
    private TakenNote? TakeNote((double On, double Off, int Pitch, int Velocity) finished, IReadOnlyList<RollPlayedRun> runs)
    {
        int round = PassOf(finished.On, runs);
        if (IsMeantForTheNextRun(ExactTick(finished.On), round, runs))
        {
            return NoteOfTheNextRun(finished, round, runs) is { } moved ? new TakenNote(moved, round + 1) : null;
        }

        return ToRecordedNote(finished, round, runs) is { } note ? new TakenNote(note, round) : null;
    }

    private bool IsMeantForTheNextRun(long pressedTick, int round, IReadOnlyList<RollPlayedRun> runs) =>
        round + 1 < runs.Count && pressedTick <= runs[round].UntilTick && SnapStart(pressedTick, stepTicks) >= runs[round].UntilTick;

    /// <summary>The note on the first tick of the next run; its exact start keeps the time the hit came early.</summary>
    private RecordedNote? NoteOfTheNextRun((double On, double Off, int Pitch, int Velocity) finished, int round, IReadOnlyList<RollPlayedRun> runs)
    {
        long pressedTick = ExactTick(finished.On);
        int playedLength = HitLength((int)LengthAlongRuns(pressedTick, finished.Off, round, runs));
        if (playedLength <= 0)
        {
            return null;
        }

        long runStart = runs[round + 1].FromTick;
        long playedStart = Math.Max(0, runStart - (runs[round].UntilTick - pressedTick));
        return NoteOnStep(finished.Pitch, finished.Velocity, playedStart, playedLength, stepTicks, runStart);
    }

    /// <summary>
    /// The time from the press of a hit meant for the next run to its release, in ticks. A release after a further jump ends the note where that run ends.
    /// </summary>
    private long LengthAlongRuns(long pressedTick, double offClock, int round, IReadOnlyList<RollPlayedRun> runs)
    {
        long releasedTick = ExactTick(offClock);
        int lastRound = PassOf(offClock, runs);
        if (lastRound == round)
        {
            return releasedTick - pressedTick;
        }

        var next = runs[round + 1];
        long inNextRun = lastRound == round + 1 ? releasedTick - next.FromTick : next.UntilTick - next.FromTick;
        return runs[round].UntilTick - pressedTick + inNextRun;
    }

    /// <summary>The written bars a note was played in: the one it starts in, and each one it is held into by a grid step or more.</summary>
    private IEnumerable<(int Round, long Bar)> BarsPlayedBy(TakenNote taken)
    {
        long bar = BarNumberOf(taken.Note.WrittenStartTick);
        yield return (taken.Round, bar);
        long end = taken.Note.WrittenStartTick + taken.Note.WrittenLengthTicks;
        while (tempo.Bars is { BarCount: > 0 } && end - BarStartOf(bar + 1) >= stepTicks)
        {
            bar++;
            yield return (taken.Round, bar);
        }
    }

    /// <summary>
    /// When the song played a written bar twice (a repeat), the last time something was played in that bar counts (BR-GH22): what an earlier round has there is
    /// left out. A bar in which the later round has nothing keeps the earlier round.
    /// </summary>
    private bool IsPlayedAgain(long tick, int round, IReadOnlyList<RollPlayedRun> runs, HashSet<(int Round, long Bar)> playedBars)
    {
        long bar = BarNumberOf(tick);
        return Enumerable.Range(round + 1, Math.Max(0, runs.Count - round - 1))
            .Any(later => tick >= runs[later].FromTick && tick < runs[later].UntilTick && playedBars.Contains((later, bar)));
    }

    /// <summary>The bar of a tick, counting on past the last bar in bars of its length; 0 for a tempo map made by hand, which knows no bars.</summary>
    private long BarNumberOf(long tick)
    {
        if (tempo.Bars is not { BarCount: > 0 } bars)
        {
            return 0;
        }

        long lastBarTicks = bars.BarEnd(bars.BarCount - 1) - bars.BarStart(bars.BarCount - 1);
        return tick < bars.SongEnd ? bars.BarAt(tick) : bars.BarCount + ((tick - bars.SongEnd) / lastBarTicks);
    }

    private long BarStartOf(long number)
    {
        var bars = tempo.Bars!;
        long lastBarTicks = bars.BarEnd(bars.BarCount - 1) - bars.BarStart(bars.BarCount - 1);
        return number < bars.BarCount ? bars.BarStart((int)number) : bars.SongEnd + ((number - bars.BarCount) * lastBarTicks);
    }

    /// <summary>The index of the run that was sounding at the clock time (the last run that had begun).</summary>
    private int PassOf(double clockMilliseconds, IReadOnlyList<RollPlayedRun> runs)
    {
        double songMilliseconds = SongMilliseconds(clockMilliseconds);
        int pass = 0;
        for (int index = 0; index < runs.Count && runs[index].StartMilliseconds <= songMilliseconds; index++)
        {
            pass = index;
        }

        return pass;
    }

    /// <summary>The song time of a clock time: where the music started, plus the time since the take began, moved by the offset.</summary>
    private double SongMilliseconds(double clockMilliseconds) => playStartMilliseconds + Math.Max(0, clockMilliseconds - startClock + OffsetInClock);

    /// <summary>The timing offset in the unit of the clock the recorder is fed: real time, so at another play speed it is that many song milliseconds more or fewer.</summary>
    private double OffsetInClock => offsetMilliseconds * clockSpeed;

    /// <summary>
    /// The notes of the take so far, for drawing them while it runs (FR-N16): the finished notes and the keys held now, which end at the clock time. Exact ticks,
    /// not rounded to the grid; nothing is changed. Empty when no take runs. A key held less than 20 ms is not shown yet, as it may be an accidental touch;
    /// a drum hit is shown at once.
    /// </summary>
    public IReadOnlyList<RollLiveNote> LiveNotes(double clockMilliseconds)
    {
        if (!IsRecording)
        {
            return [];
        }

        var notes = new List<RollLiveNote>();
        foreach (var finished in Presses())
        {
            AddLiveNote(notes, finished.On, finished.Off, finished.Pitch, finished.Velocity);
        }

        foreach (var (key, held) in heldNotes)
        {
            if (isDrumTake || IsLongEnough(held.On, clockMilliseconds))
            {
                AddLiveNote(notes, held.On, clockMilliseconds, key.Pitch, held.Velocity);
            }
        }

        return notes;
    }

    private void AddLiveNote(List<RollLiveNote> notes, double onClock, double offClock, int pitch, int velocity)
    {
        long start = ExactTick(onClock);
        long end = start + HitLength((int)(ExactTick(offClock) - start));
        if (end > start)
        {
            notes.Add(new RollLiveNote(pitch, velocity, start, end));
        }
    }

    private void KeyDown(MidiInputEvent input)
    {
        var key = (input.DeviceName, input.Key);
        if (heldNotes.ContainsKey(key))
        {
            // The same key went down again without going up: the first press ends where the second begins.
            KeyUp(input.DeviceName, input.Key, input.Milliseconds);
        }

        heldNotes[key] = new HeldNote(input.Milliseconds, input.Velocity);
    }

    private void KeyUp(string deviceName, int pitch, double clockMilliseconds)
    {
        if (!heldNotes.Remove((deviceName, pitch), out var held))
        {
            return;
        }

        // The 20 ms rule looks at how long the key was really held, before the timing offset moves anything.
        // A drum pad ends its note by itself, often at once, so there the length says nothing about a slip.
        if (!isDrumTake && !IsLongEnough(held.On, clockMilliseconds))
        {
            return;
        }

        finishedNotes.Add((held.On, clockMilliseconds, pitch, held.Velocity));
    }

    /// <summary>The 20 ms rule in real time: the clock runs at the play speed, so the time held is divided by it.</summary>
    private bool IsLongEnough(double downClock, double upClock) => (upClock - downClock) / clockSpeed >= ShortestNoteMilliseconds;

    /// <summary>A drum hit is at least one tick long; any other length stays as it is.</summary>
    private int HitLength(int ticks) => isDrumTake ? Math.Max(ticks, 1) : ticks;

    /// <summary>
    /// The finished key presses. On a drum take two hits of one drum less than 20 ms apart are one (a pad that fires twice): the time of the first,
    /// the louder velocity.
    /// </summary>
    private List<(double On, double Off, int Pitch, int Velocity)> Presses()
    {
        if (!isDrumTake)
        {
            return finishedNotes;
        }

        var hits = new List<(double On, double Off, int Pitch, int Velocity)>();
        var lastHitOfDrum = new Dictionary<int, int>();
        foreach (var press in finishedNotes.OrderBy(note => note.On))
        {
            if (lastHitOfDrum.TryGetValue(press.Pitch, out int last) && !IsLongEnough(hits[last].On, press.On))
            {
                hits[last] = hits[last] with { Velocity = Math.Max(hits[last].Velocity, press.Velocity) };
                continue;
            }

            lastHitOfDrum[press.Pitch] = hits.Count;
            hits.Add(press);
        }

        return hits;
    }

    private void PedalUp(double clockMilliseconds)
    {
        if (pedalDownAt is not { } down)
        {
            return;
        }

        finishedPedals.Add((down, clockMilliseconds));
        pedalDownAt = null;
    }

    /// <summary>A key still down when the song jumps ends where the run of its press ends: the bars between were not played.</summary>
    private RecordedNote? ToRecordedNote((double On, double Off, int Pitch, int Velocity) note, int round, IReadOnlyList<RollPlayedRun> runs)
    {
        long exactStart = ExactTick(note.On);
        long exactEnd = PassOf(note.Off, runs) == round ? ExactTick(note.Off) : runs[round].UntilTick;
        int exactLength = HitLength((int)(exactEnd - exactStart));
        if (exactLength <= 0)
        {
            return null;
        }

        return NoteOnStep(note.Pitch, note.Velocity, exactStart, exactLength, stepTicks);
    }

    /// <summary>The note written on the grid of this step; a note moved to the next run stays written at <paramref name="runStartTick"/>.</summary>
    private RecordedNote NoteOnStep(int pitch, int velocity, long playedStart, int playedLength, double step, long? runStartTick = null)
    {
        long writtenStart = runStartTick ?? SnapStart(playedStart, step);
        // The length is a whole number of steps, at least one, wherever the note starts.
        int writtenLength = (int)Math.Round(Math.Max(step, RollGrid.SnapDelta(playedLength, step)));
        bool tidyStart = tidying == RollTidying.Light && Math.Abs(playedStart - writtenStart) * CloseFraction <= step;
        long exactStart = tidyStart ? writtenStart : playedStart;
        return new RecordedNote(pitch, velocity, exactStart, playedLength, writtenStart, writtenLength) { TidiedTicks = (int)(playedStart - exactStart), RunStartTick = runStartTick };
    }

    /// <summary>
    /// Hits of one key that are rounded to the same place (played faster than the grid) are written finer, half a step at a time down to a 64th, until
    /// their places differ. Two that still share a place then are one, the louder.
    /// </summary>
    private List<RecordedNote> SeparateSharedPlaces(List<RecordedNote> notes)
    {
        double step = stepTicks;
        while (step > FinestStepTicks)
        {
            step = Math.Max(step / 2, FinestStepTicks);
            var shared = Enumerable.Range(0, notes.Count)
                .GroupBy(index => (notes[index].Pitch, notes[index].WrittenStartTick))
                .Where(place => place.Count() > 1)
                .SelectMany(place => place)
                .ToList();
            foreach (int index in shared)
            {
                var note = notes[index];
                notes[index] = NoteOnStep(note.Pitch, note.Velocity, note.ExactStartTick + note.TidiedTicks, note.ExactLengthTicks, step, note.RunStartTick);
            }
        }

        return [.. notes.GroupBy(note => (note.Pitch, note.WrittenStartTick)).Select(place => place.MaxBy(note => note.Velocity))];
    }

    /// <summary>The pedal as one press for each run it was down in, with that run: across a jump it does not cover the bars that were skipped.</summary>
    private IEnumerable<(RecordedPedal Pedal, int Round)> PressesPerRun((double Down, double Up) pedal, IReadOnlyList<RollPlayedRun> runs)
    {
        int first = PassOf(pedal.Down, runs);
        int last = PassOf(pedal.Up, runs);
        for (int round = first; round <= last; round++)
        {
            long start = round == first ? ExactTick(pedal.Down) : runs[round].FromTick;
            long end = round == last ? ExactTick(pedal.Up) : runs[round].UntilTick;
            if (end > start)
            {
                yield return (new RecordedPedal(start, (int)(end - start)), round);
            }
        }
    }

    /// <summary>The song tick of a device clock time: the time since the take began, moved by the offset, never before the take start.</summary>
    private long ExactTick(double clockMilliseconds)
    {
        // The song may play its bars in another order than written: then the tick is the one the play line shows at that song time.
        if (playOrder is not null)
        {
            return playOrder.TickAt(SongMilliseconds(clockMilliseconds), playStartMilliseconds);
        }

        double sinceStart = Math.Max(0, clockMilliseconds - startClock + OffsetInClock);
        return (long)Math.Round(tempo.TickAt(startSongMilliseconds + sinceStart), MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// The nearest line of the roll's grid, which counts from the start of each bar; a bar line is one too. Past the last bar the take adds bars as long
    /// as the last one, so the tick is snapped in the last bar and moved back. A tempo map made by hand knows no bars: its grid counts from tick 0.
    /// </summary>
    private long SnapStart(long tick, double step)
    {
        if (tempo.Bars is not { BarCount: > 0 } bars)
        {
            return RollGrid.SnapDelta(tick, step);
        }

        long lastBarTicks = bars.BarEnd(bars.BarCount - 1) - bars.BarStart(bars.BarCount - 1);
        long addedTicks = tick < bars.SongEnd ? 0 : ((tick - bars.SongEnd) / lastBarTicks + 1) * lastBarTicks;
        long inSong = tick - addedTicks;
        long line = RollGrid.Snap(bars, inSong, step);
        // In a bar the step does not divide, a key hit a moment before the next bar is nearer to the bar line than to the last step.
        long barEnd = bars.BarEnd(bars.BarAt(inSong));
        return addedTicks + (barEnd - inSong < Math.Abs(inSong - line) ? barEnd : line);
    }
}
