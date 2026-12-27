using AlphaTab.Model;
using GuitarProWizard.Core.Building;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Split into voices (Voice menu, on the selection): a selected note that sounds on past the start of a later selected note of its voice makes that later
/// note go to another voice, by time. Each voice takes the first note that is free when it starts, as the MIDI import does; a note that starts together with
/// another is a chord and never splits. The sound of a note is its MIDI sound length when it has one, else the written length (a tie chain counts whole).
/// The moving is Move to voice's (rests stay behind, a tie moves whole, a voice is made with rests, a clash is refused), so every note sounds at the same
/// time as before. Never run on opening a file. Refused, with nothing changed: nothing selected, no overlap, more than four voices needed in a bar, and what
/// Move to voice refuses. Undo puts every voice back as it was.
/// </summary>
public sealed class SplitIntoVoicesCommand(IReadOnlyList<SelectedItem> items) : IEditCommand
{
    private List<MoveToVoiceCommand> steps = [];

    public string Description => "Split into voices";

    public EditResult Apply(Score score)
    {
        steps = [];
        var selected = new List<Beat>();
        string problem = ChordWriting.CollectBeats(score, items, selected);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        var plan = Plan(selected, out problem);
        if (problem.Length == 0 && plan.Count == 0)
        {
            problem = "No selected note sounds on past the start of a later note, so nothing was split.";
        }

        return problem.Length > 0 ? EditResult.Refused(problem) : Run(score, plan);
    }

    public void Undo(Score score) => UndoSteps(score);

    /// <summary>The beats that leave their voice, for each voice number (1 to 4) they go to; the sentence in <paramref name="problem"/> when a bar needs more voices than it can have.</summary>
    private static SortedDictionary<int, List<Beat>> Plan(List<Beat> selected, out string problem)
    {
        problem = "";
        var plan = new SortedDictionary<int, List<Beat>>();
        var candidates = selected.Where(beat => beat.GraceType == GraceType.None && beat.Notes.Any(NoteLength.StartsSound));
        var perVoice = candidates.GroupBy(beat => (Track: (int)beat.Voice.Bar.Staff.Track.Index, Staff: (int)beat.Voice.Bar.Staff.Index, Voice: (int)beat.Voice.Index));
        foreach (var group in perVoice)
        {
            // laneEnds[0] is the voice the notes are in; each further lane is one more voice. A lane is free when the sound in it has ended.
            var laneEnds = new List<int>();
            foreach (var beat in group.OrderBy(WrittenNoteSpan.StartOf))
            {
                int start = WrittenNoteSpan.StartOf(beat);
                int lane = laneEnds.FindIndex(end => WrittenNoteSpan.HasEnded(end, start));
                if (lane < 0)
                {
                    lane = laneEnds.Count;
                    laneEnds.Add(0);
                }

                if (lane >= AddVoiceCommand.MostVoices)
                {
                    problem = $"The notes in bar {beat.Voice.Bar.Index + 1} overlap in more than {AddVoiceCommand.MostVoices} voices, so nothing was split.";
                    return plan;
                }

                laneEnds[lane] = SoundEnd(beat);
                if (lane > 0)
                {
                    int voiceNumber = VoiceNumberOfLane(group.Key.Voice, lane);
                    plan.TryAdd(voiceNumber, []);
                    plan[voiceNumber].Add(beat);
                }
            }
        }

        return plan;
    }

    /// <summary>The voices other than the source voice, in order: lane 1 is the first of them (voice 1 splits into voices 2, 3, 4).</summary>
    private static int VoiceNumberOfLane(int sourceIndex, int lane) =>
        Enumerable.Range(0, AddVoiceCommand.MostVoices).Where(index => index != sourceIndex).ElementAt(lane - 1) + 1;

    /// <summary>Where the beat's sound ends: with its longest note, never before the written end.</summary>
    private static int SoundEnd(Beat beat) => beat.Notes.Where(NoteLength.StartsSound).Max(note =>
    {
        var (start, end) = WrittenNoteSpan.Of(note);
        return Math.Max(end, start + NoteLength.SoundTicks(note));
    });

    private EditResult Run(Score score, SortedDictionary<int, List<Beat>> plan)
    {
        var changedBars = new List<int>();
        foreach (var (voiceNumber, beats) in plan)
        {
            // The positions are worked out now: an earlier step has changed the voices (not the places of the beats still to move).
            var step = new MoveToVoiceCommand([.. beats.SelectMany(ItemsOf)], voiceNumber);
            var result = step.Apply(score);
            if (!result.Success)
            {
                UndoSteps(score);
                return result;
            }

            steps.Add(step);
            changedBars.AddRange(result.ChangedBars);
        }

        string dropped = LooseJoins.Sentence(steps.Sum(step => step.DroppedJoins));
        return EditResult.Done([.. changedBars.Distinct().Order()]) with { Message = dropped };
    }

    /// <summary>
    /// What Move to voice gets of a beat: the whole beat when all its notes start there, else the notes that do, one by one. A note held from a beat
    /// that stays remains where it is; one held from a beat that moves too goes along with its tie.
    /// </summary>
    private static IEnumerable<SelectedItem> ItemsOf(Beat beat)
    {
        var position = BeatPosition.Of(beat);
        return beat.Notes.All(NoteLength.StartsSound)
            ? [new SelectedItem(position, null)]
            : beat.Notes.Where(NoteLength.StartsSound).Select(note => new SelectedItem(position, Selection.NoteKey(note)));
    }

    /// <summary>Takes the steps back, last first, and forgets them.</summary>
    private void UndoSteps(Score score)
    {
        for (int index = steps.Count - 1; index >= 0; index--)
        {
            steps[index].Undo(score);
        }

        steps = [];
    }
}
