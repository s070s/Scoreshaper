using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Makes a note pattern (<see cref="PatternNotes"/>) from the selected music, to save in the library: the beats of one track and voice from the first to the
/// last selected beat, with their start, length, sounding pitches (the drum sound numbers in a drum track) and exact MIDI velocity. Rests are the time
/// between the steps; a rest inside a tuplet is a step of its own without pitches, and a tuplet is taken only whole. A beat of tied notes goes on the step
/// before it. The pattern remembers the song's key, so inserting it in another key moves it.
/// </summary>
public static class PatternCapture
{
    /// <summary>The marks a pattern cannot hold, named after saving.</summary>
    private static readonly (string One, string Many, Func<Note, bool> IsOn)[] UnheldMarks =
    [
        ("bend", "bends", note => note.HasBend),
        ("slide", "slides", note => note.SlideInType != SlideInType.None || note.SlideOutType != SlideOutType.None),
        ("hammer-on", "hammer-ons", note => note.IsHammerPullOrigin),
        ("harmonic", "harmonics", note => note.IsHarmonic),
        ("trill", "trills", note => note.IsTrill),
        ("vibrato", "vibratos", note => note.Vibrato != VibratoType.None),
    ];

    /// <summary>A selected beat with the notes taken from it and the song ticks where it starts and ends.</summary>
    private sealed record Chosen(Beat Beat, List<Note> Kept, int Start, int End);

    /// <summary>
    /// The notes of the selection, or null with the sentence that says why there is nothing to save. <paramref name="onlyRestsSentence"/> is that sentence for a
    /// selection of rests only, for a tool that reads the notes without saving them ("" says nothing to save).
    /// </summary>
    public static PatternNotes? FromSelection(Score score, IReadOnlyList<SelectedItem> items, out string problem, string onlyRestsSentence = "")
    {
        var places = items.GroupBy(item => item.Position).ToList();
        var beats = new List<Chosen>();
        foreach (var place in places)
        {
            var beat = Selection.Find(score, place.Key);
            if (beat is null)
            {
                problem = "A selected beat is no longer in the song.";
                return null;
            }

            // A grace note takes no time, so it is no step of a pattern.
            if (beat.GraceType == GraceType.None && !IsRepeated(beat))
            {
                beats.Add(Choose(beat, KeptNotes(beat, place), beat.Voice.Bar.MasterBar));
            }
        }

        // A bar with a percent sign gives the beats of the bar it plays, once however many of its places are selected.
        foreach (var beat in RepeatedBeats(score, items))
        {
            beats.AddRange(PlayedBeats(beat).Select(played => Choose(played, [.. played.Notes], beat.Voice.Bar.MasterBar)));
        }

        if (beats.Count == 0)
        {
            problem = GraceNoteCount(score, items) > 0
                ? "The selection has only grace notes, which take no time, so there is nothing to save."
                : "Select the notes of the pattern first.";
            return null;
        }

        // alphaTab has Voice objects of its own in every bar, so the places are compared: one track, staff and voice number over any number of bars.
        if (items.Select(item => (item.Position.Track, item.Position.Staff, item.Position.Voice)).Distinct().Count() > 1)
        {
            problem = "Select the music of one track and one voice.";
            return null;
        }

        beats.Sort((left, right) => left.Start.CompareTo(right.Start));
        var groups = TupletGroupsOf(beats);
        problem = PartOfATupletProblem(beats, groups);
        var steps = new List<PatternStep>();
        if (problem.Length == 0)
        {
            problem = AddSteps(steps, beats, groups);
        }

        if (problem.Length > 0)
        {
            return null;
        }

        if (steps.All(step => step.Pitches.Count == 0))
        {
            problem = onlyRestsSentence.Length > 0 ? onlyRestsSentence : "The selection has only rests, so there is nothing to save.";
            return null;
        }

        bool isDrum = beats[0].Beat.Voice.Bar.Staff.IsPercussion;
        var key = DiatonicStep.SongScaleOf(score, [.. places.Select(place => place.Key.Bar)]);
        return new PatternNotes(beats[^1].End - beats[0].Start, isDrum, key.Root, key.Scale.Name, steps);
    }

    /// <summary>"Left out: 3 bends, 2 slides. 2 grace notes were left out." for what of the selection a pattern cannot hold, or "" when it holds all.</summary>
    public static string LeftOutSentence(Score score, IReadOnlyList<SelectedItem> items)
    {
        var notes = items.GroupBy(item => item.Position)
            .SelectMany(place => Selection.Find(score, place.Key) is { GraceType: GraceType.None } beat && !IsRepeated(beat) ? KeptNotes(beat, place) : [])
            .Concat(RepeatedBeats(score, items).SelectMany(PlayedBeats).SelectMany(played => played.Notes))
            .ToList();
        var counted = UnheldMarks
            .Select(mark => (Count: notes.Count(mark.IsOn), mark.One, mark.Many))
            .Where(mark => mark.Count > 0)
            .Select(mark => $"{mark.Count} {(mark.Count == 1 ? mark.One : mark.Many)}")
            .ToList();
        string marks = counted.Count == 0 ? "" : $"Left out: {string.Join(", ", counted)}.";
        int graces = GraceNoteCount(score, items);
        string graceSentence = graces == 0 ? "" : $"{Counts.Of(graces, "grace note", "was", "were")} left out.";
        return $"{marks} {graceSentence}".Trim();
    }

    private static int GraceNoteCount(Score score, IReadOnlyList<SelectedItem> items) => items.GroupBy(item => item.Position)
        .Sum(place => Selection.Find(score, place.Key) is { } beat && beat.GraceType != GraceType.None ? KeptNotes(beat, place).Count : 0);

    private static List<Note> KeptNotes(Beat beat, IEnumerable<SelectedItem> place)
    {
        bool isWhole = place.Any(item => item.IsWholeBeat);
        return [.. beat.Notes.Where(note => isWhole || place.Any(item => item.NoteKey == Selection.NoteKey(note)))];
    }

    /// <summary>The beat stands in a bar with a percent sign that plays another bar.</summary>
    private static bool IsRepeated(Beat beat) => SimileWriter.PlayedBar(beat.Voice.Bar) != beat.Voice.Bar;

    /// <summary>One selected beat of each voice of a bar with a percent sign.</summary>
    private static IEnumerable<Beat> RepeatedBeats(Score score, IReadOnlyList<SelectedItem> items) =>
        items.Select(item => Selection.Find(score, item.Position)).OfType<Beat>().Where(IsRepeated).DistinctBy(beat => beat.Voice);

    /// <summary>The beats that are heard where this beat of a repeated bar stands: those of the same voice in the bar it plays, without grace notes.</summary>
    private static IEnumerable<Beat> PlayedBeats(Beat beat)
    {
        var played = SimileWriter.PlayedBar(beat.Voice.Bar);
        int voiceIndex = (int)beat.Voice.Index;
        return voiceIndex < played.Voices.Count ? played.Voices[voiceIndex].Beats.Where(other => other.GraceType == GraceType.None) : [];
    }

    /// <summary>The beat with its written place in the bar it is chosen in. The stand-in beat of an empty bar counts as the whole bar.</summary>
    private static Chosen Choose(Beat beat, List<Note> kept, MasterBar masterBar)
    {
        int barStart = (int)masterBar.Start;
        if (beat.IsEmpty)
        {
            return new Chosen(beat, kept, barStart, barStart + (int)masterBar.CalculateDuration());
        }

        var (start, end) = TupletTime.WrittenSpan(beat);
        return new Chosen(beat, kept, barStart + start, barStart + end);
    }

    /// <summary>Each beat of a tuplet in the bars of the selection with the beats of its group (grace beats left out).</summary>
    private static Dictionary<Beat, List<Beat>> TupletGroupsOf(List<Chosen> beats) =>
        beats.Select(chosen => chosen.Beat.Voice).Distinct()
            .SelectMany(voice => TupletGroups.Of(voice.Beats))
            .Select(group => group.Where(beat => beat.GraceType == GraceType.None).ToList())
            .SelectMany(group => group.Select(beat => (Beat: beat, Group: group)))
            .ToDictionary(entry => entry.Beat, entry => entry.Group);

    /// <summary>A part of a tuplet cannot be written again, so each tuplet of the selection must be complete and selected whole.</summary>
    private static string PartOfATupletProblem(List<Chosen> beats, Dictionary<Beat, List<Beat>> groups)
    {
        var selected = beats.Select(chosen => chosen.Beat).ToHashSet();
        var broken = beats.Select(chosen => groups.GetValueOrDefault(chosen.Beat))
            .OfType<List<Beat>>()
            .FirstOrDefault(group => !group.All(selected.Contains) || !TupletGroups.IsComplete(group));
        return broken is null
            ? ""
            : $"The selection holds only a part of a tuplet in bar {broken[0].Voice.Bar.Index + 1}: a pattern keeps a tuplet only whole, so select all its notes and rests.";
    }

    /// <summary>Adds a step for every beat with notes and every rest of a tuplet; "" or the sentence about a tie that cannot be kept.</summary>
    private static string AddSteps(List<PatternStep> steps, List<Chosen> beats, Dictionary<Beat, List<Beat>> groups)
    {
        int origin = beats[0].Start;
        // Music that is forte throughout has no loudness marks: it takes the loudness of the place it goes to.
        bool keepsLoudness = beats.Any(chosen => chosen.Kept.Count > 0 && chosen.Beat.Dynamics != DynamicValue.F);
        Beat? last = null;
        foreach (var chosen in beats.Where(chosen => chosen.Kept.Count > 0 || groups.ContainsKey(chosen.Beat)))
        {
            int start = chosen.Start - origin;
            var entries = EntriesOf(chosen.Kept);
            var pitches = entries.Select(entry => entry.Pitch).ToList();
            if (!ContinuesLast(steps, chosen, start, entries))
            {
                var velocities = chosen.Kept.Select(note => NotePerformances.Get(note)?.Velocity).OfType<int>().ToList();
                DynamicValue? loudness = keepsLoudness && pitches.Count > 0 ? chosen.Beat.Dynamics : null;
                steps.Add(new PatternStep(start, chosen.End - chosen.Start, pitches, velocities.Count > 0 ? velocities.Max() : null, TupletOf(chosen.Beat),
                    loudness, SaysMoreThanTheStep(entries) ? entries : null));
            }
            else if (!TryJoin(steps, chosen.End - origin, last!, chosen.Beat, groups))
            {
                var tuplet = groups.ContainsKey(chosen.Beat) ? chosen.Beat : last!;
                return $"The tie at the triplet in bar {tuplet.Voice.Bar.Index + 1} cannot be kept in a pattern: untie it first.";
            }

            last = chosen.Beat;
        }

        return "";
    }

    /// <summary>One entry for each pitch of the beat on each string (of two notes with one pitch and no string of their own the louder one).</summary>
    private static List<StepNote> EntriesOf(List<Note> notes) =>
        [.. notes.GroupBy(note => (Pitch: MusicReader.SoundingPitch(note), Place: StringFromHighest(note)))
            .OrderBy(same => same.Key.Pitch)
            .ThenBy(same => same.Key.Place)
            .Select(same => EntryOf(same.MaxBy(StrengthOf)!))];

    /// <summary>False when the step's own pitches and velocity say all there is: no note has a string or a mark, and all have the same velocity.</summary>
    private static bool SaysMoreThanTheStep(List<StepNote> entries)
    {
        bool hasStringsOrMarks = entries.Any(entry => entry with { Velocity = null } != new StepNote(entry.Pitch));
        bool hasOwnVelocities = entries.Select(entry => entry.Velocity).Distinct().Count() > 1;
        return hasStringsOrMarks || hasOwnVelocities;
    }

    /// <summary>The note's string counted from the highest one (1), or null in a track without strings.</summary>
    private static int? StringFromHighest(Note note) =>
        note.Beat.Voice.Bar.Staff.IsStringed && note.IsStringed ? StaffPitch.Label(note.Beat.Voice.Bar.Staff, (int)note.String) : null;

    private static int? OpenPitchOf(Note note) =>
        StringFromHighest(note) is null ? null : StaffPitch.OpenPitch(note.Beat.Voice.Bar.Staff, (int)note.String);

    // A higher exact velocity is louder; without one an accent is louder and a ghost note softer.
    private static (int Velocity, int Mark) StrengthOf(Note note) =>
        (NotePerformances.Get(note)?.Velocity ?? 0, (int)note.Accentuated - (note.IsGhost ? 1 : 0));

    private static StepNote EntryOf(Note note) => new(MusicReader.SoundingPitch(note), DrumIdOf(note), NotePerformances.Get(note)?.Velocity,
        note.IsGhost, note.Accentuated, note.IsDead, note.IsPalmMute, note.IsLetRing, note.IsStaccato, StringFromHighest(note), OpenPitchOf(note));

    /// <summary>The id of the note's drum when it is not the number the drum plays (a half-open hi-hat, a rim shot), else null.</summary>
    private static int? DrumIdOf(Note note)
    {
        if (!note.IsPercussion)
        {
            return null;
        }

        var drums = note.Beat.Voice.Bar.Staff.Track.PercussionArticulations;
        int index = (int)note.PercussionArticulation;
        if (index < 0 || index >= drums.Count)
        {
            return null;
        }

        int id = (int)drums[index].Id;
        return id == (int)drums[index].OutputMidiNumber ? null : id;
    }

    private static bool ContinuesLast(List<PatternStep> steps, Chosen chosen, int start, List<StepNote> entries) =>
        entries.Count > 0 && chosen.Kept.All(note => note.IsTieDestination) && steps.Count > 0
            && steps[^1].Start + steps[^1].Length == start && IsSameNotes(steps[^1], entries);

    private static bool IsSameNotes(PatternStep step, List<StepNote> entries) =>
        step.Pitches.Select((pitch, index) => (pitch, step.EntryAt(index)?.StringFromHighest))
            .SequenceEqual(entries.Select(entry => (entry.Pitch, entry.StringFromHighest)));

    /// <summary>
    /// Makes the last step last until <paramref name="end"/>. With a tuplet that works only inside one group, when the two written lengths
    /// add up to one note value.
    /// </summary>
    private static bool TryJoin(List<PatternStep> steps, int end, Beat last, Beat beat, Dictionary<Beat, List<Beat>> groups)
    {
        var step = steps[^1] with { Length = end - steps[^1].Start };
        var lastGroup = groups.GetValueOrDefault(last);
        var group = groups.GetValueOrDefault(beat);
        if (lastGroup is null && group is null)
        {
            steps[^1] = step;
            return true;
        }

        if (lastGroup != group)
        {
            return false;
        }

        int written = step.Tuplet!.WrittenTicks + RhythmCommand.Ticks(beat.Duration, (int)beat.Dots);
        if (BeatChunker.RestPieces(written) is not [var single] || single.Ticks != written)
        {
            return false;
        }

        steps[^1] = step with { Tuplet = step.Tuplet with { WrittenTicks = written } };
        return true;
    }

    private static StepTuplet? TupletOf(Beat beat) => VoiceFlow.IsTuplet(beat)
        ? new StepTuplet((int)beat.TupletNumerator, (int)beat.TupletDenominator, RhythmCommand.Ticks(beat.Duration, (int)beat.Dots))
        : null;
}
