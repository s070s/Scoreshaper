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

    // Starts are whole ticks and the lengths of tuplet beats are not, so beats that meet may be a fraction apart.
    private const double RoundingTicks = 1;

    /// <summary>
    /// How long the note is written: its beat, and the beats of the notes tied after it. A tie that goes on after other beats counts from the start of
    /// the first piece to the end of the last one, as the note sounds through them. Ticks (a quarter note is 960).
    /// </summary>
    internal static int WrittenTicks(Note note)
    {
        double total = 0;
        bool hasGap = false;
        var last = note;
        for (var link = note; link is not null; link = link.TieDestination)
        {
            total += PianoRoll.TupletTime.ExactDuration(link.Beat);
            hasGap = hasGap || (link != note && StartsAfterGap(last.Beat, link.Beat));
            last = link;
        }

        if (hasGap)
        {
            total = PianoRoll.NoteCopies.StartOf(last.Beat) + PianoRoll.TupletTime.ExactDuration(last.Beat) - PianoRoll.NoteCopies.StartOf(note.Beat);
        }

        return (int)Math.Round(total);
    }

    /// <summary>True when the later beat does not start where the earlier one ends; a grace beat takes no time, so it never leaves a gap.</summary>
    internal static bool StartsAfterGap(Beat earlier, Beat later) => earlier.GraceType == GraceType.None && later.GraceType == GraceType.None
        && PianoRoll.NoteCopies.StartOf(later) - PianoRoll.NoteCopies.StartOf(earlier) - PianoRoll.TupletTime.ExactDuration(earlier) > RoundingTicks;

    /// <summary>How long a note sounds without a stored value: as written, and a grace note (written length 0) as long as alphaTab plays it.</summary>
    internal static int UnstoredTicks(Note note) =>
        note.Beat.GraceType == GraceType.None ? WrittenTicks(note) : (int)Math.Round(note.Beat.PlaybackDuration);

    /// <summary>How long the note sounds now: its MIDI sound length, else the length it has without one.</summary>
    internal static int SoundTicks(Note note) => NotePerformances.Get(note)?.LengthTicks ?? UnstoredTicks(note);

    /// <summary>The sound length to store: none when it equals the written length (a note without values sounds as written).</summary>
    internal static int? StoredTicks(Note note, int soundTicks) => soundTicks == UnstoredTicks(note) ? null : soundTicks;

    /// <summary>
    /// Something else than the written length decides how long the note sounds (palm mute, dead note, staccato, let ring or a legato slide) and no
    /// exact length is stored: the tools that only shape a length leave such a note's length alone.
    /// </summary>
    internal static bool SoundsByItsMarks(Note note) => NotePerformances.Get(note)?.LengthTicks is null
        && (note.IsPalmMute || note.IsDead || note.IsStaccato || note.IsLetRing || GoesOnByLegatoSlide(note));

    /// <summary>
    /// A mark that decides how long the note sounds (palm mute, dead note, staccato or let ring) was turned on: the exact length, which would win over
    /// the mark, goes. It stands for the whole tie on its first note, so the undo record must hold that note's beat too.
    /// </summary>
    internal static void LetMarkDecide(Note note) => ForgetExactLength(SkipRules.FirstOfTie(note));

    /// <summary>For Humanize and Randomize: also a grace note without an exact length keeps its short sound; only its start and velocity change.</summary>
    internal static bool KeepsItsLength(Note note) =>
        SoundsByItsMarks(note) || (note.Beat.GraceType != GraceType.None && NotePerformances.Get(note)?.LengthTicks is null);

    // The sound goes on into the note slid to, and that hangs on the last piece of the tie.
    private static bool GoesOnByLegatoSlide(Note note)
    {
        var last = SkipRules.TieOf(note)[^1];
        return last.SlideOutType == SlideOutType.Legato && last.SlideTarget is not null;
    }

    /// <summary>Takes the note's exact sound length away (it sounds as written again); its other values stay.</summary>
    internal static void ForgetExactLength(Note note)
    {
        if (NotePerformances.Get(note) is { LengthTicks: not null } values)
        {
            NotePerformances.Set(note, values with { LengthTicks = null });
        }
    }

    /// <summary>A note that goes on tied carries no exact length, and a note of its own keeps it only when it is written as long as the one it is a copy of.</summary>
    internal static void ForgetExactLengthOfCopy(Note copy, int sourceTicks)
    {
        if (copy.IsTieDestination || WrittenTicks(copy) != sourceTicks)
        {
            ForgetExactLength(copy);
        }
    }

    /// <summary>A note that goes on a tied note before it does not start a sound of its own; its origin carries the whole sound.</summary>
    internal static bool StartsSound(Note note) => !note.IsTieDestination;
}

/// <summary>
/// The written lengths of the held notes of some beats before a command changes them. An exact sound length stands for the whole tie on its first
/// note, so it goes when that length has changed. Taken before the change; the command's undo record holds the beats of the first notes.
/// </summary>
internal sealed class WrittenLengths
{
    private readonly Dictionary<Note, (Note First, int Ticks)> before = [];
    private readonly Dictionary<Beat, int> beatsBefore = [];

    public static WrittenLengths Of(IEnumerable<Beat> beats)
    {
        var lengths = new WrittenLengths();
        foreach (var beat in beats)
        {
            lengths.beatsBefore[beat] = (int)Math.Round(PianoRoll.TupletTime.ExactDuration(beat));
            foreach (var note in beat.Notes)
            {
                var first = SkipRules.FirstOfTie(note);
                lengths.before[note] = (first, NoteLength.WrittenTicks(first));
            }
        }

        return lengths;
    }

    /// <summary>After the bars are finished: the first notes whose written length is another now, and the notes that were held and now sound by themselves.</summary>
    public void ForgetWhereChanged()
    {
        foreach (var (note, (first, ticks)) in before)
        {
            if (NoteLength.WrittenTicks(first) != ticks)
            {
                NoteLength.ForgetExactLength(first);
            }

            if (note != first && !note.IsTieDestination)
            {
                NoteLength.ForgetExactLength(note);
            }
        }
    }

    /// <summary>The same for the beats made as copies; <paramref name="copies"/> names each with the beat it was copied from (the notes in the same order).</summary>
    public void ForgetOnCopies(IEnumerable<(Beat Copy, Beat Source)> copies)
    {
        foreach (var (copy, source) in copies)
        {
            for (int index = 0; index < copy.Notes.Count; index++)
            {
                // A chord cut into fewer notes has other places for them; each note then counts as long as the source's beat was.
                var sourceNote = source.Notes.Count == copy.Notes.Count ? source.Notes[index] : null;
                int sourceTicks = sourceNote is not null && before.TryGetValue(sourceNote, out var held) ? held.Ticks : beatsBefore[source];
                NoteLength.ForgetExactLengthOfCopy(copy.Notes[index], sourceTicks);
            }
        }
    }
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
