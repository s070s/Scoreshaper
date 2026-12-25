using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Midi;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The stretch a loop, a Play or an export covers, in song milliseconds: where playing starts (and, for a loop, starts again), where it ends, and where the
/// notes that are held into it are struck again (null: they are not).
/// </summary>
internal sealed record SoundStretch(IReadOnlyList<double> Starts, double End, double? HeldAt);

/// <summary>
/// The edges of a stretch are cut by the clock, but a note written on a bar line can sound a little before it (swing, exact timing, a keyswitch). A note
/// written inside the stretch moves to its start, and one written at or after its end is left out. The length of the stretch stays the same.
/// </summary>
internal sealed class StretchNotes
{
    // A note held into the stretch for less than a sixteenth is not struck again.
    private const double LeastHeldTicks = 240;

    // A quarter note: wider than any rounding, so a note further from an edge cannot cross it.
    private const double NearEdgeTicks = 960;

    // The clock and the sound's own times round differently.
    private const double SameTimeMilliseconds = 2;
    private const double MillisecondsPerSecond = 1000;

    private readonly Score score;
    private readonly IReadOnlyList<PlayedMasterBar> playedBars;
    private readonly double tickShift;
    private readonly TempoClock clock;
    private readonly SoundTimeline sound;
    private readonly Dictionary<int, double> moved = [];
    private readonly HashSet<int> removed = [];
    private readonly HashSet<int> claimed = [];

    // The stretch's edges and held-note start in ticks, so most notes are ruled out by two comparisons.
    private long[] edgeTicks = [];
    private long heldTick;

    public StretchNotes(Score score, IReadOnlyList<PlayedMasterBar> playedBars, double tickShift, TempoClock clock, SoundTimeline sound)
    {
        this.score = score;
        this.playedBars = playedBars;
        this.tickShift = tickShift;
        this.clock = clock;
        this.sound = sound;
    }

    /// <summary>True for a note that can sound before the time it is written at: an exact start before it, or a keyswitch.</summary>
    public static bool IsEarly(Note note) => NotePerformances.Get(note) is { } values && (values.OffsetTicks < 0 || values.Keyswitch is not null);

    public SoundTimeline Fit(SoundStretch stretch)
    {
        edgeTicks = [.. stretch.Starts.Append(stretch.End).Where(double.IsFinite).Select(TickAtMilliseconds)];
        heldTick = TickAtMilliseconds(stretch.HeldAt ?? 0);
        foreach (var staff in score.Tracks.SelectMany(track => track.Staves))
        {
            Fit(staff, stretch);
        }

        return moved.Count == 0 && removed.Count == 0 ? sound : sound.Changed(moved, removed);
    }

    private void Fit(Staff staff, SoundStretch stretch)
    {
        // A "repeat the previous bar" mark plays the notes of another bar.
        int[] shownBars = SimileWriter.FindPlayedBars(staff);
        foreach (var pass in playedBars)
        {
            var bar = staff.Bars[shownBars[(int)pass.Bar.Index]];
            var beats = bar.Voices.Where(voice => !voice.IsEmpty).SelectMany(voice => voice.Beats).Where(beat => beat.GraceType == GraceType.None);
            foreach (var note in beats.SelectMany(beat => beat.Notes).Where(note => !note.IsTieDestination || NoteStrokes.IsPlayedInStrokes(note)))
            {
                double written = pass.StartTick + note.Beat.PlaybackStart;
                FitEdges(staff.Track, note, written, stretch);
                StrikeHeld(staff, note, written, stretch);
            }
        }
    }

    /// <summary>A note that sounds before the start it is written at or after, or before the end although it is written at or after it.</summary>
    private void FitEdges(Track track, Note note, double written, SoundStretch stretch)
    {
        if (!IsEarly(note) || NotePerformances.Get(note) is not { } values)
        {
            return;
        }

        double struck = Math.Max(0, written + tickShift + OpeningDelay(note.Beat, written) + values.OffsetTicks);
        FitEvent(track, (int)NotePerformanceMidi.KeyOf(note), struck, written, stretch);
        if (values.Keyswitch is { } keyswitch)
        {
            FitEvent(track, keyswitch, Math.Max(0, struck - KeyswitchMaps.LeadTicksOf(track)), written, stretch);
        }
    }

    // A song from a MIDI file has exact values on nearly every note, so the sound is searched only for the few that cross an edge.
    private void FitEvent(Track track, int key, double struck, double written, SoundStretch stretch)
    {
        if (!IsNearAnEdge(struck, written))
        {
            return;
        }

        double writtenAt = MillisecondsAt(written);
        if (!CrossesAnEdge(writtenAt, MillisecondsAt(struck), stretch) || Find(track, key, struck) is not { } on)
        {
            return;
        }

        double struckAt = sound.Events[on].Milliseconds;
        double tolerance = PlaybackEngine.EdgeToleranceMilliseconds;
        if (writtenAt >= stretch.End - tolerance)
        {
            if (struckAt < stretch.End - tolerance)
            {
                LeaveOut(on);
            }

            return;
        }

        foreach (double start in stretch.Starts.Where(start => IsEarlyFor(writtenAt, struckAt, start)).Take(1))
        {
            MoveTo(on, start);
        }
    }

    private bool IsNearAnEdge(double struck, double written)
    {
        foreach (long edge in edgeTicks)
        {
            if (edge >= struck - NearEdgeTicks && edge <= written + NearEdgeTicks)
            {
                return true;
            }
        }

        return false;
    }

    private static bool CrossesAnEdge(double writtenAt, double struckAt, SoundStretch stretch) =>
        IsEarlyFor(writtenAt, struckAt, stretch.End) || stretch.Starts.Any(start => IsEarlyFor(writtenAt, struckAt, start));

    /// <summary>Written at or after the edge, but sounding before it.</summary>
    private static bool IsEarlyFor(double writtenAt, double struckAt, double edge)
    {
        double limit = edge - PlaybackEngine.EdgeToleranceMilliseconds;
        return writtenAt >= limit && struckAt < limit;
    }

    /// <summary>A note struck before the start and written on past it (tied into the first beat, or long enough) is struck again there.</summary>
    private void StrikeHeld(Staff staff, Note note, double written, SoundStretch stretch)
    {
        if (stretch.HeldAt is not { } start || staff.IsPercussion || written >= heldTick)
        {
            return;
        }

        var last = note;
        while (last.TieDestination is { } next)
        {
            last = next;
        }

        double writtenLength = WrittenStart(last.Beat) + last.Beat.PlaybackDuration - WrittenStart(note.Beat);
        // The length is asked first: it rules out nearly every note.
        if (written + writtenLength - heldTick < LeastHeldTicks || MillisecondsAt(written) >= start - PlaybackEngine.EdgeToleranceMilliseconds)
        {
            return;
        }

        double struck = Math.Max(0, written + tickShift + OpeningDelay(note.Beat, written) + (NotePerformances.Get(note)?.OffsetTicks ?? 0));
        // A sound that was given a shorter length has ended before the start: nothing is held then.
        if (Find(staff.Track, (int)NotePerformanceMidi.KeyOf(note), struck) is { } on && EndOf(on) is { } off && sound.Events[off].Milliseconds > start)
        {
            MoveTo(on, start);
        }
    }

    // The first note after grace notes at the very start of the song is struck after them.
    private static double OpeningDelay(Beat beat, double written) => OpeningGraces.HeardStart(beat, written - beat.PlaybackStart) - beat.PlaybackStart;

    private static double WrittenStart(Beat beat) => beat.Voice.Bar.MasterBar.Start + beat.PlaybackStart;

    private long TickAtMilliseconds(double milliseconds) => clock.TickAt(milliseconds / MillisecondsPerSecond);

    private double MillisecondsAt(double tick) => clock.SecondsAt((long)Math.Round(tick)) * MillisecondsPerSecond;

    /// <summary>The note-on of the track's key at the tick that no other note has taken.</summary>
    private int? Find(Track track, int key, double tick)
    {
        double expected = MillisecondsAt(tick);
        int chunk = PlaybackMix.ChunkOf((int)track.Index);
        // The messages are in time order, so only those around the time are looked at.
        for (int index = sound.IndexAt(expected - SameTimeMilliseconds); index < sound.Events.Count; index++)
        {
            var message = sound.Events[index];
            if (message.Milliseconds > expected + SameTimeMilliseconds)
            {
                break;
            }

            if (message.IsNoteOn && message.Chunk == chunk && message.Data1 == key && claimed.Add(index))
            {
                return index;
            }
        }

        return null;
    }

    private int? EndOf(int on)
    {
        var struck = sound.Events[on];
        for (int index = on + 1; index < sound.Events.Count; index++)
        {
            var message = sound.Events[index];
            if (message.IsNoteOff && message.Chunk == struck.Chunk && message.Channel == struck.Channel && message.Data1 == struck.Data1)
            {
                return index;
            }
        }

        return null;
    }

    private void MoveTo(int on, double start)
    {
        moved[on] = start;
        // A note whose end would come before its moved start would sound for ever.
        if (EndOf(on) is { } off && sound.Events[off].Milliseconds <= start)
        {
            moved[off] = start + PlaybackEngine.EdgeToleranceMilliseconds;
        }
    }

    private void LeaveOut(int on)
    {
        removed.Add(on);
        if (EndOf(on) is { } off)
        {
            removed.Add(off);
        }
    }
}
