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

    /// <summary>How much longer the exact note is than the written one, in ticks (negative when shorter).</summary>
    public int LengthOffsetTicks => ExactLengthTicks - WrittenLengthTicks;
}

/// <summary>A stretch where the sustain pedal was down, in exact ticks.</summary>
public readonly record struct RecordedPedal(long StartTick, int LengthTicks);

/// <summary>A note of a take that is still being played or just finished, for drawing: exact ticks (FR-N16).</summary>
public readonly record struct RollLiveNote(int Pitch, int Velocity, long StartTick, long EndTick);

/// <summary>One take, from record start to stop (BR-GH12). Notes are in the order they start, then by pitch.</summary>
public sealed record RollTake(long StartTick, long EndTick, IReadOnlyList<RecordedNote> Notes, IReadOnlyList<RecordedPedal> Pedals);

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

    private readonly Dictionary<(string Device, int Pitch), HeldNote> heldNotes = [];
    private readonly List<(double On, double Off, int Pitch, int Velocity)> finishedNotes = [];
    private readonly List<(double Down, double Up)> finishedPedals = [];
    private double? pedalDownAt;

    private RollTempoMap tempo = RollTempoMap.Steady(120);
    private double startClock;
    private double startSongMilliseconds;
    private long startTick;
    private int stepTicks = DefaultStepTicks;
    private int offsetMilliseconds;
    private RollTidying tidying = RollTidying.Light;

    private readonly record struct HeldNote(double On, int Velocity);

    public bool IsRecording { get; private set; }

    /// <summary>The offset kept inside -150 to +150 ms (FR-N09).</summary>
    public static int ClampOffset(int milliseconds) => Math.Clamp(milliseconds, LowestOffsetMilliseconds, HighestOffsetMilliseconds);

    /// <summary>
    /// Starts a take at <paramref name="startTickInSong"/>, where the device clock reads <paramref name="clockMilliseconds"/>. A positive
    /// <paramref name="offsetMilliseconds"/> moves the recorded notes later, a negative one earlier (FR-N09). A grid step of 0 or less uses a sixteenth note.
    /// Starting again drops what the last take held.
    /// </summary>
    public void Start(
        RollTempoMap tempoMap, long startTickInSong, double clockMilliseconds, int gridStepTicks, int offsetMilliseconds = 0, RollTidying tidying = RollTidying.Light)
    {
        ArgumentNullException.ThrowIfNull(tempoMap);
        tempo = tempoMap;
        startTick = Math.Max(0, startTickInSong);
        startClock = clockMilliseconds;
        startSongMilliseconds = tempoMap.MillisecondsAt(startTick);
        stepTicks = gridStepTicks > 0 ? gridStepTicks : DefaultStepTicks;
        this.offsetMilliseconds = ClampOffset(offsetMilliseconds);
        this.tidying = tidying;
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
        var notes = finishedNotes.Select(ToRecordedNote).OfType<RecordedNote>().OrderBy(note => note.ExactStartTick).ThenBy(note => note.Pitch).ToList();
        var pedals = finishedPedals.Select(ToRecordedPedal).OfType<RecordedPedal>().ToList();
        return new RollTake(startTick, ExactTick(clockMilliseconds), notes, pedals);
    }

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
            if (clockMilliseconds - held.On >= ShortestNoteMilliseconds)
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
        if (clockMilliseconds - held.On < ShortestNoteMilliseconds)
        {
            return;
        }

        finishedNotes.Add((held.On, clockMilliseconds, pitch, held.Velocity));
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

    private RecordedNote? ToRecordedNote((double On, double Off, int Pitch, int Velocity) note)
    {
        long exactStart = ExactTick(note.On);
        long exactEnd = ExactTick(note.Off);
        int exactLength = (int)(exactEnd - exactStart);
        if (exactLength <= 0)
        {
            return null;
        }

        long writtenStart = RoundToGrid(exactStart);
        int writtenLength = (int)Math.Max(stepTicks, RoundToGrid(exactLength));
        bool tidyStart = tidying == RollTidying.Light && Math.Abs(exactStart - writtenStart) * CloseFraction <= stepTicks;
        return new RecordedNote(note.Pitch, note.Velocity, tidyStart ? writtenStart : exactStart, exactLength, writtenStart, writtenLength);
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
        double sinceStart = Math.Max(0, clockMilliseconds - startClock + offsetMilliseconds);
        return (long)Math.Round(tempo.TickAt(startSongMilliseconds + sinceStart), MidpointRounding.AwayFromZero);
    }

    /// <summary>The nearest grid line (half a step rounds up); the grid counts from tick 0, as the roll's grid does.</summary>
    private long RoundToGrid(long ticks) => (ticks + stepTicks / 2) / stepTicks * stepTicks;
}
