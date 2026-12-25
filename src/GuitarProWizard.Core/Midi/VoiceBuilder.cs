using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Midi;

/// <summary>Notes that start and end together, on the rhythm grid (End is not included).</summary>
public sealed class Chord
{
    public int Start { get; init; }

    public int End { get; set; }

    public List<int> Pitches { get; } = [];

    /// <summary>The MIDI note each pitch came from (the loudest when several share the pitch), so the importer can keep its exact values.</summary>
    public Dictionary<int, MidiNote> Sources { get; } = [];

    /// <summary>Notes of a pitch of this chord that started at another moment and so are not written.</summary>
    public int NotesLeftOut { get; set; }

    /// <summary>String and fret per pitch (same order) for tab tracks; null = left out.</summary>
    public FretPlace?[] Places { get; set; } = [];
}

/// <summary>
/// Turns a track's notes into voices: each voice is a row of chords that never overlap. Overlapping notes go to another
/// voice, up to the four voices a bar can hold.
/// </summary>
public static class VoiceBuilder
{

    // A drum hit is written until the next hit, but never longer than a quarter note.
    private const int LongestDrumHit = BarLayout.StepsPerQuarter;

    public static List<List<Chord>> Build(MidiPart part, RhythmGrid grid, List<string> warnings)
    {
        var chords = part.IsDrums ? DrumChords(part, grid) : PitchedChords(part, grid);
        // Counted before the voices are filled, where chords can be joined.
        WarnAboutNotesLeftOut(part, chords.Sum(chord => chord.NotesLeftOut), warnings);
        return part.IsDrums ? [chords] : AssignVoices(part, chords, warnings);
    }

    private static void WarnAboutNotesLeftOut(MidiPart part, int count, List<string> warnings)
    {
        if (count == 0)
        {
            return;
        }

        string one = part.IsDrums ? "hit" : "note";
        string what = count == 1 ? $"1 {one} was" : $"{count} {one}s were";
        string other = part.IsDrums ? "another hit of the same drum" : "another note of the same pitch";
        string were = count == 1 ? "was" : "were";
        warnings.Add($"{part.Name}: {what} too close to {other} to be written and {were} left out.");
    }

    private static List<Chord> PitchedChords(MidiPart part, RhythmGrid grid)
    {
        var notes = part.Notes.Select(note =>
        {
            int start = grid.ToStep(note.StartTick);
            int end = Math.Max(grid.NextStep(start), grid.ToStep(note.EndTick));
            return (Start: start, End: end, note.Pitch, Source: note);
        });

        return notes.GroupBy(note => (note.Start, note.End))
            .Select(group => MakeChord(group.Key.Start, group.Key.End, group.Select(note => note.Source)))
            .OrderBy(chord => chord.Start)
            .ThenByDescending(chord => chord.Pitches.Max())
            .ToList();
    }

    private static List<Chord> DrumChords(MidiPart part, RhythmGrid grid)
    {
        var hits = part.Notes.GroupBy(note => grid.ToStep(note.StartTick)).OrderBy(group => group.Key).ToList();
        var chords = new List<Chord>();
        for (int index = 0; index < hits.Count; index++)
        {
            int start = hits[index].Key;
            int nextStart = index + 1 < hits.Count ? hits[index + 1].Key : int.MaxValue;
            // Rounded to the grid, since a quarter note after a triplet note may fall between straight grid steps.
            int end = Math.Min(nextStart, grid.Snap(start + LongestDrumHit));
            chords.Add(MakeChord(start, end, hits[index]));
        }

        return chords;
    }

    private static Chord MakeChord(int start, int end, IEnumerable<MidiNote> notes)
    {
        var chord = new Chord { Start = start, End = end };
        foreach (var samePitch in notes.GroupBy(note => note.Pitch).OrderByDescending(group => group.Key))
        {
            // The loudest one is the note that was meant: a flam is a soft hit just before the loud one. The first of equals.
            var kept = samePitch.MaxBy(note => note.Velocity)!;
            chord.Pitches.Add(samePitch.Key);
            chord.Sources.Add(samePitch.Key, kept);
            chord.NotesLeftOut += samePitch.Count(note => note.StartTick != kept.StartTick);
        }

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

            if (voices.Count < MusicLimits.MostVoicesPerBar)
            {
                voices.Add([chord]);
                continue;
            }

            changedNotes += chord.Pitches.Count;
            AddToFullVoices(voices, chord);
        }

        if (changedNotes > 0)
        {
            warnings.Add($"{part.Name}: {changedNotes} notes overlapped more than {MusicLimits.MostVoicesPerBar} voices allow and were shortened or joined to a chord.");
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
        foreach (var (pitch, source) in chord.Sources)
        {
            last.Sources.TryAdd(pitch, source);
        }

        last.Pitches.Sort((first, second) => second.CompareTo(first));
    }
}
