using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>How the whole part sits against the beat: on it, a little behind it (laid back) or a little ahead of it (pushing).</summary>
public enum GrooveFeel
{
    Even,
    LaidBack,
    Pushing,
}

/// <summary>
/// Groove and swing (FR-H08): over the given notes, the off-beat notes of the unit swing (<see cref="SwingCommand"/>, with the roll's 0 to
/// <see cref="SwingMarks.RollMostPercent"/> percent as <see cref="SwingMarks.AmountOfRollPercent"/>), the notes on a quarter-note beat get <paramref name="accent"/> more
/// velocity (kept to 1-127), and the feel moves every note <see cref="FeelTicks"/> ticks later (laid back) or earlier (pushing). All of it is MIDI timing and
/// velocity (<see cref="NotePerformances"/>): the notation stays as it is, so no beat can be skipped, and a Guitar Pro save rounds the values and warns once.
/// Refused when nothing would change. One undo step: undo puts every note's earlier values and every bar's earlier swing mark back.
/// </summary>
public sealed class GrooveCommand(IReadOnlyList<SelectedItem> items, SwingUnit unit, int swingPercent, int accent, GrooveFeel feel) : IEditCommand
{
    /// <summary>The most velocity the accent adds to a note on the beat.</summary>
    public const int MostAccent = 60;

    /// <summary>How far the feel moves the notes: about 16 milliseconds at 120 beats per minute.</summary>
    public const int FeelTicks = 30;

    private const int QuarterTicks = 960;
    private const double OnGridTolerance = 0.5;

    private readonly PerformanceChanges changes = new();
    private SwingCommand? swing;

    public string Description => "Groove and swing";

    public EditResult Apply(Score score)
    {
        if (swingPercent is < 0 or > SwingMarks.RollMostPercent || accent is < 0 or > MostAccent)
        {
            return EditResult.Refused($"Swing is 0 to {SwingMarks.RollMostPercent} percent and the accent 0 to {MostAccent}.");
        }

        string problem = VelocityNotes.Collect(score, items, out var notes);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        var bars = new List<int>();
        swing = null;
        changes.Clear();
        if (swingPercent > 0)
        {
            var swung = new SwingCommand(items, unit, SwingMarks.AmountOfRollPercent(swingPercent));
            if (swung.Apply(score) is { Success: true } swingResult)
            {
                swing = swung;
                bars.AddRange(swingResult.ChangedBars);
            }
        }

        // The accent and the feel are read after the swing, so a note keeps the delay the swing gave it.
        foreach (var note in notes)
        {
            var now = NotePerformances.Get(note) ?? new NotePerformance();
            int? velocity = IsOnBeat(note) && accent > 0 ? VelocityNotes.Clamp(VelocityNotes.Of(note) + accent) : now.Velocity;
            changes.Write(note, now with { Velocity = velocity, OffsetTicks = now.OffsetTicks + FeelOffset() });
        }

        bars.AddRange(changes.Bars);
        return swing is null && !changes.Any
            ? EditResult.Refused("Nothing changes: the swing, accent and feel are all off, or no selected note is an off-beat note.")
            : EditResult.Done([.. bars.Distinct().Order()]);
    }

    public void Undo(Score score)
    {
        changes.Undo();
        swing?.Undo(score);
    }

    private static bool IsOnBeat(Note note) => note.Beat.PlaybackStart % QuarterTicks < OnGridTolerance;

    private int FeelOffset() => feel switch
    {
        GrooveFeel.LaidBack => FeelTicks,
        GrooveFeel.Pushing => -FeelTicks,
        _ => 0,
    };
}
