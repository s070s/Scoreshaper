using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>What the humanize and randomize tools share: the group of the Tools menus, the seed that makes a run repeatable, and one random draw.</summary>
public static class HumanizeNotes
{
    /// <summary>The group of the humanize tools in the Tools menus.</summary>
    public const string Group = VelocityNotes.Group;

    /// <summary>The key of the seed setting; the tool dialog shows a Roll button beside the field with this key.</summary>
    public const string SeedKey = "seed";

    /// <summary>The highest seed (a seed is a whole number from 0, so a run can be typed in again).</summary>
    public const int HighestSeed = 999_999;

    private const int DefaultSeed = 1;

    /// <summary>The seed setting of a tool dialog: the same seed on the same notes gives the same result.</summary>
    public static ToolField SeedField { get; } = ToolField.Number(SeedKey, "Random pattern number", DefaultSeed, 0, HighestSeed).Explained("Press New random to pick another number.");

    /// <summary>A new seed for the Roll button.</summary>
    public static int RollSeed(Random random) => random.Next(HighestSeed + 1);

    /// <summary>A random whole number from -amount to +amount (0 when the amount is 0). Always uses one draw, so a run keeps its other values when one amount changes.</summary>
    public static int Draw(Random random, int amount) => (int)Math.Round(((random.NextDouble() * 2) - 1) * amount, MidpointRounding.AwayFromZero);

    /// <summary>A random fraction from -1 to +1.</summary>
    public static double DrawFraction(Random random) => (random.NextDouble() * 2) - 1;
}

/// <summary>
/// The per-note MIDI values (<see cref="NotePerformances"/>) a command writes, with what each note had before, so undo puts every note back
/// exactly. A note whose values would not change is left alone and not recorded.
/// </summary>
internal sealed class PerformanceChanges
{
    private readonly List<(Note Note, NotePerformance? Before)> changed = [];

    public bool Any => changed.Count > 0;

    /// <summary>The bar indexes (0-based) of the changed notes.</summary>
    public IReadOnlyList<int> Bars => [.. changed.Select(entry => (int)entry.Note.Beat.Voice.Bar.Index).Distinct().Order()];

    public void Clear() => changed.Clear();

    /// <summary>Gives the note these values; false (and nothing written) when it already has them.</summary>
    public bool Write(Note note, NotePerformance next)
    {
        var before = NotePerformances.Get(note);
        if (next == (before ?? new NotePerformance()))
        {
            return false;
        }

        changed.Add((note, before));
        NotePerformances.Set(note, next);
        return true;
    }

    public void Undo()
    {
        foreach (var (note, before) in changed)
        {
            NotePerformances.Set(note, before);
        }
    }
}

/// <summary>
/// Humanize: gives each selected note a small random change of velocity (up to the range, either way, kept to 1-127) and of timing (up to
/// the ticks, either way, added to the note's MIDI timing offset, so the notation stays on the grid). The same seed on the same notes gives
/// the same result. Pitch, string and rhythm are never touched, so no beat can be skipped. Undo puts every note's earlier values back.
/// </summary>
public sealed class HumanizeCommand(IReadOnlyList<SelectedItem> items, int velocityRange, int timingTicks, int seed) : IEditCommand
{
    private readonly PerformanceChanges changes = new();

    public string Description => "Humanize";

    public EditResult Apply(Score score)
    {
        string problem = VelocityNotes.Collect(score, items, out var notes);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        var random = new Random(seed);
        changes.Clear();
        foreach (var note in notes)
        {
            int velocityChange = HumanizeNotes.Draw(random, velocityRange);
            int timingChange = HumanizeNotes.Draw(random, timingTicks);
            var now = NotePerformances.Get(note) ?? new NotePerformance();
            int velocity = VelocityNotes.Clamp(VelocityNotes.Of(note) + velocityChange);
            changes.Write(note, now with
            {
                Velocity = velocity == VelocityNotes.Of(note) ? now.Velocity : velocity,
                OffsetTicks = now.OffsetTicks + timingChange,
            });
        }

        return changes.Any ? EditResult.Done(changes.Bars) : EditResult.Refused("No selected note changes with these amounts.");
    }

    public void Undo(Score score) => changes.Undo();
}
