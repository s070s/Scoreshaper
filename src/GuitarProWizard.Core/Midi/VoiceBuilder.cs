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

    /// <summary>True for the rest of a chord that was cut: all its notes are held from the chord before.</summary>
    public bool IsHeldOn { get; init; }

    /// <summary>The held rest of this chord, when one of its notes had to stop for a new note on its string.</summary>
    public Chord? GoesOnAs { get; set; }
}

/// <summary>Tells the import that a part plays one note at a time. The notes that had no room beside their neighbour are added to it.</summary>
public sealed class SingleLine
{
    public List<MidiNote> LeftOut { get; } = [];
}

/// <summary>
/// Turns a track's notes into voices: each voice is a row of chords that never overlap. Overlapping notes go to another
/// voice, up to the four voices a bar can hold.
/// </summary>
public static class VoiceBuilder
{

    // A drum hit is written until the next hit, but never longer than a quarter note.
    private const int LongestDrumHit = BarLayout.StepsPerQuarter;

    /// <summary>
    /// <paramref name="lengthenShortEnds"/> is for MIDI files: notes that sound short get their full written length (<see cref="WrittenEnds"/>).
    /// <paramref name="isShortGap"/> is for a single line: it tells whether the time from a note's end to the next start (in MIDI ticks) is no real pause.
    /// </summary>
    public static List<List<Chord>> Build(MidiPart part, RhythmGrid grid, List<string> warnings, SingleLine? singleLine = null,
        bool lengthenShortEnds = true, Func<long, long, bool>? isShortGap = null)
    {
        if (singleLine is not null && !part.IsDrums)
        {
            return [LineChords(part, grid, singleLine, isShortGap)];
        }

        var chords = part.IsDrums ? DrumChords(part, grid) : PitchedChords(part, grid);
        // Counted before the voices are filled, where chords can be joined.
        WarnAboutNotesLeftOut(part, chords.Sum(chord => chord.NotesLeftOut), warnings);
        if (part.IsDrums)
        {
            return [chords];
        }

        var voices = AssignVoices(part, chords, warnings);
        if (lengthenShortEnds)
        {
            voices.ForEach(voice => WrittenEnds.Lengthen(voice, grid));
        }

        return voices;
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

    private sealed record PlacedNote(int Start, int End, MidiNote Source)
    {
        public long PlayedTicks => Source.EndTick - Source.StartTick;

        // The latest end heard at this place: a note found twice keeps the end of the copy that lasted longer.
        public long HeardEndTick { get; init; } = Source.EndTick;
    }

    // One voice: the notes keep the order they were played in, each gets its own place and ends where the next one starts.
    private static List<Chord> LineChords(MidiPart part, RhythmGrid grid, SingleLine singleLine, Func<long, long, bool>? isShortGap)
    {
        var rounded = part.Notes.OrderBy(note => note.StartTick).Select(note => Place(note, grid.ToStep(note.StartTick), grid)).ToList();
        var roundedStarts = rounded.Select(note => note.Start).ToHashSet();
        var line = new List<PlacedNote>();
        foreach (var note in rounded)
        {
            AddToLine(line, note, roundedStarts, grid, singleLine);
        }

        return line.Select((note, index) =>
        {
            var next = index + 1 < line.Count ? line[index + 1] : null;
            return MakeChord(note.Start, EndInLine(note, next, isShortGap), [note.Source]);
        }).ToList();
    }

    // Between two notes the pitch cannot be heard for a moment, so a note is found to end early: it lasts until the next one.
    private static int EndInLine(PlacedNote note, PlacedNote? next, Func<long, long, bool>? isShortGap)
    {
        if (next is null)
        {
            return note.End;
        }

        bool lastsToTheNext = isShortGap?.Invoke(note.HeardEndTick, next.Source.StartTick) == true;
        return lastsToTheNext ? next.Start : Math.Min(note.End, next.Start);
    }

    private static PlacedNote Place(MidiNote source, int start, RhythmGrid grid) =>
        new(start, Math.Max(grid.NextStep(start), grid.ToStep(source.EndTick)), source);

    private static void AddToLine(List<PlacedNote> line, PlacedNote note, HashSet<int> roundedStarts, RhythmGrid grid, SingleLine singleLine)
    {
        // The note before may have been moved a place on, past the place this one rounds to.
        if (line.Count == 0 || note.Start > line[^1].Start)
        {
            line.Add(note);
            return;
        }

        var before = line[^1];
        // The same pitch on the same place is one note found twice: it stays one note, the louder and longer of the two.
        if (note.Source.Pitch == before.Source.Pitch)
        {
            var louder = note.Source.Velocity > before.Source.Velocity ? note.Source : before.Source;
            long heardEnd = Math.Max(before.HeardEndTick, note.HeardEndTick);
            line[^1] = new PlacedNote(before.Start, Math.Max(before.End, note.End), louder) { HeardEndTick = heardEnd };
            return;
        }

        int back = grid.PreviousStep(before.Start);
        bool isBackFree = back >= 0 && (line.Count == 1 || line[^2].Start < back);
        if (isBackFree)
        {
            line[^1] = Place(before.Source, back, grid);
            line.Add(Place(note.Source, before.Start, grid));
            return;
        }

        // Only one place on from where the note itself rounds to, and only when no other note rounds to it.
        int on = grid.NextStep(before.Start);
        if (on == grid.NextStep(note.Start) && !roundedStarts.Contains(on))
        {
            line.Add(Place(note.Source, on, grid));
            return;
        }

        if (note.PlayedTicks < before.PlayedTicks)
        {
            singleLine.LeftOut.Add(note.Source);
            return;
        }

        singleLine.LeftOut.Add(before.Source);
        line[^1] = Place(note.Source, before.Start, grid);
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
