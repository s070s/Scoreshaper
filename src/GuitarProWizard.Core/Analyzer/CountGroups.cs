using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Maps;

namespace GuitarProWizard.Core.Analyzer;

/// <summary>Puts numbers into steps. A value on the border of two steps belongs to the upper one. A step is named by its own lowest or nearest value.</summary>
public static class CountGroups
{
    internal const int WholeTicks = MapRuler.TicksPerWhole;

    private const int LoudestMark = 7;
    private const int NoteValueCount = 7;

    /// <summary>The note values from a 64th triplet to a dotted whole note in ticks, rising.</summary>
    public static IReadOnlyList<int> NoteValues { get; } = [.. Enumerable.Range(0, NoteValueCount).SelectMany(halving => Variants(WholeTicks >> halving)).Order()];

    private static IEnumerable<int> Variants(int ticks) => [ticks, Dotted(ticks), Triplet(ticks)];

    internal static int Dotted(int ticks) => ticks * 3 / 2;

    internal static int Triplet(int ticks) => ticks * 2 / 3;

    /// <summary>The steps that make sense for a property, every value by itself first.</summary>
    public static IReadOnlyList<CountGrouping> For(NoteProperty property) => property switch
    {
        NoteProperty.Tempo => [CountGrouping.None, CountGrouping.Tempo5, CountGrouping.Tempo10, CountGrouping.Tempo20],
        NoteProperty.Loudness => [CountGrouping.None, CountGrouping.LoudnessMark],
        NoteProperty.Length => [CountGrouping.None, CountGrouping.NoteValue],
        _ => [CountGrouping.None],
    };

    public static int StepOf(CountGrouping grouping, int value) => grouping switch
    {
        CountGrouping.Tempo5 => LowerBorder(value, 5),
        CountGrouping.Tempo10 => LowerBorder(value, 10),
        CountGrouping.Tempo20 => LowerBorder(value, 20),
        CountGrouping.LoudnessMark => NoteFilter.PppVelocity + (MarkOf(value) * NoteFilter.VelocityStep),
        CountGrouping.NoteValue => NearestNoteValue(value),
        _ => value,
    };

    /// <summary>How many values a tempo step holds; 1 for every other grouping.</summary>
    public static int SizeOf(CountGrouping grouping) => grouping switch
    {
        CountGrouping.Tempo5 => 5,
        CountGrouping.Tempo10 => 10,
        CountGrouping.Tempo20 => 20,
        _ => 1,
    };

    /// <summary>The written mark nearest to a velocity: 0 = ppp to 7 = fff.</summary>
    internal static int MarkOf(int velocity) => Math.Clamp((velocity - NoteFilter.PppVelocity + (NoteFilter.VelocityStep / 2)) / NoteFilter.VelocityStep, 0, LoudestMark);

    private static int LowerBorder(int value, int size) => value - (value % size);

    /// <summary>The note value with the smallest ratio to the length: 1200 ticks lie nearer to a dotted quarter than to a quarter.</summary>
    private static int NearestNoteValue(int ticks)
    {
        int index = 0;
        // The border between two lengths is the one that is as many times longer than the one as it is shorter than the other.
        while (index + 1 < NoteValues.Count && (long)ticks * ticks >= (long)NoteValues[index] * NoteValues[index + 1])
        {
            index++;
        }

        return NoteValues[index];
    }
}
