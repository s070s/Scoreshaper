using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// What Select by Criteria asks for. Every criterion that is set must hold (AND); one left null (or None) is not applied.
/// It is a plain-words front of <see cref="NoteFilter"/>, which does the matching (see its notes for pitch, interval, length and velocity).
/// Choices where the task left room:
/// - Pitch: <see cref="PitchClass"/> (0 = C ... 11 = B) with no <see cref="Octave"/> is any octave; with an octave it is that one note.
///   An octave alone is the 12 notes C to B of it (C4 = middle C, octave 4 = MIDI 60 to 71). They narrow the lowest and highest pitch, never widen them.
/// - Interval: null = not asked; Any/Up/Down asks for a note that has an earlier note in its voice (the first note of a voice never matches).
///   With no sizes, any size counts.
/// - A technique picks the notes that have it; <see cref="Keyswitch"/> picks the notes with exactly that keyswitch note.
/// </summary>
public sealed record SelectByCriteria
{
    private const int SemitonesPerOctave = 12;

    public NoteFilterTarget Target { get; init; } = NoteFilterTarget.Notes;

    public int? LowestPitch { get; init; }

    public int? HighestPitch { get; init; }

    public int? PitchClass { get; init; }

    public int? Octave { get; init; }

    public IntervalDirection? Interval { get; init; }

    public int? SmallestInterval { get; init; }

    public int? LargestInterval { get; init; }

    public int? ShortestTicks { get; init; }

    public int? LongestTicks { get; init; }

    public int? LowestVelocity { get; init; }

    public int? HighestVelocity { get; init; }

    public NoteTechnique Technique { get; init; } = NoteTechnique.None;

    /// <summary>True = only notes with a keyswitch, false = only notes without; null = either.</summary>
    public bool? HasKeyswitch { get; init; }

    public int? Keyswitch { get; init; }

    /// <summary>The filter that does what these criteria ask.</summary>
    public NoteFilter ToFilter()
    {
        int? lowest = LowestPitch;
        int? highest = HighestPitch;
        if (Octave is { } octave)
        {
            int octaveLowest = (octave + 1) * SemitonesPerOctave;
            lowest = Math.Max(lowest ?? octaveLowest, octaveLowest);
            highest = Math.Min(highest ?? octaveLowest + SemitonesPerOctave - 1, octaveLowest + SemitonesPerOctave - 1);
        }

        bool asksInterval = Interval is not null;
        return new NoteFilter
        {
            Target = Target,
            LowestPitch = lowest,
            HighestPitch = highest,
            PitchClasses = PitchClass is { } pitchClass ? [pitchClass] : null,
            SmallestInterval = asksInterval ? SmallestInterval ?? 0 : null,
            LargestInterval = asksInterval ? LargestInterval : null,
            Direction = Interval ?? IntervalDirection.Any,
            ShortestTicks = ShortestTicks,
            LongestTicks = LongestTicks,
            LowestVelocity = LowestVelocity,
            HighestVelocity = HighestVelocity,
            Techniques = Technique,
            HasKeyswitch = HasKeyswitch,
            Keyswitch = Keyswitch,
        };
    }
}

/// <summary>
/// Select All by Criteria: picks the notes (or rests) that match every criterion, in the selection or the whole active track, and joins them to
/// the selection the way the mode switch says (<see cref="Selection.CombineByMode"/>); a result with nothing in it leaves the selection as it was.
/// Scope Selection searches the selected notes and beats (a selected note is that note only); with nothing selected it searches the active track.
/// </summary>
public static class SelectBy
{
    /// <summary>The notes or rests that match, in song order. Criteria that cannot match anything (a lowest above a highest) find nothing.</summary>
    public static IReadOnlyList<SelectedItem> Find(Score score, Selection selection, int activeTrack, SelectByCriteria criteria, PitchSelectScope scope)
    {
        var filter = criteria.ToFilter();
        if (filter.Problem().Length > 0)
        {
            return [];
        }

        bool isSelectionScope = scope == PitchSelectScope.Selection && !selection.IsEmpty;
        var found = filter.Find(score, isSelectionScope ? selection : null);
        return isSelectionScope ? found : found.Where(item => item.Position.Track == activeTrack).ToList();
    }

    /// <summary>Selects the matches in the mode of the switch. "" when the selection changed, else the sentence that says why not.</summary>
    public static string Run(Score score, Selection selection, int activeTrack, SelectByCriteria criteria, PitchSelectScope scope) =>
        selection.CombineByMode(score, Find(score, selection, activeTrack, criteria, scope));
}
