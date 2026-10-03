namespace GuitarProWizard.Core.Midi;

/// <summary>Notes that start and end together, on the 32nd-note grid (End is not included).</summary>
public sealed class Chord
{
    public int Start { get; init; }

    public int End { get; set; }

    public List<int> Pitches { get; } = [];

    /// <summary>String and fret per pitch (same order) for tab tracks; null = left out.</summary>
    public FretPlace?[] Places { get; set; } = [];
}

/// <summary>
/// Turns a track's notes into voices: each voice is a row of chords that never overlap. Overlapping notes go to another
/// voice, up to the four voices a bar can hold.
/// </summary>
public static class VoiceBuilder
{
    public const int MaxVoices = 4;

    // A drum hit is written until the next hit, but never longer than a quarter note.
    private const int LongestDrumHit = BarLayout.StepsPerQuarter;

    public static List<List<Chord>> Build(MidiPart part, int ticksPerQuarter, List<string> warnings)
    {
        if (part.IsDrums)
        {
            return [DrumChords(part, ticksPerQuarter)];
        }

        return AssignVoices(part, PitchedChords(part, ticksPerQuarter), warnings);
    }

    private static List<Chord> PitchedChords(MidiPart part, int ticksPerQuarter)
    {
        var notes = part.Notes.Select(note =>
        {
            int start = BarLayout.ToStep(note.StartTick, ticksPerQuarter);
            int end = Math.Max(start + 1, BarLayout.ToStep(note.EndTick, ticksPerQuarter));
            return (Start: start, End: end, note.Pitch);
        });

        return notes.GroupBy(note => (note.Start, note.End))
            .Select(group => MakeChord(group.Key.Start, group.Key.End, group.Select(note => note.Pitch)))
            .OrderBy(chord => chord.Start)
            .ThenByDescending(chord => chord.Pitches.Max())
            .ToList();
    }

    private static List<Chord> DrumChords(MidiPart part, int ticksPerQuarter)
    {
        var hits = part.Notes.GroupBy(note => BarLayout.ToStep(note.StartTick, ticksPerQuarter)).OrderBy(group => group.Key).ToList();
        var chords = new List<Chord>();
        for (int index = 0; index < hits.Count; index++)
        {
            int start = hits[index].Key;
            int nextStart = index + 1 < hits.Count ? hits[index + 1].Key : start + LongestDrumHit;
            int end = Math.Min(nextStart, start + LongestDrumHit);
            chords.Add(MakeChord(start, end, hits[index].Select(note => note.Pitch)));
        }

        return chords;
    }

    private static Chord MakeChord(int start, int end, IEnumerable<int> pitches)
    {
        var chord = new Chord { Start = start, End = end };
        chord.Pitches.AddRange(pitches.Distinct().OrderByDescending(pitch => pitch));
        return chord;
    }

    private static List<List<Chord>> AssignVoices(MidiPart part, List<Chord> chords, List<string> warnings)
    {
        var voices = new List<List<Chord>>();
        int changedNotes = 0;
        foreach (var chord in chords)
        {
            var freeVoice = voices.FirstOrDefault(voice => voice[^1].End <= chord.Start);
            if (freeVoice is not null)
            {
                freeVoice.Add(chord);
                continue;
            }

            if (voices.Count < MaxVoices)
            {
                voices.Add([chord]);
                continue;
            }

            changedNotes += chord.Pitches.Count;
            AddToFullVoices(voices, chord);
        }

        if (changedNotes > 0)
        {
            warnings.Add($"{part.Name}: {changedNotes} notes overlapped more than {MaxVoices} voices allow and were shortened or joined to a chord.");
        }

        return voices;
    }

    /// <summary>All voices are busy: the voice that frees up first is cut short, or the chord joins one starting at the same time.</summary>
    private static void AddToFullVoices(List<List<Chord>> voices, Chord chord)
    {
        var voice = voices.MinBy(candidate => candidate[^1].End)!;
        var last = voice[^1];
        if (last.Start < chord.Start)
        {
            last.End = chord.Start;
            voice.Add(chord);
            return;
        }

        last.Pitches.AddRange(chord.Pitches.Except(last.Pitches));
        last.Pitches.Sort((first, second) => second.CompareTo(first));
    }
}
