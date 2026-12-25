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
    long StartTick, long EndTick, IReadOnlyList<RecordedNote> Notes, IReadOnlyList<RecordedPedal> Pedals, IReadOnlyList<RollTickSpan>? PlayedSpans = null);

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

    private readonly record struct HeldNote(double On, int Velocity);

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
    /// </summary>
    public void Start(
        RollTempoMap tempoMap, long startTickInSong, double clockMilliseconds, double gridStepTicks, int offsetMilliseconds = 0, RollTidying tidying = RollTidying.Light,
        RollPlayOrder? playOrderOfSong = null, double playStartSongMilliseconds = 0, double clockSpeedFactor = 1)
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
        var notes = SeparateSharedPlaces([.. NotesOf(runs)]).OrderBy(note => note.ExactStartTick).ThenBy(note => note.Pitch).ToList();
        var pedals = finishedPedals.Select(ToRecordedPedal).OfType<RecordedPedal>().ToList();
        var spans = playOrder is null ? null : RollPlayOrder.SpansOf(runs);
        return new RollTake(startTick, ExactTick(clockMilliseconds), notes, pedals, spans);
    }

    /// <summary>The unbroken stretches of written ticks the take played, in play order; empty when the song is taken in its written order.</summary>
    private IReadOnlyList<RollPlayedRun> RunsUntil(double stopClockMilliseconds) =>
        playOrder?.RunsBetween(playStartMilliseconds, SongMilliseconds(stopClockMilliseconds)) ?? [];

    /// <summary>
    /// The notes of the take as written. When the song played a written bar twice during the take (a repeat), the later pass replaces the earlier one in that
    /// bar: a note of an earlier pass whose start lies in a stretch that a later pass played again is left out (BR-GH22).
    /// </summary>
    private IEnumerable<RecordedNote> NotesOf(IReadOnlyList<RollPlayedRun> runs)
    {
        foreach (var finished in finishedNotes)
        {
            if (ToRecordedNote(finished) is not { } note)
            {
                continue;
            }

            int pass = PassOf(finished.On, runs);
            bool isPlayedAgain = runs.Skip(pass + 1).Any(later => note.ExactStartTick >= later.FromTick && note.ExactStartTick < later.UntilTick);
            if (!isPlayedAgain)
            {
                yield return note;
            }
        }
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
    /// not rounded to the grid; nothing is changed. Empty when no take runs. A key held less than 20 ms is not shown yet, as it may be an accidental touch.
    /// </summary>
    public IReadOnlyList<RollLiveNote> LiveNotes(double clockMilliseconds)
    {
        if (!IsRecording)
        {
            return [];
        }

        var notes = new List<RollLiveNote>();
        foreach (var finished in finishedNotes)
        {
            AddLiveNote(notes, finished.On, finished.Off, finished.Pitch, finished.Velocity);
        }

        foreach (var (key, held) in heldNotes)
        {
            if (IsLongEnough(held.On, clockMilliseconds))
            {
                AddLiveNote(notes, held.On, clockMilliseconds, key.Pitch, held.Velocity);
            }
        }

        return notes;
    }

    private void AddLiveNote(List<RollLiveNote> notes, double onClock, double offClock, int pitch, int velocity)
    {
        long start = ExactTick(onClock);
        long end = ExactTick(offClock);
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
        if (!IsLongEnough(held.On, clockMilliseconds))
        {
            return;
        }

        finishedNotes.Add((held.On, clockMilliseconds, pitch, held.Velocity));
    }

    /// <summary>The 20 ms rule in real time: the clock runs at the play speed, so the time held is divided by it.</summary>
    private bool IsLongEnough(double downClock, double upClock) => (upClock - downClock) / clockSpeed >= ShortestNoteMilliseconds;

    private void PedalUp(double clockMilliseconds)
    {
        if (pedalDownAt is not { } down)
        {
            return;
        }

        finishedPedals.Add((down, clockMilliseconds));
        pedalDownAt = null;
    }

    private RecordedNote? ToRecordedNote((double On, double Off, int Pitch, int Velocity) note)
    {
        long exactStart = ExactTick(note.On);
        long exactEnd = ExactTick(note.Off);
        int exactLength = (int)(exactEnd - exactStart);
        if (exactLength <= 0)
        {
            return null;
        }

        return NoteOnStep(note.Pitch, note.Velocity, exactStart, exactLength, stepTicks);
    }

    /// <summary>The note written on the grid of this step.</summary>
    private RecordedNote NoteOnStep(int pitch, int velocity, long playedStart, int playedLength, double step)
    {
        long writtenStart = SnapStart(playedStart, step);
        // The length is a whole number of steps, at least one, wherever the note starts.
        int writtenLength = (int)Math.Round(Math.Max(step, RollGrid.SnapDelta(playedLength, step)));
        bool tidyStart = tidying == RollTidying.Light && Math.Abs(playedStart - writtenStart) * CloseFraction <= step;
        long exactStart = tidyStart ? writtenStart : playedStart;
        return new RecordedNote(pitch, velocity, exactStart, playedLength, writtenStart, writtenLength) { TidiedTicks = (int)(playedStart - exactStart) };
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
                notes[index] = NoteOnStep(note.Pitch, note.Velocity, note.ExactStartTick + note.TidiedTicks, note.ExactLengthTicks, step);
            }
        }

        return [.. notes.GroupBy(note => (note.Pitch, note.WrittenStartTick)).Select(place => place.MaxBy(note => note.Velocity))];
    }

    private RecordedPedal? ToRecordedPedal((double Down, double Up) pedal)
    {
        long start = ExactTick(pedal.Down);
        int length = (int)(ExactTick(pedal.Up) - start);
        return length > 0 ? new RecordedPedal(start, length) : null;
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
