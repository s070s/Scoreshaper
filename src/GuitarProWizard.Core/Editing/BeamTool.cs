using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The two beam lines (Technique menu, Marks) and the beam setting of a beat as a mark the shared stage 3 rules know (hover tip, copy, Guitar Pro save check).
/// A beat can end its beam (the next note starts a new beam) or join the next beat's beam; a Guitar Pro save keeps both exactly (probe RHY-012), and a song opened
/// from a file keeps its beams as they are. Straight (horizontal) beams are not built: alphaTab has no field for them (probes RHY-018, LAY-030).
/// </summary>
public static class BeamTool
{
    /// <summary>The Tools menu group (the Technique menu lists the lines under Marks).</summary>
    public const string Group = "Note length";

    private const string BrokenText = "broken after this note";
    private const string JoinedText = "joined to the next note";

    public static Stage3Mark Beam { get; } = new(
        "beam",
        beat => beat.BeamingMode switch
        {
            BeatBeamingMode.ForceSplitToNext => BrokenText,
            BeatBeamingMode.ForceMergeWithNext => JoinedText,
            _ => null,
        },
        (beat, value) =>
        {
            // Only notes shorter than a quarter note have a beam to break or join.
            if (IsBeamable(beat))
            {
                beat.BeamingMode = value == BrokenText ? BeatBeamingMode.ForceSplitToNext : BeatBeamingMode.ForceMergeWithNext;
            }
        },
        beat => beat.BeamingMode = BeatBeamingMode.Auto);

    /// <summary>Break beam here: the beam of each selected note ends after it; when every selected note is broken already, the same line joins them to the next note again.</summary>
    public static EditResult RunBreakOrJoin(EditorScreen screen, ToolValues values)
    {
        var notesByBeat = new Dictionary<Beat, List<Note>>();
        string problem = MovePlanner.CollectNotes(screen.Score, screen.Selection.Items, notesByBeat);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        if (!notesByBeat.Keys.Any(IsBeamable))
        {
            return EditResult.Refused("A beam joins notes shorter than a quarter note: select eighth notes or shorter.");
        }

        bool allBroken = IsBrokenHere(screen, screen.Selection.Items);
        return screen.Apply(new Stage3MarkCommand(screen.Selection.Items, Beam, allBroken ? JoinedText : BrokenText));
    }

    /// <summary>Whether every note of the items that can have a beam is broken after it, so the line joins them again.</summary>
    public static bool IsBrokenHere(EditorScreen screen, IReadOnlyList<SelectedItem> items)
    {
        var notesByBeat = new Dictionary<Beat, List<Note>>();
        string problem = MovePlanner.CollectNotes(screen.Score, items, notesByBeat);
        var beamable = notesByBeat.Keys.Where(IsBeamable).ToList();
        return problem.Length == 0 && beamable.Count > 0 && beamable.All(beat => Beam.Read(beat) == BrokenText);
    }

    /// <summary>Reset beams: the selected notes beam as the time signature says again.</summary>
    public static EditResult RunReset(EditorScreen screen, ToolValues values) => screen.Apply(new Stage3MarkCommand(screen.Selection.Items, Beam, null));

    /// <summary>
    /// For a beat in its voice that got another length, or that is the last piece of a cut one: a quarter or longer and a rest have no beam, so their mark
    /// goes, and the beat before in the bar no longer joins them. The caller's undo must hold the beat before.
    /// </summary>
    public static void AfterNewLength(Beat beat)
    {
        int index = beat.Voice.Beats.IndexOf(beat);
        AfterNewLength(beat, index > 0 ? beat.Voice.Beats[index - 1] : null);
    }

    /// <summary>The same for a beat that is not in its voice yet; <paramref name="before"/> stands before it in the bar.</summary>
    public static void AfterNewLength(Beat beat, Beat? before)
    {
        if (IsBeamable(beat) && !beat.IsRest)
        {
            return;
        }

        beat.BeamingMode = BeatBeamingMode.Auto;
        if (before?.BeamingMode == BeatBeamingMode.ForceMergeWithNext)
        {
            before.BeamingMode = BeatBeamingMode.Auto;
        }
    }

    private static bool IsBeamable(Beat beat) => beat.Duration > Duration.Quarter;
}
