using AlphaTab.Model;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// A change of pitch, string or fret alone: it goes into the written notes as they are, without laying their bars out again, so ties, grace notes
/// and tuplets stay.
/// </summary>
internal static class RollRetune
{
    /// <summary>True when every changed note keeps its written time, no note is added or removed and the planner cut none.</summary>
    public static bool IsRetune(IReadOnlyList<PlacedNote> before, IReadOnlyList<PlacedNote> now, IReadOnlyList<PlacedNote> cutNotes)
    {
        var removed = new HashSet<PlacedNote>(before, ReferenceEqualityComparer.Instance);
        removed.ExceptWith(now);
        var added = Added(before, now);
        if (added.Count == 0 || added.Count != removed.Count)
        {
            return false;
        }

        foreach (var note in added)
        {
            if (note.Source is null || !removed.Remove(note.Source) || !KeepsTime(note, note.Source))
            {
                return false;
            }
        }

        var uncut = new HashSet<PlacedNote>(cutNotes, ReferenceEqualityComparer.Instance);
        return now.Where(note => !note.IsGrace).All(uncut.Contains);
    }

    /// <summary>The notes of the change: those that are not as they were read.</summary>
    public static List<PlacedNote> Added(IReadOnlyList<PlacedNote> before, IReadOnlyList<PlacedNote> now)
    {
        var asRead = new HashSet<PlacedNote>(before, ReferenceEqualityComparer.Instance);
        return [.. now.Where(note => !asRead.Contains(note))];
    }

    /// <summary>
    /// Gives every written part of each changed note its new pitch, string and fret. "" when done, else the refusal sentence (nothing is changed then).
    /// <paramref name="beats"/> are the planned beats, which hold the string chosen for each note.
    /// </summary>
    public static string Write(Staff staff, IReadOnlyList<(PlacedNote Note, Note First)> changes, IReadOnlyList<LayoutBeat> beats, HarmonicLosses harmonics)
    {
        var planned = beats.SelectMany(beat => beat.Notes).Where(entry => !entry.IsContinuation)
            .ToDictionary<BeatNote, Note>(entry => entry.Note.Template, ReferenceEqualityComparer.Instance);
        var writes = new List<(Note Written, BeatNote Place)>();
        foreach (var (note, first) in changes)
        {
            var place = note.IsGrace ? GracePlace(staff, note, first) : planned[note.Template];
            if (place is null)
            {
                return $"The note {NoteNames.ToName(note.Pitch)} cannot be played on a free string of this track.";
            }

            writes.AddRange(SkipRules.TieOf(first).Select(part => (part, place)));
        }

        foreach (var inBeat in writes.GroupBy(write => write.Written.Beat))
        {
            WriteBeat(staff, inBeat.Key, [.. inBeat], harmonics);
        }

        return "";
    }

    /// <summary>The beat finds notes by string and pitch, so every note is taken out before it changes and put back after.</summary>
    private static void WriteBeat(Staff staff, Beat beat, List<(Note Written, BeatNote Place)> writes, HarmonicLosses harmonics)
    {
        foreach (var write in writes)
        {
            beat.RemoveNote(write.Written);
        }

        foreach (var (written, place) in writes)
        {
            if (LayoutWriter.PlaceNote(staff, written, place))
            {
                harmonics.Count(place.Note);
            }

            beat.AddNote(written);
        }

        NoteCommand.NumberNotes(beat);
    }

    /// <summary>The place of a grace note, which the planner does not see: its own string, else a free one; null when no string can play it.</summary>
    private static BeatNote? GracePlace(Staff staff, PlacedNote note, Note first)
    {
        var values = new NotePerformance();
        if (!staff.IsStringed)
        {
            return new BeatNote(note, 0, 0, values, values);
        }

        var taken = first.Beat.Notes.Where(other => other != first).Select(other => (int)other.String).ToHashSet();
        int? chosen = note.StringNumber ?? StaffPitch.ChooseStrings(staff, [note.Pitch], taken, StaffPitch.HandPositionBefore(first.Beat))[0];
        if (chosen is not { } stringNumber)
        {
            return null;
        }

        int fret = StaffPitch.FretFor(staff, stringNumber, note.Pitch);
        return StaffPitch.FretFits(staff, fret) ? new BeatNote(note, stringNumber, fret, values, values) : null;
    }

    private static bool KeepsTime(PlacedNote note, PlacedNote source)
    {
        // The roll shows a grace note just before its beat, so only the place it is written at counts.
        if (note.WrittenStart != source.WrittenStart)
        {
            return false;
        }

        return note.IsGrace || (note.Start == source.Start && note.WrittenTicks == source.WrittenTicks && note.SoundTicks == source.SoundTicks);
    }
}
