using AlphaTab.Model;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Makes a note pattern (<see cref="PatternNotes"/>) from the selected music, to save in the library: the beats of one track and voice from the first to the
/// last selected beat, with their start, length, sounding pitches (the drum sound numbers in a drum track) and exact MIDI velocity. Rests are the time
/// between the steps. A beat of tied notes goes on the step before it. The pattern remembers the song's key, so inserting it in another key moves it.
/// </summary>
public static class PatternCapture
{
    private const string MajorName = "Major";

    /// <summary>
    /// The notes of the selection, or null with the sentence that says why there is nothing to save. <paramref name="onlyRestsSentence"/> is that sentence for a
    /// selection of rests only, for a tool that reads the notes without saving them ("" says nothing to save).
    /// </summary>
    public static PatternNotes? FromSelection(Score score, IReadOnlyList<SelectedItem> items, out string problem, string onlyRestsSentence = "")
    {
        var places = items.GroupBy(item => item.Position).ToList();
        var beats = new List<(Beat Beat, List<Note> Kept)>();
        foreach (var place in places)
        {
            var beat = Selection.Find(score, place.Key);
            if (beat is null)
            {
                problem = "A selected beat is no longer in the song.";
                return null;
            }

            bool isWhole = place.Any(item => item.IsWholeBeat);
            beats.Add((beat, [.. beat.Notes.Where(note => isWhole || place.Any(item => item.NoteKey == Selection.NoteKey(note)))]));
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

        beats.Sort((left, right) => left.Beat.AbsoluteDisplayStart.CompareTo(right.Beat.AbsoluteDisplayStart));
        double origin = beats[0].Beat.AbsoluteDisplayStart;
        var steps = new List<PatternStep>();
        foreach (var (beat, kept) in beats.Where(entry => entry.Kept.Count > 0))
        {
            AddStep(steps, beat, kept, (int)Math.Round(beat.AbsoluteDisplayStart - origin));
        }

        int length = (int)Math.Round(EndOf(beats[^1].Beat) - origin);
        if (steps.Count == 0)
        {
            problem = onlyRestsSentence.Length > 0 ? onlyRestsSentence : "The selection has only rests, so there is nothing to save.";
            return null;
        }

        bool isDrum = beats[0].Beat.Voice.Bar.Staff.IsPercussion;
        var key = DiatonicStep.DefaultFor(KeyFinder.Find(score));
        problem = "";
        return new PatternNotes(length, isDrum, key.Root, MajorName, steps);
    }

    /// <summary>Where the beat ends, in song ticks. The stand-in beat of an empty bar counts as the whole bar.</summary>
    private static double EndOf(Beat beat)
    {
        if (!beat.IsEmpty)
        {
            return beat.AbsoluteDisplayStart + beat.DisplayDuration;
        }

        var masterBar = beat.Voice.Bar.MasterBar;
        return masterBar.Start + masterBar.CalculateDuration();
    }

    private static void AddStep(List<PatternStep> steps, Beat beat, List<Note> kept, int start)
    {
        int length = (int)Math.Round(beat.DisplayDuration);
        var pitches = kept.Select(note => MusicReader.SoundingPitch(note)).Order().Distinct().ToList();
        bool continuesLast = kept.All(note => note.IsTieDestination) && steps.Count > 0 && steps[^1].Start + steps[^1].Length == start && steps[^1].Pitches.SequenceEqual(pitches);
        if (continuesLast)
        {
            steps[^1] = steps[^1] with { Length = steps[^1].Length + length };
            return;
        }

        var velocities = kept.Select(note => NotePerformances.Get(note)?.Velocity).OfType<int>().ToList();
        steps.Add(new PatternStep(start, length, pitches, velocities.Count > 0 ? velocities.Max() : null));
    }
}
