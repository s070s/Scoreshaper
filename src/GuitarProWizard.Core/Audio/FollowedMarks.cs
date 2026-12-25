using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Core.Audio;

/// <summary>
/// The notes of the unsure marks as they are before one change of the song, held for that change only: <see cref="After"/> says for each mark whether it
/// goes (its note was corrected or is gone) or where it is now. Each mark is looked up at its own place, so no walk over the song is needed.
/// </summary>
internal sealed class FollowedMarks
{
    // Lengths are sums of tuplet fractions, so they are compared with a little room.
    private const double SameTicks = 0.5;

    /// <summary>A note by what makes it the same one in a copy of its bar: where it starts in the song, its pitch and its string.</summary>
    private readonly record struct Onset(long Start, int Pitch, int String);

    /// <summary>
    /// The note of a mark before the change. <paramref name="Beside"/> are the notes that started with it on its track, <paramref name="Inside"/> the
    /// ones that already started while it sounded.
    /// </summary>
    private sealed record Held(Note Note, Track Track, Onset Onset, double Length, IReadOnlySet<Note> Beside, IReadOnlySet<Onset> Inside);

    private readonly Score score;
    private readonly IReadOnlyList<NoteMark> marks;
    private readonly List<Held?> held = [];

    private FollowedMarks(Score score, IReadOnlyList<NoteMark> marks)
    {
        this.score = score;
        this.marks = marks;
    }

    public static FollowedMarks Capture(Score score, IReadOnlyList<NoteMark> marks)
    {
        var followed = new FollowedMarks(score, marks);
        var taken = new HashSet<Note>();
        foreach (var mark in marks)
        {
            var note = AudioReview.FindNote(score, mark, taken);
            if (note is not null)
            {
                taken.Add(note);
            }

            followed.held.Add(note is null ? null : followed.Hold(FirstPiece(note)));
        }

        return followed;
    }

    /// <summary>Each mark as it is after the command, in the order of the captured list; null for a mark that goes.</summary>
    public List<NoteMark?> After(IEditCommand command)
    {
        bool isCarried = command is ICarriesMarks { CarriesMarks: true };
        var taken = new HashSet<Note>();
        var found = new Note?[marks.Count];

        // Notes that are still in the song take their mark first, so a mark whose note was replaced cannot take theirs.
        for (int index = 0; index < marks.Count; index++)
        {
            if (held[index] is { } before && IsInSong(before.Note) && (isCarried || IsUnchanged(before, before.Note)) && taken.Add(before.Note))
            {
                found[index] = before.Note;
            }
        }

        for (int index = 0; index < marks.Count; index++)
        {
            if (found[index] is null && held[index] is { } before && !IsInSong(before.Note))
            {
                found[index] = Replacement(before, command, taken);
            }
        }

        return [.. marks.Select((mark, index) => found[index] is { } note ? Moved(mark, held[index]!, FirstPiece(note)) : null)];
    }

    private Held Hold(Note note)
    {
        var track = note.Beat.Voice.Bar.Staff.Track;
        var onset = OnsetOf(note);
        double length = LengthOf(note);
        var inside = NotesStartingIn(track, onset.Start + 1, onset.Start + (long)length).Select(OnsetOf).ToHashSet();
        var beside = NotesStartingAt(track, onset.Start).ToHashSet();
        return new Held(note, track, onset, length, beside, inside);
    }

    /// <summary>
    /// The note that took the place of one that left the song, or null when there is none: the mark's note was changed or taken out. The piano roll
    /// writes every note of a changed bar as a copy; moving notes to other tracks makes new ones there. A command that only carries music along
    /// keeps its other notes, so nothing is looked for then (a deleted bar must not give its mark to the same note of the next bar).
    /// </summary>
    private Note? Replacement(Held before, IEditCommand command, HashSet<Note> taken)
    {
        bool isCarried = command is ICarriesMarks { CarriesMarks: true };
        var moves = command as IMovesNotesToTracks;
        if (isCarried && moves is null)
        {
            return null;
        }

        IEnumerable<Track> otherTracks = moves?.TargetTracks.Select(index => score.Tracks[index]) ?? [];
        var replacement = otherTracks.Prepend(before.Track)
            .SelectMany(track => NotesStartingAt(track, before.Onset.Start))
            .Where(note => !taken.Contains(note) && IsCopyOf(before, note, isCarried))
            // Of two notes of one pitch (a unison on two strings) the one on the mark's string is it.
            .OrderBy(note => StringOf(note) == before.Onset.String ? 0 : 1)
            .FirstOrDefault();
        if (replacement is not null)
        {
            taken.Add(replacement);
        }

        return replacement;
    }

    /// <summary>A move keeps the pitch and may change the string; anything else must leave the note as it was.</summary>
    private bool IsCopyOf(Held before, Note note, bool isCarried)
    {
        // A note that was there before the change is another note, not a copy of this one.
        if (note.IsTieDestination || before.Beside.Contains(note))
        {
            return false;
        }

        return isCarried ? EditorCursor.SoundOf(note) == before.Onset.Pitch : IsUnchanged(before, note);
    }

    private bool IsUnchanged(Held before, Note note) =>
        EditorCursor.SoundOf(note) == before.Onset.Pitch && StringOf(note) == before.Onset.String && HasSameLength(before, note);

    /// <summary>Also true for a note that is shorter only because a note the change brought starts where it now ends.</summary>
    private bool HasSameLength(Held before, Note note)
    {
        double length = LengthOf(note);
        if (Math.Abs(length - before.Length) < SameTicks)
        {
            return true;
        }

        if (length > before.Length)
        {
            return false;
        }

        long end = StartOf(note.Beat) + (long)Math.Round(length);
        return NotesStartingAt(before.Track, end).Any(other => other != note && !before.Inside.Contains(OnsetOf(other)));
    }

    private static NoteMark Moved(NoteMark mark, Held before, Note note)
    {
        var bar = note.Beat.Voice.Bar;
        // A tool that moves the pitch moves "heard as" with it, so the sentence of the side panel still fits.
        int moved = EditorCursor.SoundOf(note) - before.Onset.Pitch;
        return mark with
        {
            Track = (int)bar.Staff.Track.Index,
            Bar = (int)bar.Index,
            TickInBar = (int)note.Beat.PlaybackStart,
            String = StringOf(note),
            Pitch = mark.Pitch + moved,
            HeardAsPitch = mark.HeardAsPitch + moved,
        };
    }

    private bool IsInSong(Note note) => Selection.Holds(score, note);

    private static int StringOf(Note note) => note.IsStringed ? (int)note.String : 0;

    private static long StartOf(Beat beat) => (long)beat.Voice.Bar.MasterBar.Start + (long)beat.PlaybackStart;

    private static Onset OnsetOf(Note note) => new(StartOf(note.Beat), EditorCursor.SoundOf(note), StringOf(note));

    /// <summary>The note a tie starts with (the note itself when it is not tied).</summary>
    private static Note FirstPiece(Note note)
    {
        while (note.IsTieDestination && note.TieOrigin is { } origin)
        {
            note = origin;
        }

        return note;
    }

    /// <summary>The written length in ticks, all tied pieces together.</summary>
    private double LengthOf(Note note)
    {
        double length = note.Beat.DisplayDuration;
        for (var piece = note.TieDestination; piece is { IsTieDestination: true } && IsInSong(piece); piece = piece.TieDestination)
        {
            length += piece.Beat.DisplayDuration;
        }

        return length;
    }

    private IEnumerable<Note> NotesStartingAt(Track track, long start) => NotesStartingIn(track, start, start + 1);

    /// <summary>The notes of every staff and voice of the track that start from <paramref name="from"/> up to (not at) <paramref name="to"/>.</summary>
    private IEnumerable<Note> NotesStartingIn(Track track, long from, long to)
    {
        // A track that left the song has no notes in it any more.
        if (!ReferenceEquals(score.Tracks.ElementAtOrDefault((int)track.Index), track))
        {
            yield break;
        }

        for (int bar = BarAt(from); bar < score.MasterBars.Count && score.MasterBars[bar].Start < to; bar++)
        {
            var beats = track.Staves.SelectMany(staff => staff.Bars[bar].Voices).SelectMany(voice => voice.Beats);
            foreach (var note in beats.Where(beat => StartOf(beat) >= from && StartOf(beat) < to).SelectMany(beat => beat.Notes))
            {
                yield return note;
            }
        }
    }

    /// <summary>The index of the bar the tick is in; halved each step, as a walk over the bars for each mark is slow for a long song.</summary>
    private int BarAt(long tick)
    {
        int low = 0;
        int high = score.MasterBars.Count - 1;
        while (low < high)
        {
            int middle = (low + high + 1) / 2;
            bool startsAfter = score.MasterBars[middle].Start > tick;
            low = startsAfter ? low : middle;
            high = startsAfter ? middle - 1 : high;
        }

        return low;
    }
}
