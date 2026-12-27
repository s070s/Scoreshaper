using GuitarProWizard.Core.Batch;
using GuitarProWizard.Tests.Editing;

namespace GuitarProWizard.Tests.Batch;

/// <summary>A watch batch changes only the rows of its own songs, and the table is as if it had been built from nothing.</summary>
public sealed class ResultRowMergeTests
{
    private sealed class Row : IResultRow
    {
        public required string File { get; init; }
        public bool IsSongRow { get; init; }
        public bool IsFailed { get; init; }
        public string Group { get; init; } = "";
        public string Part { get; init; } = "";
        public int PartNumber { get; init; }
        public string OriginalBars { get; init; } = "";
        public bool IsExpanded { get; set; }
    }

    private static List<Row> RowsOf(string song, int parts, bool isFailed = false)
    {
        List<Row> rows = [new Row { File = song, IsSongRow = true, IsFailed = isFailed }];
        rows.AddRange(Enumerable.Range(1, parts).Select(number => new Row { File = song, Part = $"{number}", PartNumber = number }));
        return rows;
    }

    /// <summary>The order of a table built from nothing: failed songs first, then by path.</summary>
    private static IEnumerable<string> FullRebuild(IEnumerable<List<Row>> songs) =>
        songs.OrderBy(rows => rows[0].IsFailed ? 0 : 1).ThenBy(rows => rows[0].File, StringComparer.OrdinalIgnoreCase)
            .SelectMany(rows => rows).Select(Text);

    private static string Text(Row row) => $"{row.File}|{row.Part}|{row.IsFailed}";

    private static List<Row> Batch(params List<Row>[] songs) =>
        songs.OrderBy(rows => rows[0].IsFailed ? 0 : 1).ThenBy(rows => rows[0].File, StringComparer.OrdinalIgnoreCase)
            .SelectMany(rows => rows).ToList();

    [Fact]
    public void ThreeBatches_HoldTheSameRowsAsAFullRebuild_AndUntouchedRowsStayTheSameObjects()
    {
        var table = new List<Row>();
        var latest = new Dictionary<string, List<Row>>();
        List<Row>[][] batches =
        [
            [RowsOf("b.gp", 2), RowsOf("d.gp", 1), RowsOf("z.gp", 0, isFailed: true)],
            [RowsOf("a.gp", 1), RowsOf("e.gp", 2), RowsOf("c.gp", 0, isFailed: true)],
            [RowsOf("d.gp", 3), RowsOf("z.gp", 1)],
        ];
        List<Row> untouched = [];

        foreach (List<Row>[] songs in batches)
        {
            untouched = table.Where(row => songs.All(rows => rows[0].File != row.File)).ToList();
            ResultRowMerge.Replace(table, Batch(songs), chosen: null);
            foreach (List<Row> rows in songs)
            {
                latest[rows[0].File] = rows;
            }
        }

        Assert.Equal(FullRebuild(latest.Values), table.Select(Text));
        Assert.NotEmpty(untouched);
        Assert.All(untouched, row => Assert.Contains(table, other => ReferenceEquals(other, row)));
    }

    [Fact]
    public void AnOpenSong_StaysOpen_AndAChosenPartIsChosenAgain()
    {
        List<Row> table = Batch(RowsOf("a.gp", 2), RowsOf("b.gp", 1));
        table[0].IsExpanded = true;
        List<Row> newRows = RowsOf("a.gp", 3);

        Row? chosen = ResultRowMerge.Replace(table, newRows, table[2]);

        Assert.Same(newRows[2], chosen);
        Assert.True(newRows[0].IsExpanded);
    }

    [Fact]
    public void AChosenPartThatIsGone_ChoosesNothing()
    {
        List<Row> table = Batch(RowsOf("a.gp", 2));
        List<Row> newRows = RowsOf("a.gp", 1);

        Row? chosen = ResultRowMerge.Replace(table, newRows, table[2]);

        Assert.Null(chosen);
    }

    [Fact]
    public void AChosenRowOfAnotherSong_StaysChosen()
    {
        List<Row> table = Batch(RowsOf("a.gp", 1), RowsOf("b.gp", 1));
        Row kept = table[3];

        Assert.Same(kept, ResultRowMerge.Replace(table, RowsOf("a.gp", 1), kept));
    }

    [Fact]
    public void AWholeRun_KeepsOpenSongsOpen_AndAChosenPartChosen()
    {
        List<Row> old = Batch(RowsOf("a.gp", 2), RowsOf("f.gp", 1, isFailed: true));
        old[0].IsExpanded = false;
        old[2].IsExpanded = true;
        var memory = RowMemory.Note(old, old[4]);
        List<Row> newRows = Batch(RowsOf("a.gp", 2), RowsOf("f.gp", 1, isFailed: true));

        Row? chosen = memory.GiveTo(newRows);

        Assert.Same(newRows[4], chosen);
        Assert.False(newRows[0].IsExpanded);
        Assert.True(newRows[2].IsExpanded);
        Assert.Equal("f.gp", newRows[0].File);
    }

    [Fact]
    public void AFailedSongClosedByHand_StaysClosed_AndAGoneSongChoosesNothing()
    {
        List<Row> old = RowsOf("f.gp", 1, isFailed: true);
        var memory = RowMemory.Note(old, old[1]);
        List<Row> newRows = RowsOf("f.gp", 1, isFailed: true);
        newRows[0].IsExpanded = true;

        memory.GiveTo(newRows);

        Assert.False(newRows[0].IsExpanded);
        Assert.Null(memory.GiveTo(RowsOf("g.gp", 1)));
    }

    [Fact]
    public void TwoLeftOutParts_AreNotMixedUp()
    {
        static List<Row> Song() =>
        [
            new Row { File = "a.gp", IsSongRow = true },
            new Row { File = "a.gp", OriginalBars = "1-4" },
            new Row { File = "a.gp", OriginalBars = "5-8" },
        ];
        var memory = RowMemory.Note(Song(), Song()[2]);
        List<Row> newRows = Song();

        Assert.Same(newRows[2], memory.GiveTo(newRows));
    }

    [Fact]
    public void TheRunningCount_IsTheCountOfAllRows()
    {
        ResultLine Song(string name, bool isFailed = false) => new(name, "", true, isFailed, false);
        ResultLine[] before = [Song("a"), Song("b", isFailed: true), Song("c")];
        ResultLine[] after = [before[0], before[2], Song("b"), Song("d", isFailed: true)];

        ResultChipCounts counts = ResultFilter.CountAfter(ResultFilter.Count(before), [before[1]], [after[2], after[3]]);

        Assert.Equal(ResultFilter.Count(after), counts);
    }

    [Fact]
    public void AWholeRun_CarriesTheChoiceOver()
    {
        string run = AppSource.File("ViewModels", "MainViewModel.Run.cs");

        Assert.Contains("ShowNewRows(", AppSource.Method(run, "private void ShowResult("));
        Assert.Contains("RowMemory.Note(Results, chosen, memoryBeforeRun)", AppSource.Method(run, "private void ShowNewRows("));
        Assert.Contains("PlayingRow = newChoice;", AppSource.Method(run, "private void ChooseAgain("));
        Assert.Contains("ResultFilter.CountAfter(", AppSource.Method(run, "private void ReplaceRows("));
    }

    [Fact]
    public void AWatchBatch_KeepsTheTable_AndMergesOnlyItsOwnSongs()
    {
        string run = AppSource.File("ViewModels", "MainViewModel.Run.cs");

        Assert.Contains("if (!isWatchBatch)\n        {\n            Results = [];", AppSource.Method(run, "private void PrepareForRun("));
        Assert.Contains("ResultRowMerge.Replace(Results, newRows, chosen)", AppSource.Method(run, "private void ReplaceRows("));
        Assert.Contains("isWatchBatch ? batchFiles : result.Files", run);
        Assert.Contains("isWatchBatch ? [] : rows", run);
    }
}
