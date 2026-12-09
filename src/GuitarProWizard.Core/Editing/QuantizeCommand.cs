using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>The grids of the Quantize tool, from a quarter note down to a 64th note, each also as a triplet, with their length in ticks (a quarter note is 960).</summary>
public static class QuantizeGrid
{
    private const int QuarterTicks = 960;
    private const int TripletNumerator = 2;
    private const int TripletDenominator = 3;
    private const string TripletSuffix = " triplet";

    private static readonly string[] Plain = ["1/4", "1/8", "1/16", "1/32", "1/64"];

    /// <summary>The names the dialog offers: 1/4, 1/8, 1/16, 1/32, 1/64, then the same as triplets.</summary>
    public static IReadOnlyList<string> Names { get; } = [.. Plain.Concat(Plain.Select(name => name + TripletSuffix))];

    /// <summary>The distance between two grid points in ticks; 0 for a name that is not a grid.</summary>
    public static int Ticks(string name)
    {
        bool isTriplet = name.EndsWith(TripletSuffix, StringComparison.Ordinal);
        int index = Array.IndexOf(Plain, isTriplet ? name[..^TripletSuffix.Length] : name);
        if (index < 0)
        {
            return 0;
        }

        int plainTicks = QuarterTicks >> index;
        return isTriplet ? plainTicks * TripletNumerator / TripletDenominator : plainTicks;
    }
}

/// <summary>What the Quantize tool does: the grid distance in ticks, the strength 0-100 percent.</summary>
public sealed record QuantizeSettings(int GridTicks, int Strength);

/// <summary>
/// Quantize: moves the sound of each selected note toward the nearest point of a grid (counted from the bar start), by the strength (100 =
/// onto the point, 50 = half way, 0 = nothing). The sound's start is its written place plus its MIDI timing offset, so only the offset
/// changes and the notation stays as it is; 100 % on a note that sits on the grid clears its offset. Undo puts every note's earlier values back.
/// </summary>
public sealed class QuantizeCommand(IReadOnlyList<SelectedItem> items, QuantizeSettings settings) : IEditCommand
{
    private const int PercentBase = 100;

    private readonly PerformanceChanges changes = new();

    public string Description => "Quantize";

    public EditResult Apply(Score score)
    {
        if (settings.GridTicks < 1 || settings.Strength is < 0 or > PercentBase)
        {
            return EditResult.Refused("Quantize needs a grid and a strength from 0 to 100.");
        }

        string problem = VelocityNotes.Collect(score, items, out var notes);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        changes.Clear();
        foreach (var note in notes)
        {
            var now = NotePerformances.Get(note) ?? new NotePerformance();
            double start = note.Beat.PlaybackStart;
            double moved = Snapped(start + now.OffsetTicks, settings.GridTicks, settings.Strength);
            changes.Write(note, now with { OffsetTicks = (int)Math.Round(moved - start, MidpointRounding.AwayFromZero) });
        }

        return changes.Any ? EditResult.Done(changes.Bars) : EditResult.Refused("No selected note moves with these settings.");
    }

    public void Undo(Score score) => changes.Undo();

    /// <summary>The time moved toward its nearest grid point (never before the bar start) by the strength percent.</summary>
    internal static double Snapped(double time, int gridTicks, int strength)
    {
        double target = Math.Max(0, Math.Round(time / gridTicks, MidpointRounding.AwayFromZero) * gridTicks);
        return time + ((target - time) * strength / PercentBase);
    }
}
