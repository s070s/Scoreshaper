using AlphaTab.Model;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Music;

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
        // Latest first: a note written twice gets its oldest values back.
        foreach (var (note, before) in Enumerable.Reverse(changed))
        {
            NotePerformances.Set(note, before);
        }
    }
}

/// <summary>
/// Humanize: gives each selected note a small random change of velocity (up to the range, either way, kept to 1-127), of start (up to the
/// milliseconds, either way, added to the note's MIDI timing offset) and of end (up to the milliseconds, either way, added to the note's MIDI
/// sound length, never below a short minimum). Milliseconds are turned into ticks at the tempo of the note's bar. The notation stays on the grid
/// and only the sound changes. The same seed on the same notes gives the same result. Pitch, string and rhythm are never touched, so no beat can
/// be skipped. Undo puts every note's earlier values back.
/// </summary>
public sealed class HumanizeCommand(IReadOnlyList<SelectedItem> items, int velocityRange, int startMilliseconds, int endMilliseconds, int seed) : IEditCommand
{
    /// <summary>The shortest a note may be made to sound (a note that was shorter already keeps its own length).</summary>
    private const int ShortestSoundTicks = 30;

    private readonly PerformanceChanges changes = new();

    public string Description => "Humanize";

    public EditResult Apply(Score score)
    {
        if (items.Count == 0)
        {
            return EditResult.Refused(RollOperationSupport.NoneSelected);
        }

        string problem = VelocityNotes.Collect(score, items, out var notes);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        var random = new Random(seed);
        var tempos = new TempoCurve(score);
        changes.Clear();
        foreach (var note in notes)
        {
            // One draw per amount for every note, so changing one amount does not change what the others give.
            int velocityChange = HumanizeNotes.Draw(random, velocityRange);
            double startFraction = HumanizeNotes.DrawFraction(random);
            double endFraction = HumanizeNotes.DrawFraction(random);
            double tempo = tempos.At(tempos.BarStart((int)note.Beat.Voice.Bar.Index) + note.Beat.PlaybackStart);
            var now = NotePerformances.Get(note) ?? new NotePerformance();
            int velocity = VelocityNotes.Clamp(VelocityNotes.Of(note) + velocityChange);
            changes.Write(note, now with
            {
                Velocity = velocity == VelocityNotes.Of(note) ? now.Velocity : velocity,
                OffsetTicks = now.OffsetTicks + TickChange(startFraction, startMilliseconds, tempo),
                LengthTicks = NewLength(note, now, TickChange(endFraction, endMilliseconds, tempo)),
            });
        }

        return changes.Any ? EditResult.Done(changes.Bars) : EditResult.Refused("No selected note changes with these amounts.");
    }

    public void Undo(Score score) => changes.Undo();

    /// <summary>A change of up to the milliseconds either way, as whole ticks at the tempo (0 when the amount is 0).</summary>
    private static int TickChange(double fraction, int milliseconds, double tempo) =>
        (int)Math.Round(fraction * RollOperations.MillisecondsToTicks(milliseconds, tempo), MidpointRounding.AwayFromZero);

    /// <summary>The note's stored sound length after the change: left as it was when nothing moves, else the sound length plus the change, not below the shortest sound.</summary>
    private static int? NewLength(Note note, NotePerformance now, int change)
    {
        if (change == 0 || NoteLength.SoundsByItsMarks(note))
        {
            return now.LengthTicks;
        }

        int length = NoteLength.SoundTicks(note);
        int shortest = Math.Min(length, ShortestSoundTicks);
        return NoteLength.StoredTicks(note, Math.Max(length + change, shortest));
    }
}
