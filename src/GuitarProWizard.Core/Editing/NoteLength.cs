using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// What the note-length tools share (Change durations, Remove overlap, Lengthen into gaps, Close gaps): the group of the Tools menus, a note's
/// written and sounding length, and the place where the next note of the staff starts. The sound length is the note's exact MIDI value
/// (<see cref="NotePerformance.LengthTicks"/>, none = the written length); a Guitar Pro save rounds a longer sound to let ring and warns once.
/// </summary>
public static class NoteLength
{
    /// <summary>The group of the note-length tools in the Tools menus.</summary>
    public const string Group = "Note length";

    /// <summary>How long the note is written: its beat, and the beats of the notes tied after it. Ticks (a quarter note is 960).</summary>
    internal static int WrittenTicks(Note note)
    {
        double total = 0;
        for (var link = note; link is not null; link = link.TieDestination)
        {
            total += PianoRoll.TupletTime.ExactDuration(link.Beat);
        }

        return (int)Math.Round(total);
    }

    /// <summary>How long the note sounds now: its MIDI sound length, else the written length.</summary>
    internal static int SoundTicks(Note note) => NotePerformances.Get(note)?.LengthTicks ?? WrittenTicks(note);

    /// <summary>The sound length to store: none when it equals the written length (a note without values sounds as written).</summary>
    internal static int? StoredTicks(Note note, int soundTicks) => soundTicks == WrittenTicks(note) ? null : soundTicks;

    /// <summary>A note that goes on a tied note before it does not start a sound of its own; its origin carries the whole sound.</summary>
    internal static bool StartsSound(Note note) => !note.IsTieDestination;
}

/// <summary>The starts of the notes of each staff, in time order, so "the next note" of a note is found fast (every voice of the staff counts).</summary>
internal sealed class NoteOnsets
{
    private readonly Dictionary<Staff, double[]> starts = [];

    /// <summary>The start of the first beat after the note's beat that starts a sound in the same staff (any voice); null when there is none.</summary>
    public double? NextAfter(Note note)
    {
        var staff = note.Beat.Voice.Bar.Staff;
        if (!starts.TryGetValue(staff, out var onsets))
        {
            onsets = StartsOf(staff);
            starts[staff] = onsets;
        }

        int found = Array.BinarySearch(onsets, VelocityNotes.StartOf(note));
        int next = found >= 0 ? found + 1 : ~found;
        return next < onsets.Length ? onsets[next] : null;
    }

    /// <summary>The ticks from the sound's start (the note's start plus its timing offset) to the next note's start; at least 1. Null when no note follows.</summary>
    public int? TicksToNext(Note note)
    {
        if (NextAfter(note) is not { } next)
        {
            return null;
        }

        double soundStart = VelocityNotes.StartOf(note) + (NotePerformances.Get(note)?.OffsetTicks ?? 0);
        return Math.Max(1, (int)Math.Floor(next - soundStart));
    }

    private static double[] StartsOf(Staff staff) =>
        [.. staff.Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats)
            .Where(beat => beat.Notes.Any(NoteLength.StartsSound))
            .Select(beat => beat.Voice.Bar.MasterBar.Start + beat.PlaybackStart)
            .Distinct().Order()];
}
