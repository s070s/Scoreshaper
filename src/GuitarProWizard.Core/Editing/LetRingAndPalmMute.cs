using AlphaTab.Model;
using GuitarProWizard.Core.Building;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Let ring and palm mute are marks of the notes. The mark of a beat only draws the line: a beat with notes has it when one of its notes has it
/// (alphaTab sets it so and never takes it off again), and a rest has it while the line goes on over it.
/// </summary>
internal static class LetRingAndPalmMute
{
    /// <summary>
    /// For an opened song: a file such as MusicXML marks only the beat, so every note of that beat gets the mark, and the notes alone decide from then on.
    /// </summary>
    public static void GiveNotesTheBeatMarks(Score score)
    {
        foreach (var beat in ScoreFacts.AllBeats(score))
        {
            if (beat.IsLetRing && !beat.Notes.Any(note => note.IsLetRing))
            {
                foreach (var note in beat.Notes)
                {
                    note.IsLetRing = true;
                }
            }

            if (beat.IsPalmMute && !beat.Notes.Any(note => note.IsPalmMute))
            {
                foreach (var note in beat.Notes)
                {
                    note.IsPalmMute = true;
                }
            }
        }
    }

    /// <summary>
    /// Switches let ring off on these notes and gives back the ones that had it. Finishing their bars then takes the line off the page, also over the
    /// rests after them.
    /// </summary>
    public static List<Note> TakeLetRingOff(IEnumerable<Note> notes)
    {
        var ringing = notes.Where(note => note.IsLetRing).Distinct().ToList();
        ringing.ForEach(note => note.IsLetRing = false);
        return ringing;
    }

    /// <summary>Takes the marks off the beats of the voices, before finishing sets them again from the notes.</summary>
    public static void TakeOffBeats(IEnumerable<Voice> voices)
    {
        foreach (var beat in voices.SelectMany(voice => voice.Beats))
        {
            beat.IsLetRing = false;
            beat.IsPalmMute = false;
        }
    }

    /// <summary>
    /// After finishing: gives the rests of the voices, and the rests that go on from their first or last beat over the bar lines, the marks an
    /// opened song has. Only rests are changed.
    /// </summary>
    public static void SetOnRests(IEnumerable<Voice> voices)
    {
        var done = new HashSet<Beat>();
        foreach (var voice in voices.Where(voice => voice.Beats.Count > 0))
        {
            var beats = voice.Beats.Prepend(BarRules.BeatBefore(voice.Beats[0])).Append(BarRules.BeatAfter(voice.Beats[^1]));
            foreach (var rest in beats.OfType<Beat>().Where(beat => beat.IsRest && !done.Contains(beat)))
            {
                SetOnRunOfRests(rest, done);
            }
        }
    }

    /// <summary>A run of rests has a mark when the notes before it have it and the notes after it have it too, or no notes follow.</summary>
    private static void SetOnRunOfRests(Beat rest, HashSet<Beat> done)
    {
        var run = new List<Beat> { rest };
        var before = BarRules.BeatBefore(rest);
        while (before is { IsRest: true })
        {
            run.Add(before);
            before = BarRules.BeatBefore(before);
        }

        var after = BarRules.BeatAfter(rest);
        while (after is { IsRest: true })
        {
            run.Add(after);
            after = BarRules.BeatAfter(after);
        }

        bool isLetRing = before is { IsLetRing: true } && (after?.IsLetRing ?? true);
        bool isPalmMute = before is { IsPalmMute: true } && (after?.IsPalmMute ?? true);
        foreach (var beat in run)
        {
            beat.IsLetRing = isLetRing;
            beat.IsPalmMute = isPalmMute;
            done.Add(beat);
        }
    }
}
