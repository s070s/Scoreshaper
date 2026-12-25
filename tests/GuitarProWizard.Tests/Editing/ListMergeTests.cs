using System.Collections.ObjectModel;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class ListMergeTests
{
    private sealed class Row(string key, int value = 0)
    {
        public string Key { get; } = key;

        public int Value { get; set; } = value;
    }

    private static void Sync(ObservableCollection<Row> shown, params Row[] wanted) =>
        ListMerge.Sync(shown, wanted, row => row.Key, (current, next) => current.Value = next.Value);

    [Fact]
    public void Sync_KeepsTheRowsThatStay_AsTheSameObjects_MovesThemAndUpdatesThem()
    {
        var a = new Row("a");
        var b = new Row("b");
        var c = new Row("c");
        var shown = new ObservableCollection<Row> { a, b, c };

        Sync(shown, new Row("c", 3), new Row("a", 1), new Row("d", 4));

        Assert.Equal(["c", "a", "d"], shown.Select(row => row.Key));
        Assert.Same(c, shown[0]);
        Assert.Same(a, shown[1]);
        Assert.Equal([3, 1, 4], shown.Select(row => row.Value));
    }

    [Fact]
    public void Sync_WithNothingWanted_EmptiesTheList_AndFromNothingFillsIt()
    {
        var shown = new ObservableCollection<Row> { new("a"), new("b") };

        Sync(shown);
        Assert.Empty(shown);

        Sync(shown, new Row("x"), new Row("y"));
        Assert.Equal(["x", "y"], shown.Select(row => row.Key));
    }

    [Fact]
    public void Sync_OfThousandsOfRows_NarrowedAndCleared_ReadsEachKeyAFewTimesOnly()
    {
        const int all = 20000;
        const int mostReads = 8 * all;
        var rows = Enumerable.Range(0, all).Select(number => new Row("song" + number)).ToArray();
        var narrowed = rows.Where((_, number) => number % 4 == 0).ToArray();
        var shown = new RowCollection<Row>();
        int reads = 0;
        string KeyOf(Row row) => ++reads <= mostReads ? row.Key : throw new InvalidOperationException("The merge reads far too many keys.");
        void Merge(Row[] wanted) => ListMerge.Sync(shown, wanted, KeyOf, (current, next) => { });

        Merge(rows);
        reads = 0;
        Merge(narrowed);
        Assert.True(narrowed.SequenceEqual(shown));
        reads = 0;
        Merge(rows);

        Assert.True(rows.SequenceEqual(shown));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(50)]
    public void Sync_KeepsTheSameRowObjectsInTheWantedOrder_WhateverChanges(int step)
    {
        var rows = Enumerable.Range(0, 1000).Select(number => new Row("song" + number)).ToArray();
        var shown = new RowCollection<Row>();
        ListMerge.Sync(shown, rows, row => row.Key, (current, next) => { });
        var wanted = rows.Where((_, number) => number % step != 0).Reverse().Select(row => new Row(row.Key, 7)).ToArray();

        ListMerge.Sync(shown, wanted, row => row.Key, (current, next) => current.Value = next.Value);

        Assert.Equal(wanted.Select(row => row.Key), shown.Select(row => row.Key));
        Assert.All(shown, row => Assert.Same(rows.Single(original => original.Key == row.Key), row));
        Assert.All(shown, row => Assert.Equal(7, row.Value));
    }
}
