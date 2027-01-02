using System.Numerics;
using System.Runtime.InteropServices;
using GuitarProWizard.Core.Maps;

namespace GuitarProWizard.Core.Analyzer;

/// <summary>Counts a note table by one to three rules in one pass. Only the combinations that occur take memory.</summary>
public static class CountEngine
{
    private const int KeyBits = 21;

    public static CountTable Count(NoteTable table, CountRequest request)
    {
        if (request.Rules.Count is 0 or > CountRequest.MostRules)
        {
            throw new ArgumentException($"A count has 1 to {CountRequest.MostRules} rules.", nameof(request));
        }

        return new Run(table, request).Read();
    }

    /// <summary>The flags of a technique value, one by one; a plain note gives 0.</summary>
    private static IEnumerable<int> Flags(int value)
    {
        if (value == 0)
        {
            yield return 0;
        }

        for (uint rest = (uint)value; rest != 0; rest &= rest - 1)
        {
            yield return 1 << BitOperations.TrailingZeroCount(rest);
        }
    }

    private sealed class Run
    {
        private readonly NoteTable table;
        private readonly CountRequest request;
        private readonly NoteNeighbours? neighbours;
        private readonly CountNumbers[] numbers;
        private readonly bool splitsTechniques;

        /// <summary>For each combination (the numbers of its values side by side in one key): the notes and ticks.</summary>
        private readonly Dictionary<long, (long Notes, long Ticks)> found = [];

        public Run(NoteTable table, CountRequest request)
        {
            this.table = table;
            this.request = request;
            bool asksNeighbours = request.Rules.Any(rule => rule.NoteOffset != 0) || request.Filters.Any(filter => filter.NoteOffset != 0);
            neighbours = asksNeighbours ? new NoteNeighbours(table) : null;
            numbers = [.. request.Rules.Select(rule => new CountNumbers(StepsOf(rule, table.Song)))];
            splitsTechniques = request.Rules.Any(rule => rule.Property == NoteProperty.Technique);
        }

        public CountTable Read()
        {
            var bars = table.Column(NoteProperty.Bar);
            var tracks = table.Column(NoteProperty.Track);
            var lengths = table.Column(NoteProperty.Length);
            long notes = 0, ticks = 0, without = 0;
            Span<int> values = stackalloc int[CountRequest.MostRules];
            for (int row = 0; row < table.RowCount; row++)
            {
                if (!request.Scope.HoldsBar(bars[row]) || !request.Scope.HoldsTrack(tracks[row]) || !PassesFilters(row))
                {
                    continue;
                }

                if (!ReadValues(row, values))
                {
                    without++;
                    continue;
                }

                notes++;
                ticks += lengths[row];
                if (splitsTechniques)
                {
                    AddSplit(values, 0, 0, lengths[row]);
                }
                else
                {
                    Add(KeyOf(values), lengths[row]);
                }
            }

            var rows = found.Select(pair => new CountRow(ValuesOf(pair.Key), pair.Value.Notes, pair.Value.Ticks)).ToList();
            var counted = table.Song.Bars.Where(bar => request.Scope.HoldsBar(bar.Bar)).ToList();
            return new CountTable(request, table.Song, rows, new CountTotals(notes, ticks, without, counted.Count, counted.Sum(bar => bar.Seconds)));
        }

        /// <summary>Two sections of one name are counted as one, the way their name is read.</summary>
        private static Func<int, int> StepsOf(CountRule rule, NoteTableSong song) => rule.Property == NoteProperty.Section
            ? section => song.SectionNames.TakeWhile(name => name != song.SectionNames[section]).Count()
            : value => CountGroups.StepOf(rule.Grouping, value);

        /// <summary>False when one of the rules asks for something this note does not have.</summary>
        private bool ReadValues(int row, Span<int> values)
        {
            for (int index = 0; index < request.Rules.Count; index++)
            {
                values[index] = ValueAt(row, request.Rules[index].Property, request.Rules[index].NoteOffset);
                if (values[index] == NoteTable.None)
                {
                    return false;
                }
            }

            return true;
        }

        private int ValueAt(int row, NoteProperty property, int offset)
        {
            int asked = offset == 0 ? row : neighbours!.RowAt(row, offset);
            return asked < 0 ? NoteTable.None : table.Value(property, asked);
        }

        private bool PassesFilters(int row)
        {
            foreach (var filter in request.Filters)
            {
                int value = ValueAt(row, filter.Property, filter.NoteOffset);
                if (value == NoteTable.None || !Passes(filter, value))
                {
                    return false;
                }
            }

            return true;
        }

        private static bool Passes(CountFilter filter, int value) => filter.Test switch
        {
            CountTest.OneOf => IsOneOf(filter, value),
            CountTest.NotOneOf => !IsOneOf(filter, value),
            CountTest.Between => value >= filter.Values[0] && value <= filter.Values[1],
            _ => value < filter.Values[0] || value > filter.Values[1],
        };

        /// <summary>A technique is asked flag by flag: a muted note with a slide is one of the slides.</summary>
        private static bool IsOneOf(CountFilter filter, int value) => filter.Property == NoteProperty.Technique
            ? filter.Values.Any(flag => flag == 0 ? value == 0 : (value & flag) != 0)
            : filter.Values.Contains(value);

        private long KeyOf(ReadOnlySpan<int> values)
        {
            long key = 0;
            for (int index = 0; index < numbers.Length; index++)
            {
                key = (key << KeyBits) | (long)numbers[index].Of(values[index]);
            }

            return key;
        }

        /// <summary>A note with two techniques is counted under each of them.</summary>
        private void AddSplit(ReadOnlySpan<int> values, int index, long key, int length)
        {
            if (index == numbers.Length)
            {
                Add(key, length);
                return;
            }

            if (request.Rules[index].Property != NoteProperty.Technique)
            {
                AddSplit(values, index + 1, (key << KeyBits) | (long)numbers[index].Of(values[index]), length);
                return;
            }

            foreach (int flag in Flags(values[index]))
            {
                AddSplit(values, index + 1, (key << KeyBits) | (long)numbers[index].Of(flag), length);
            }
        }

        private void Add(long key, int length)
        {
            ref var sum = ref CollectionsMarshal.GetValueRefOrAddDefault(found, key, out _);
            sum = (sum.Notes + 1, sum.Ticks + length);
        }

        private int[] ValuesOf(long key)
        {
            var values = new int[numbers.Length];
            for (int index = values.Length - 1; index >= 0; index--)
            {
                values[index] = numbers[index].ValueOf((int)(key & ((1 << KeyBits) - 1)));
                key >>= KeyBits;
            }

            return values;
        }
    }

    /// <summary>Numbers the values of one rule as they appear, grouped first.</summary>
    private sealed class CountNumbers(Func<int, int> stepOf)
    {
        private readonly Dictionary<int, int> numberOf = [];
        private readonly List<int> steps = [];
        private readonly Dictionary<int, int> numberOfStep = [];

        public int Of(int value)
        {
            if (numberOf.TryGetValue(value, out int known))
            {
                return known;
            }

            int step = stepOf(value);
            if (!numberOfStep.TryGetValue(step, out int number))
            {
                number = steps.Count;
                steps.Add(step);
                numberOfStep[step] = number;
            }

            numberOf[value] = number;
            return number;
        }

        public int ValueOf(int number) => steps[number];
    }
}

/// <summary>
/// For each row of a table the note before and after it: the highest note of the nearest other start in the same track. All notes of a chord have the same
/// neighbours. Where a track rests for a whole bar or more, the notes on both sides are no neighbours.
/// </summary>
internal sealed class NoteNeighbours
{
    private const int Nobody = -1;

    private readonly int[] before;
    private readonly int[] after;

    public NoteNeighbours(NoteTable table)
    {
        before = new int[table.RowCount];
        after = new int[table.RowCount];
        Array.Fill(before, Nobody);
        Array.Fill(after, Nobody);
        var tracks = table.Column(NoteProperty.Track);
        var starts = table.Column(NoteProperty.Start);
        int earlierFirst = Nobody;
        long soundsUntil = 0;
        for (int first = 0; first < table.RowCount;)
        {
            int end = first + 1;
            while (end < table.RowCount && tracks[end] == tracks[first] && starts[end] == starts[first])
            {
                end++;
            }

            bool isNewTrack = first == 0 || tracks[first - 1] != tracks[first];
            soundsUntil = isNewTrack ? 0 : soundsUntil;
            if (!isNewTrack && starts[first] - soundsUntil < MeasureTicks(table, first - 1))
            {
                // The rows are sorted by pitch, so the last one of a start is its highest note.
                Array.Fill(before, first - 1, first, end - first);
                Array.Fill(after, end - 1, earlierFirst, first - earlierFirst);
            }

            for (int row = first; row < end; row++)
            {
                soundsUntil = Math.Max(soundsUntil, (long)starts[row] + table.Value(NoteProperty.Length, row));
            }

            earlierFirst = first;
            first = end;
        }
    }

    /// <summary>The row of the neighbour, or -1.</summary>
    public int RowAt(int row, int offset) => offset < 0 ? before[row] : after[row];

    private static int MeasureTicks(NoteTable table, int row)
    {
        var (beats, unit) = NoteTable.MeterOf(table.Value(NoteProperty.Meter, row));
        return beats * MapRuler.TicksPerWhole / unit;
    }
}
