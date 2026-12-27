using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// A crescendo or diminuendo hairpin (type None takes it off) over the selected notes. Each voice of the selection gets its own hairpin: every beat from its first to its
/// last selected note carries the mark (a Guitar Pro file keeps a hairpin as that mark on each of its beats), so it ends on the last selected note and hairpins can follow
/// each other. A hairpin needs at least two selected notes in a voice; one is enough to take it off. alphaTab only draws a hairpin, so playing is made to follow it when the MIDI is generated
/// (<see cref="Export.HairpinSwell"/>: the velocities rise or fall in a straight line over the hairpin by <see cref="LoudnessChange"/>, two dynamic steps); the notes'
/// own velocities are not changed. One undo step.
/// </summary>
public sealed class HairpinCommand(IReadOnlyList<SelectedItem> items, CrescendoType type) : IEditCommand
{
    /// <summary>The velocity a hairpin adds or takes away over its length: two steps of the dynamics (16 apart).</summary>
    public const int LoudnessChange = 32;

    public const string TooFewSentence = "A hairpin needs at least two selected notes.";

    private readonly List<(BeatPosition Position, CrescendoType Before)> changed = [];
    private readonly FilledRestVoices restVoices = new();

    public string Description => type switch
    {
        CrescendoType.Crescendo => "Add crescendo",
        CrescendoType.Decrescendo => "Add diminuendo",
        _ => "Remove hairpin",
    };

    public EditResult Apply(Score score)
    {
        string problem = Ranges(score, items, out var ranges, fewest: type == CrescendoType.None ? 1 : 2);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        if (type != CrescendoType.None)
        {
            ranges = WithRestsInUnusedBars(ranges, restVoices);
        }

        changed.Clear();
        foreach (var beat in ranges.SelectMany(range => range).Where(beat => beat.Crescendo != type))
        {
            changed.Add((BeatPosition.Of(beat), beat.Crescendo));
            beat.Crescendo = type;
        }

        if (changed.Count == 0)
        {
            return EditResult.Refused(type == CrescendoType.None ? "The selected notes have no hairpin." : "The selected notes have this hairpin already.");
        }

        var beats = ranges.SelectMany(range => range).ToList();
        return EditResult.Done([.. beats.Select(beat => (int)beat.Voice.Bar.Index).Distinct().Order()]);
    }

    public void Undo(Score score)
    {
        foreach (var (position, before) in changed)
        {
            Selection.Find(score, position)!.Crescendo = before;
        }

        restVoices.Undo();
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

    /// <summary>
    /// A Guitar Pro file keeps a line as a mark on each of its beats, but no beat of a bar the voice does not use: such bars under a line get rests first.
    /// Returns the ranges with those rests in them.
    /// </summary>
    internal static List<List<Beat>> WithRestsInUnusedBars(List<List<Beat>> ranges, FilledRestVoices restVoices) => ranges.Select(range =>
    {
        var unused = range.Where(beat => BarRebuild.IsUnused(beat.Voice)).Select(beat => beat.Voice).ToList();
        if (unused.Count == 0)
        {
            return range;
        }

        var staff = unused[0].Bar.Staff;
        restVoices.Fill(staff, (int)unused[0].Index, (int)unused[0].Bar.Index, (int)unused[^1].Bar.Index);
        int firstBar = (int)range[0].Voice.Bar.Index;
        BarRules.Finish(staff.Bars.Skip(firstBar).Take((int)range[^1].Voice.Bar.Index - firstBar + 1));
        return BeatsFromTo(range[0], range[^1]);
    }).ToList();

    internal static List<Beat> BeatsFromTo(Beat first, Beat last)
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
}
