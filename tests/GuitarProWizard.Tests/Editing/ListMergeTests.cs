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
        ListMerge.Sync(shown, wanted, (current, next) => current.Key == next.Key, (current, next) => current.Value = next.Value);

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
}
