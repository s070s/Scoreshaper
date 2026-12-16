using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Clean up (Bar menu): the selected bars of the first selected track go back to what the page works out by itself, in one undo step. Beams (a beat that ends or joins a
/// beam), stems (a stem up or down) and the spelling of the notes (a sharp, a flat, a natural or no sign written on purpose, which a Guitar Pro file brings in on every
/// note) are reset, as Reset beams, Stem auto and Spell automatic do one by one. The notes, their pitch and their timing are not touched, so the song sounds the same; voices,
/// slurs, dynamics and the other marks stay (Split into voices and Delete empty rests are lines of their own).
/// </summary>
public sealed class CleanUpCommand(BeatPosition start, int barCount) : IEditCommand
{
    private BeatSnapshot? snapshot;

    public string Description => "Clean up";

    public EditResult Apply(Score score)
    {
        if (Selection.Find(score, start) is not { } first)
        {
            return EditResult.Refused("Select the bars to clean up.");
        }

        var staff = first.Voice.Bar.Staff;
        var beats = staff.Bars.Skip(start.Bar).Take(barCount).SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).ToList();
        var dirty = beats.Where(NeedsCleaning).ToList();
        if (dirty.Count == 0)
        {
            return EditResult.Refused("The selected bars are clean already.");
        }

        snapshot = BeatSnapshot.Take(dirty);
        dirty.ForEach(Reset);
        return BarRules.FinishAndCheck(snapshot);
    }

    public void Undo(Score score)
    {
        snapshot!.Restore();
        BarRules.Finish(snapshot.Bars);
        NoteCommand.RefreshBars(snapshot.Bars);
    }

    private static bool NeedsCleaning(Beat beat) =>
        beat.BeamingMode != BeatBeamingMode.Auto || beat.PreferredBeamDirection is not null || beat.Notes.Any(note => note.AccidentalMode != NoteAccidentalMode.Default);

    private static void Reset(Beat beat)
    {
        beat.BeamingMode = BeatBeamingMode.Auto;
        beat.PreferredBeamDirection = null;
        foreach (var note in beat.Notes)
        {
            note.AccidentalMode = NoteAccidentalMode.Default;
        }
    }
}

/// <summary>The Clean up line of the Bar menu: no window, no key; one undo step.</summary>
public static class CleanUpTool
{
    public const string Group = "Note length";

    public static EditResult Run(EditorScreen screen, ToolValues values) =>
        GeneratorSpan.From(screen.Score, screen.Selection.Items, out _) is { } span
            ? screen.Apply(new CleanUpCommand(span.Start, span.BarTicks.Count))
            : EditResult.Refused("Select the bars to clean up.");
}
