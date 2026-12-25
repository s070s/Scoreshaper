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
    private const string MajorName = "Major";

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
            if (beat.GraceType == GraceType.None)
            {
                bool isWhole = place.Any(item => item.IsWholeBeat);
                beats.Add(Choose(beat, [.. beat.Notes.Where(note => isWhole || place.Any(item => item.NoteKey == Selection.NoteKey(note)))]));
            }
        }

        if (beats.Count == 0)
        {
            problem = "Select the notes of the pattern first.";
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
        var key = DiatonicStep.DefaultFor(KeyFinder.Find(score));
        return new PatternNotes(beats[^1].End - beats[0].Start, isDrum, key.Root, MajorName, steps);
    }

    /// <summary>The beat with its written place in the song. The stand-in beat of an empty bar counts as the whole bar.</summary>
    private static Chosen Choose(Beat beat, List<Note> kept)
    {
        var masterBar = beat.Voice.Bar.MasterBar;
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
        Beat? last = null;
        foreach (var chosen in beats.Where(chosen => chosen.Kept.Count > 0 || groups.ContainsKey(chosen.Beat)))
        {
            int start = chosen.Start - origin;
            var pitches = chosen.Kept.Select(note => MusicReader.SoundingPitch(note)).Order().Distinct().ToList();
            if (!ContinuesLast(steps, chosen, start, pitches))
            {
                var velocities = chosen.Kept.Select(note => NotePerformances.Get(note)?.Velocity).OfType<int>().ToList();
                steps.Add(new PatternStep(start, chosen.End - chosen.Start, pitches, velocities.Count > 0 ? velocities.Max() : null, TupletOf(chosen.Beat)));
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

    private static bool ContinuesLast(List<PatternStep> steps, Chosen chosen, int start, List<int> pitches) =>
        pitches.Count > 0 && chosen.Kept.All(note => note.IsTieDestination) && steps.Count > 0
            && steps[^1].Start + steps[^1].Length == start && steps[^1].Pitches.SequenceEqual(pitches);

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
