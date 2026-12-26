using AlphaTab.Model;
using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// Where a take goes and how its notes are written: the track, staff and voice that were active when recording started, and the roll's grid (FR-N23).
/// <paramref name="Track"/> is the track itself: its place in the song may change while the take runs (null: the index alone is trusted).
/// </summary>
public readonly record struct RollRecordingTarget(int TrackIndex, int StaffIndex, int VoiceIndex, int GridStepTicks, GridTuplet TripletGrid, Track? Track = null);

/// <summary>
/// What ended a recording: the command that writes the take (null when nothing was played, so there is no undo step) and one plain line for the status
/// (why it stopped, and what happened to the take). <paramref name="NoteCount"/> is the number of notes of the take.
/// </summary>
public sealed record RollRecordingResult(RollRecordTakeCommand? Command, string Message, int NoteCount = 0, Track? Track = null, RollTakeBars? Bars = null)
{
    public const string BarsGoneSentence = "The bars of the take are no longer in this song, so the take was not written.";

    public const string TrackGoneSentence = "The track of the take is no longer in this song, so the take was not written.";

    /// <summary>
    /// The command that writes the take into <paramref name="score"/>, with the track looked up again by the track itself (an edit during the take may have moved
    /// it to another index), and with its bars where they are now (<see cref="RollTakeBars"/>). Command is null, with a plain sentence, when the song has no such
    /// track (it was deleted, or another song is open now) or none of the bars the notes were played in.
    /// With no command to write, or no track kept, the command is returned as it is.
    /// </summary>
    public (RollRecordTakeCommand? Command, string Problem) CommandIn(Score score)
    {
        if (Command is null || Track is null)
        {
            return (Command, "");
        }

        int index = score.Tracks.IndexOf(Track);
        if (index < 0)
        {
            return (null, TrackGoneSentence);
        }

        var take = Bars?.Move(Command.Take, score) ?? Command.Take;
        if (take.Notes.Count == 0)
        {
            return (null, BarsGoneSentence);
        }

        bool isAsRecorded = index == Command.TrackIndex && ReferenceEquals(take, Command.Take);
        return (isAsRecorded ? Command : Command.For(index, take), "");
    }
}

/// <summary>
/// One recording of the piano roll without any window or device (FR-N06, FR-N16, FR-N18, FR-N27; BR-GH4, BR-GH8, BR-GH12, BR-GH24): it owns a
/// <see cref="RollTakeRecorder"/> and the clock of the take. The app gives it the device events and the clock; tests give it fake ones.
/// The device clock runs in real time, the song at the play speed (50 to 150 percent): the session turns every clock time into song time before the recorder
/// sees it, so a take played at a slower speed is written at the song's own tempo. Keys pressed during the count-in, before the music starts, are not part
/// of the take. It changes nothing in the song: <see cref="Stop"/> hands back the command and the caller applies it as one edit.
/// </summary>
public sealed class RollRecordingSession
{
    private const double PercentPerWhole = 100;

    /// <summary>
    /// A key pressed up to this long before the first beat still counts, as played on the beat: players hit the first note a moment early. Anything earlier is
    /// the count-in and stays out. Measured on the device clock, after the timing offset.
    /// </summary>
    public const double EarlyWindowMilliseconds = 50;

    private const string NothingPlayed = "Nothing was played, so the song stays as it is.";
    private const string SleptSentence = "The PC was asleep, so recording stopped.";

    private readonly RollTakeRecorder recorder = new();
    private RollRecordingTarget target;
    private RollTakeBars? bars;
    private double startClock;
    private double speedFactor = 1;
    private int offsetMilliseconds;
    private double startSongMilliseconds;
    private Func<double?>? placeBeforeSleep;

    /// <summary>The pedal pressed during the count-in and not lifted yet; null when there is none.</summary>
    private MidiInputEvent? pedalFromCountIn;

    public bool IsRecording => recorder.IsRecording;

    /// <summary>
    /// Starts a take at <paramref name="startTick"/>. <paramref name="startSongMilliseconds"/> is the song time where the music starts and
    /// <paramref name="heardSongMilliseconds"/> the song time heard when the device clock read <paramref name="clockMilliseconds"/> (before the start while a count-in
    /// runs), so the clock time of the first beat is known. Starting again drops the take that ran. <paramref name="playOrder"/> is how the song plays its bars when
    /// that is not the written order (repeats): every note then lands in the written bar that was sounding; null takes the written order.
    /// <paramref name="sleptAt"/> answers with the song time reached before the PC slept (<see cref="PlaybackEngine.PlaceBeforeSleep"/>), null while it has not.
    /// </summary>
    public void Start(
        RollTempoMap tempoMap, long startTick, double startSongMilliseconds, double heardSongMilliseconds, double clockMilliseconds, int speedPercent,
        RollRecordingTarget recordingTarget, int offsetMilliseconds, RollTidying tidying, RollPlayOrder? playOrder = null, Func<double?>? sleptAt = null)
    {
        this.startSongMilliseconds = startSongMilliseconds;
        pedalFromCountIn = null;
        placeBeforeSleep = sleptAt;
        speedFactor = Math.Clamp(speedPercent, PlaybackEngine.SlowestSpeedPercent, PlaybackEngine.FastestSpeedPercent) / PercentPerWhole;
        startClock = clockMilliseconds + ((startSongMilliseconds - heardSongMilliseconds) / speedFactor);
        target = recordingTarget;
        bars = RollTakeBars.Of(recordingTarget.Track);
        this.offsetMilliseconds = RollTakeRecorder.ClampOffset(offsetMilliseconds);
        // The exact step of a tuplet grid (a 7:4 sixteenth is 137.14 ticks), so the lines do not drift along the bar.
        double step = recordingTarget.TripletGrid.ExactStepTicks(recordingTarget.GridStepTicks);
        bool isDrumTake = recordingTarget.Track is { } track && RollDrumRows.IsDrumView(track.Staves[recordingTarget.StaffIndex]);
        recorder.Start(tempoMap, startTick, startClock, step, offsetMilliseconds, tidying, playOrder, startSongMilliseconds, speedFactor, isDrumTake);
    }

    /// <summary>
    /// One event of a device. Ignored when no take runs, and a key or pedal that goes down before the music started (during the count-in), except within
    /// <see cref="EarlyWindowMilliseconds"/> of the first beat: that one is taken as played on the beat. A pedal that is still held when the music starts
    /// counts from the start of the take (R1-U07-011).
    /// </summary>
    public void Feed(MidiInputEvent input)
    {
        bool goesDown = input.Kind == MidiInputKind.NoteOn || (input.Kind == MidiInputKind.Sustain && input.IsSustainDown);
        bool isInCountIn = input.Milliseconds + offsetMilliseconds < startClock - EarlyWindowMilliseconds;
        if (!recorder.IsRecording)
        {
            return;
        }

        // A lift just before the first beat is still a lift before the start.
        bool isLiftedBeforeStart = input.Kind == MidiInputKind.Sustain && !input.IsSustainDown && input.Milliseconds + offsetMilliseconds < startClock;
        if (isLiftedBeforeStart)
        {
            pedalFromCountIn = null;
        }

        if (goesDown && isInCountIn)
        {
            if (input.Kind == MidiInputKind.Sustain)
            {
                pedalFromCountIn = input;
            }

            return;
        }

        if (!isInCountIn)
        {
            PressPedalFromCountIn();
        }

        double at = SongClock(input.Milliseconds);
        if (SleepEnd() is { } end && at > end)
        {
            // Played after the place reached before the sleep: no new note, and a key still held ends there.
            if (goesDown)
            {
                return;
            }

            at = end;
        }

        recorder.Feed(input with { Milliseconds = at });
    }

    /// <summary>The notes played so far, for drawing them (FR-N16).</summary>
    public IReadOnlyList<RollLiveNote> LiveNotes(double clockMilliseconds) => recorder.LiveNotes(EndOfTake(clockMilliseconds));

    /// <summary>
    /// Ends the take at the clock time (held keys end there, FR-N27). <paramref name="reason"/> is why it ended when that was not the person's own stop (a keyboard
    /// unplugged, BR-GH4); it leads the message. With no note played the command is null.
    /// </summary>
    public RollRecordingResult Stop(double clockMilliseconds, string reason = "")
    {
        if (!recorder.IsRecording)
        {
            return new RollRecordingResult(null, "");
        }

        if (SleepEnd() is not null)
        {
            reason = reason.Length == 0 ? SleptSentence : Joined(SleptSentence, reason);
        }

        // A take stopped during the count-in has no start for the pedal to count from.
        if (clockMilliseconds >= startClock)
        {
            PressPedalFromCountIn();
        }

        var take = recorder.Stop(EndOfTake(clockMilliseconds));
        if (take.Notes.Count == 0)
        {
            return new RollRecordingResult(null, Joined(reason, NothingPlayed));
        }

        var command = new RollRecordTakeCommand(target.TrackIndex, target.StaffIndex, target.VoiceIndex, take, target.GridStepTicks, target.TripletGrid);
        return new RollRecordingResult(command, reason, take.Notes.Count, target.Track, bars);
    }

    /// <summary>Drops the take without a result (the song was closed).</summary>
    public void Cancel() => recorder.Stop(startClock);

    private void PressPedalFromCountIn()
    {
        if (pedalFromCountIn is not { } pedal)
        {
            return;
        }

        pedalFromCountIn = null;
        // The recorder adds the timing offset to every time, so it is taken off here to land on the start.
        recorder.Feed(pedal with { Milliseconds = startClock - offsetMilliseconds });
    }

    /// <summary>A device clock time as the clock the recorder counts in: the time since the first beat, stretched by the play speed.</summary>
    private double SongClock(double clockMilliseconds) => startClock + ((clockMilliseconds - startClock) * speedFactor);

    /// <summary>
    /// Where the take ends, for every way of ending it: the clock time now, or after a sleep of the PC the place the song had reached. Only the song time
    /// comes from the player: its clock and the keyboard's have different zero points.
    /// </summary>
    private double EndOfTake(double clockMilliseconds) => SleepEnd() ?? SongClock(clockMilliseconds);

    // The place before the sleep as the clock the recorder counts in; the recorder adds the timing offset again.
    private double? SleepEnd() =>
        placeBeforeSleep?.Invoke() is { } place ? startClock + (place - startSongMilliseconds) - (offsetMilliseconds * speedFactor) : null;

    private static string Joined(string first, string second) => first.Length == 0 ? second : $"{first} {second}";
}
