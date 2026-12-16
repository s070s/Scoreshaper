using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// A crescendo or diminuendo hairpin (type None takes it off) over the selected notes. Each voice of the selection gets its own hairpin: every beat from its first to its
/// last selected note carries the mark (a Guitar Pro file keeps a hairpin as that mark on each of its beats), so it ends on the last selected note and hairpins can follow
/// each other. A hairpin needs at least two selected notes in a voice. alphaTab only draws a hairpin, so playing is made to follow it: the notes get exact velocities that
/// rise (or fall) in a straight line over the hairpin by <see cref="LoudnessChange"/>, two dynamic steps, from the velocity of the first note. One undo step.
/// </summary>
public sealed class HairpinCommand(IReadOnlyList<SelectedItem> items, CrescendoType type) : IEditCommand
{
    /// <summary>The velocity a hairpin adds or takes away over its length: two steps of the dynamics (16 apart).</summary>
    public const int LoudnessChange = 32;

    public const string TooFewSentence = "A hairpin needs at least two selected notes.";

    private readonly List<(BeatPosition Position, CrescendoType Before)> changed = [];
    private readonly List<RampVelocityCommand> ramps = [];

    public string Description => type switch
    {
        CrescendoType.Crescendo => "Add crescendo",
        CrescendoType.Decrescendo => "Add diminuendo",
        _ => "Remove hairpin",
    };

    public EditResult Apply(Score score)
    {
        string problem = Ranges(score, items, out var ranges);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        changed.Clear();
        ramps.Clear();
        foreach (var beat in ranges.SelectMany(range => range).Where(beat => beat.Crescendo != type))
        {
            changed.Add((BeatPosition.Of(beat), beat.Crescendo));
            beat.Crescendo = type;
        }

        if (type != CrescendoType.None)
        {
            ranges.ForEach(RampOver);
        }

        if (changed.Count == 0 && ramps.Count == 0)
        {
            return EditResult.Refused(type == CrescendoType.None ? "The selected notes have no hairpin." : "The selected notes have this hairpin already.");
        }

        var beats = ranges.SelectMany(range => range).ToList();
        return EditResult.Done([.. beats.Select(beat => (int)beat.Voice.Bar.Index).Distinct().Order()]);
    }

    public void Undo(Score score)
    {
        foreach (var ramp in Enumerable.Reverse(ramps))
        {
            ramp.Undo(score);
        }

        foreach (var (position, before) in changed)
        {
            Selection.Find(score, position)!.Crescendo = before;
        }
    }

    /// <summary>
    /// The beats of each hairpin the selection makes: per voice, from the first to the last selected beat that has a note. "" or the sentence that says why not (nothing
    /// selected, or no voice with <paramref name="fewest"/> selected beats).
    /// </summary>
    public static string Ranges(Score score, IReadOnlyList<SelectedItem> items, out List<List<Beat>> ranges, string tooFewSentence = TooFewSentence, int fewest = 2)
    {
        ranges = [];
        var notesByBeat = new Dictionary<Beat, List<Note>>();
        string problem = MovePlanner.CollectNotes(score, items, notesByBeat);
        if (problem.Length > 0)
        {
            return problem;
        }

        var voices = notesByBeat.Keys.GroupBy(beat => (Track: beat.Voice.Bar.Staff.Track.Index, Staff: beat.Voice.Bar.Staff.Index, Voice: beat.Voice.Index));
        foreach (var voice in voices)
        {
            var selected = voice.OrderBy(beat => beat.Voice.Bar.Index).ThenBy(beat => beat.Index).ToList();
            if (selected.Count >= fewest)
            {
                ranges.Add(BeatsFromTo(selected[0], selected[^1]));
            }
        }

        return ranges.Count == 0 ? tooFewSentence : "";
    }

    private static List<Beat> BeatsFromTo(Beat first, Beat last)
    {
        var beats = new List<Beat>();
        for (var beat = first; beat is not null; beat = beat.NextBeat)
        {
            beats.Add(beat);
            if (beat == last)
            {
                break;
            }
        }

        return beats;
    }

    /// <summary>Gives the notes under the hairpin velocities in a straight line from the first note's velocity, two dynamic steps up or down.</summary>
    private void RampOver(List<Beat> range)
    {
        var withNotes = range.Where(beat => beat.Notes.Count > 0).ToList();
        if (withNotes.Count < 2)
        {
            return;
        }

        int start = VelocityNotes.Of(withNotes[0].Notes[0]);
        int end = VelocityNotes.Clamp(start + (type == CrescendoType.Crescendo ? LoudnessChange : -LoudnessChange));
        var ramp = new RampVelocityCommand([.. withNotes.Select(beat => new SelectedItem(BeatPosition.Of(beat), null))], start, end, RampCurve.Straight, 100);
        if (ramp.Apply(withNotes[0].Voice.Bar.Staff.Track.Score).Success)
        {
            ramps.Add(ramp);
        }
    }
}
