using AlphaTab.Model;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Sets the Guitar Pro vibrato mark (slight or wide) on the selected notes, or takes it off (the Technique menu's Vibrato line). A drawn vibrato curve of a
/// note is replaced by the mark; a vibrato that sits on the whole beat is kept on the beat's notes that are not selected. The mark is saved with the song and the
/// MIDI file plays it as a pitch-wheel wave. A drum hit has no pitch to swing, so a drum beat is skipped (and refused when every beat is a drum beat).
/// </summary>
public sealed class VibratoMarkCommand(IReadOnlyList<SelectedItem> items, VibratoType target) : NoteEffectCommand(items)
{
    public override string Description => target switch
    {
        VibratoType.Slight => "Add slight vibrato",
        VibratoType.Wide => "Add wide vibrato",
        _ => "Remove vibrato",
    };

    protected override string NothingChangesSentence => target == VibratoType.None ? "The selected notes have no vibrato." : "The selected notes have this vibrato already.";

    protected override string RefusalFor(IReadOnlyCollection<Beat> beats) =>
        beats.All(beat => beat.Voice.Bar.Staff.IsPercussion) ? "Vibrato does not apply to a drum track." : "";

    protected override EffectPlan Plan(Beat beat, IReadOnlyList<Note> notes)
    {
        if (beat.Voice.Bar.Staff.IsPercussion)
        {
            return EffectPlan.Skip;
        }

        return notes.All(note => EffectiveVibrato(note) == target && !HasVibratoWheel(note)) ? EffectPlan.Already : EffectPlan.Write;
    }

    protected override SkipReason SkipReasonFor(Beat beat, IReadOnlyList<Note> notes) => SkipReason.MarkNotOnDrums;

    protected override void Write(Beat beat, IReadOnlyList<Note> notes)
    {
        KeepBeatVibratoOnOtherNotes(beat, notes);
        foreach (var note in notes)
        {
            RollCurveClearCommand.ClearVibrato(note);
            note.Vibrato = target;
        }
    }

    /// <summary>Before the beat's vibrato is taken off: the notes that are not selected get it as their own mark.</summary>
    internal static void KeepBeatVibratoOnOtherNotes(Beat beat, IReadOnlyList<Note> notes)
    {
        if (beat.Vibrato == VibratoType.None)
        {
            return;
        }

        var others = beat.Notes.Where(note => !notes.Contains(note)).ToList();
        others.ForEach(note => note.Vibrato = note.Vibrato == VibratoType.None ? beat.Vibrato : note.Vibrato);
    }

    /// <summary>The mark to set next on these notes: slight, then wide, then none. Notes that do not all have the same mark start again at slight.</summary>
    public static VibratoType NextFor(IEnumerable<Note> notes)
    {
        var marks = notes.Where(note => !note.Beat.Voice.Bar.Staff.IsPercussion).Select(EffectiveVibrato).Distinct().ToList();
        if (marks.Count != 1)
        {
            return VibratoType.Slight;
        }

        return marks[0] switch
        {
            VibratoType.Slight => VibratoType.Wide,
            VibratoType.Wide => VibratoType.None,
            _ => VibratoType.Slight,
        };
    }

    private static VibratoType EffectiveVibrato(Note note) => note.Vibrato != VibratoType.None ? note.Vibrato : note.Beat.Vibrato;

    private static bool HasVibratoWheel(Note note) => RollCurves.Of(note) is { Source: RollCurveSource.Wheel, Kind: RollCurveKind.Vibrato };
}

/// <summary>The Technique menu's Vibrato line: each run moves the selected notes one step along slight, wide and none.</summary>
public static class VibratoMarkTool
{
    public static EditResult Run(EditorScreen screen, ToolValues values)
    {
        var notesByBeat = new Dictionary<Beat, List<Note>>();
        string problem = MovePlanner.CollectNotes(screen.Score, screen.Selection.Items, notesByBeat);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        var target = VibratoMarkCommand.NextFor(notesByBeat.Values.SelectMany(notes => notes));
        return screen.Apply(new VibratoMarkCommand(screen.Selection.Items, target));
    }
}
