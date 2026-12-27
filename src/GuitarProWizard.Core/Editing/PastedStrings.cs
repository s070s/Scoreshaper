using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>A hammer-on, pull-off or slide of pasted music: <paramref name="From"/> carries the mark, <paramref name="To"/> is the note it leads to.</summary>
internal sealed record PastedJoin(Note From, Note To);

/// <summary>The strings held for the joined notes of one pasted voice: one for each of these notes, and the strings each beat must leave to them.</summary>
internal sealed record PastedPlan(Dictionary<Note, int> Strings, Dictionary<Beat, HashSet<int>> Reserved);

/// <summary>
/// Strings for music pasted onto other strings, planned over all pasted beats of one voice. Until they are placed, the notes carry the strings and frets of
/// the staff they were copied from, so the joins are read from those.
/// </summary>
internal static class PastedStrings
{
    // alphaTab looks this many bars ahead for the note a hammer-on or slide leads to.
    private const int BarsAhead = 3;

    /// <summary>The joins of the pasted beats of a voice, in the order they play. A held part of the same note is no join.</summary>
    public static List<PastedJoin> JoinsOf(List<Beat> beats)
    {
        var joins = new List<PastedJoin>();
        for (int index = 0; index < beats.Count; index++)
        {
            foreach (var from in beats[index].Notes.Where(LeadsOn))
            {
                if (NextOnString(beats, index, (int)from.String) is { IsTieDestination: false } to)
                {
                    joins.Add(new PastedJoin(from, to));
                }
            }
        }

        return joins;
    }

    /// <summary>
    /// One string for all joined notes (a held note counts as one note with what it is held from), where one can play them all and no other group needs it
    /// meanwhile. Notes whose own string is still there take it first.
    /// </summary>
    public static PastedPlan Plan(List<Beat> beats, List<PastedJoin> joins, Dictionary<Note, int> pitches, ClipStaff source)
    {
        var plan = new PastedPlan([], []);
        var groups = GroupsOf(beats, joins);
        foreach (var group in groups.OrderBy(group => group.Any(note => KeptString(note, pitches[note], source) is not null) ? 0 : 1))
        {
            var span = SpanOf(beats, group);
            if (ChooseString(group, pitches, source, plan, span) is not { } chosen)
            {
                continue;
            }

            group.ForEach(note => plan.Strings[note] = chosen);
            foreach (var beat in span)
            {
                plan.Reserved.TryAdd(beat, []);
                plan.Reserved[beat].Add(chosen);
            }
        }

        return plan;
    }

    /// <summary>
    /// The string a pasted note keeps: the same one counted from the highest when the strings only moved together (Eb, D) and the note fits there, else a
    /// string on which it has its old fret (the same open pitch, capo included). Null when there is none.
    /// </summary>
    public static int? KeptString(Note note, int pitch, ClipStaff source, ISet<int>? takenStrings = null)
    {
        var staff = note.Beat.Voice.Bar.Staff;
        if (!source.IsStringed || note.String < 1)
        {
            return null;
        }

        int place = PlaceFromHighest(note, source);
        if (MovedTogether(staff, source) && takenStrings?.Contains(place) != true && StaffPitch.FretFits(staff, StaffPitch.FretFor(staff, place, pitch)))
        {
            return place;
        }

        return StaffPitch.StringWithFret(staff, Math.Max(place, 1), pitch, (int)note.Fret, takenStrings);
    }

    /// <summary>
    /// Takes the marks off the joins that no longer lead to their note on the new strings, so that none goes to another note. The bar of each, counted
    /// from 1.
    /// </summary>
    public static List<int> TakeOffLost(List<Beat> beats, List<PastedJoin> joins)
    {
        var lost = joins.Where(join => NextOnString(beats, beats.IndexOf(join.From.Beat), (int)join.From.String) != join.To).ToList();
        foreach (var from in lost.Select(join => join.From))
        {
            from.IsHammerPullOrigin = false;
            if (IsSlideToNote(from))
            {
                from.SlideOutType = SlideOutType.None;
            }
        }

        return lost.Select(join => (int)join.From.Beat.Voice.Bar.Index + 1).ToList();
    }

    public static string LostSentence(List<int> bars)
    {
        if (bars.Count == 0)
        {
            return "";
        }

        var numbers = bars.Distinct().Order().ToList();
        string what = bars.Count == 1 ? "1 slide or hammer-on was left out" : $"{bars.Count} slides or hammer-ons were left out";
        return $"{what}, because no string holds both notes: {(numbers.Count == 1 ? "bar" : "bars")} {string.Join(", ", numbers)}.";
    }

    private static bool IsSlideToNote(Note note) => note.SlideOutType is SlideOutType.Shift or SlideOutType.Legato;

    private static bool LeadsOn(Note note) => note.IsHammerPullOrigin || IsSlideToNote(note);

    private static Note? NextOnString(List<Beat> beats, int from, int stringNumber)
    {
        double lastBar = beats[from].Voice.Bar.Index + BarsAhead;
        return beats.Skip(from + 1)
            .TakeWhile(beat => beat.Voice.Bar.Index <= lastBar)
            .SelectMany(beat => beat.Notes)
            .FirstOrDefault(note => (int)note.String == stringNumber);
    }

    /// <summary>The notes that the joins and the ties between them bind together; only groups with a join.</summary>
    private static List<List<Note>> GroupsOf(List<Beat> beats, List<PastedJoin> joins)
    {
        var groupOfNote = new Dictionary<Note, List<Note>>();
        foreach (var (first, second) in joins.Select(join => (join.From, join.To)).Concat(TiesOf(beats)))
        {
            var group = groupOfNote.GetValueOrDefault(first) ?? [first];
            var other = groupOfNote.GetValueOrDefault(second) ?? [second];
            if (group != other)
            {
                group.AddRange(other);
            }

            group.ForEach(note => groupOfNote[note] = group);
        }

        return joins.Select(join => groupOfNote[join.From]).Distinct().ToList();
    }

    private static IEnumerable<(Note From, Note To)> TiesOf(List<Beat> beats)
    {
        for (int index = 1; index < beats.Count; index++)
        {
            foreach (var held in beats[index].Notes.Where(note => note.IsTieDestination))
            {
                var origin = beats[index - 1].Notes.FirstOrDefault(note => note.String == held.String);
                if (origin is not null)
                {
                    yield return (origin, held);
                }
            }
        }
    }

    /// <summary>The beats from the first note of the group to its last one: its string must stay free in all of them.</summary>
    private static List<Beat> SpanOf(List<Beat> beats, List<Note> group)
    {
        var places = group.Select(note => beats.IndexOf(note.Beat)).ToList();
        return beats.GetRange(places.Min(), places.Max() - places.Min() + 1);
    }

    private static int? ChooseString(List<Note> group, Dictionary<Note, int> pitches, ClipStaff source, PastedPlan plan, List<Beat> span)
    {
        var staff = group[0].Beat.Voice.Bar.Staff;
        // A held part follows the note it is held from, so only the struck notes are asked.
        var struck = group.Where(note => !note.IsTieDestination).ToList();
        int preferred = struck.Select(note => KeptString(note, pitches[note], source)).FirstOrDefault(kept => kept is not null)
            ?? PlaceFromHighest(group[0], source);
        bool IsFree(int number) => !span.Any(beat => plan.Reserved.TryGetValue(beat, out var held) && held.Contains(number));
        return Enumerable.Range(1, staff.Tuning.Count)
            .Where(number => IsFree(number) && struck.All(note => CanPlay(note, pitches[note], number)))
            .OrderBy(number => Math.Abs(number - preferred))
            .ThenBy(number => struck.Sum(note => StaffPitch.FretFor(staff, number, pitches[note])))
            .Cast<int?>()
            .FirstOrDefault();
    }

    private static bool CanPlay(Note note, int pitch, int stringNumber)
    {
        var staff = note.Beat.Voice.Bar.Staff;
        if (note.IsTrill && !StaffPitch.FretFits(staff, (int)note.TrillValue - StaffPitch.OpenPitch(staff, stringNumber)))
        {
            return false;
        }

        if (StaffPitch.IsPlain(note))
        {
            return StaffPitch.FretFits(staff, StaffPitch.FretFor(staff, stringNumber, pitch));
        }

        int reach = pitch + (int)staff.TranspositionPitch - StaffPitch.OpenPitch(staff, stringNumber);
        return HarmonicCommand.SoundingPlace(note.HarmonicType, reach, note.HarmonicValue) is { } place && StaffPitch.FretFits(staff, place.Fret);
    }

    /// <summary>The number the note's string has on this staff when the strings are counted from the highest one.</summary>
    private static int PlaceFromHighest(Note note, ClipStaff source) =>
        (int)note.String + note.Beat.Voice.Bar.Staff.Tuning.Count - source.OpenPitches.Length;

    private static bool MovedTogether(Staff staff, ClipStaff source) =>
        staff.Tuning.Count == source.OpenPitches.Length
        && Enumerable.Range(1, source.OpenPitches.Length)
            .Select(number => StaffPitch.OpenPitch(staff, number) - source.OpenPitches[number - 1])
            .Distinct()
            .Count() == 1;
}
