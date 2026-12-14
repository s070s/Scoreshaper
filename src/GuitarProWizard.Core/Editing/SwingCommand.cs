using System.Runtime.CompilerServices;
using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>Which notes swing: the off-beat eighth notes (the second of every pair of eighths) or the off-beat sixteenth notes.</summary>
public enum SwingUnit
{
    Eighth,
    Sixteenth,
}

/// <summary>The swing a bar was given: the unit and the amount in percent (50 = straight, about 67 = triplet feel, 75 = dotted feel).</summary>
public sealed record SwingMark(SwingUnit Unit, int Amount);

/// <summary>
/// The swing of each bar, kept beside the song (a master bar has no room for it, and a MIDI save must not swing twice: the swing is already in the
/// notes' timing offsets). A Guitar Pro save turns a mark into the nearest triplet-feel mark of the bar (<see cref="FeelOf"/>).
/// </summary>
public static class SwingMarks
{
    /// <summary>The least and most swing the tool gives, in percent of the pair of notes.</summary>
    public const int Straight = 50;
    public const int Hardest = 75;

    /// <summary>The most swing the roll's settings gave on their old scale (percent: 0 was straight, this the triplet feel, amount 66); kept to convert old saved settings.</summary>
    public const int RollMostPercent = 66;

    private const double TripletAmount = 200.0 / 3;
    private const double MidwayToTriplet = (Straight + TripletAmount) / 2;
    private const double MidwayToDotted = (TripletAmount + Hardest) / 2;

    private sealed class Box(SwingMark value)
    {
        public SwingMark Value { get; } = value;
    }

    private static readonly ConditionalWeakTable<MasterBar, Box> Table = [];

    /// <summary>The swing amount (50 to 66) of an old saved roll swing setting: 0 percent is straight (50), <see cref="RollMostPercent"/> is the triplet feel (66).</summary>
    public static int AmountOfRollPercent(int percent) => Straight + (percent * (RollMostPercent - Straight) / RollMostPercent);

    public static SwingMark? Get(MasterBar bar) => Table.TryGetValue(bar, out var box) ? box.Value : null;

    /// <summary>Gives the bar this swing; null takes it away.</summary>
    public static void Set(MasterBar bar, SwingMark? mark)
    {
        Table.Remove(bar);
        if (mark is not null)
        {
            Table.Add(bar, new Box(mark));
        }
    }

    /// <summary>The triplet feel nearest to the swing: straight below 58 percent, triplet up to 70, dotted above (the same for sixteenths).</summary>
    public static TripletFeel FeelOf(SwingMark mark)
    {
        bool isEighth = mark.Unit == SwingUnit.Eighth;
        if (mark.Amount < MidwayToTriplet)
        {
            return TripletFeel.NoTripletFeel;
        }

        bool isTriplet = mark.Amount < MidwayToDotted;
        return isTriplet ? (isEighth ? TripletFeel.Triplet8th : TripletFeel.Triplet16th) : (isEighth ? TripletFeel.Dotted8th : TripletFeel.Dotted16th);
    }
}

/// <summary>
/// Apply Swing: the off-beat notes of the unit (the second eighth, or the second sixteenth, of every pair counted from the bar start) start later,
/// so the pair splits amount : (100 - amount) instead of 50 : 50. The delay is added to the note's MIDI timing offset (50 percent adds nothing); the
/// notation stays as it is, so pitch, string and rhythm never change and no beat can be skipped. Each bar that got a swung note is marked with the
/// swing (<see cref="SwingMarks"/>) for the triplet feel a Guitar Pro save carries. A second Apply Swing on a bar with a mark of the same unit first takes
/// that mark's delay off, so the amount set is the amount heard (50 takes the swing away). Notes in a tuplet or off the pair grid are left alone.
/// Undo puts every note's earlier values and every bar's earlier mark back.
/// </summary>
public sealed class SwingCommand(IReadOnlyList<SelectedItem> items, SwingUnit unit, int amount) : IEditCommand
{
    private const int EighthTicks = 480;
    private const int SixteenthTicks = 240;
    private const int PercentBase = 100;
    private const double OnGridTolerance = 0.5;

    private readonly PerformanceChanges changes = new();
    private readonly List<(MasterBar Bar, SwingMark? Before)> marks = [];

    public string Description => "Apply swing";

    public EditResult Apply(Score score)
    {
        if (amount is < SwingMarks.Straight or > SwingMarks.Hardest)
        {
            return EditResult.Refused($"Swing is {SwingMarks.Straight} to {SwingMarks.Hardest} percent.");
        }

        string problem = VelocityNotes.Collect(score, items, out var notes);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        int unitTicks = unit == SwingUnit.Eighth ? EighthTicks : SixteenthTicks;
        int delay = DelayTicks(unitTicks, amount);
        changes.Clear();
        marks.Clear();
        foreach (var note in notes.Where(note => IsOffBeat(note, unitTicks)))
        {
            var now = NotePerformances.Get(note) ?? new NotePerformance();
            if (changes.Write(note, now with { OffsetTicks = now.OffsetTicks - EarlierDelay(note.Beat.Voice.Bar.MasterBar, unitTicks) + delay }))
            {
                MarkBar(note.Beat.Voice.Bar.MasterBar);
            }
        }

        return changes.Any ? EditResult.Done(changes.Bars) : EditResult.Refused("No selected note is an off-beat note that swings with this amount.");
    }

    public void Undo(Score score)
    {
        changes.Undo();
        foreach (var (bar, before) in marks)
        {
            SwingMarks.Set(bar, before);
        }
    }

    /// <summary>How many ticks the off-beat note of a pair of <paramref name="unitTicks"/> notes starts later at this amount (50 = none).</summary>
    internal static int DelayTicks(int unitTicks, int amount) => unitTicks * 2 * (amount - SwingMarks.Straight) / PercentBase;

    /// <summary>The delay the bar's earlier swing mark of the same unit already put on its off-beat notes, so the new amount replaces it and is not added to it.</summary>
    private int EarlierDelay(MasterBar bar, int unitTicks)
    {
        // A bar marked earlier in this run already holds the new mark: the mark from before the run is the one in the list.
        var earlier = marks.Any(entry => entry.Bar == bar) ? marks.First(entry => entry.Bar == bar).Before : SwingMarks.Get(bar);
        return earlier is not null && earlier.Unit == unit ? DelayTicks(unitTicks, earlier.Amount) : 0;
    }

    private static bool IsOffBeat(Note note, int unitTicks)
    {
        double inPair = note.Beat.PlaybackStart % (unitTicks * 2);
        return Math.Abs(inPair - unitTicks) < OnGridTolerance;
    }

    private void MarkBar(MasterBar bar)
    {
        if (marks.All(entry => entry.Bar != bar))
        {
            marks.Add((bar, SwingMarks.Get(bar)));
        }

        SwingMarks.Set(bar, new SwingMark(unit, amount));
    }
}
