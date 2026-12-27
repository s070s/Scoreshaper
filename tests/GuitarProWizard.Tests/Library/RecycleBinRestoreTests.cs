using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Library;

namespace GuitarProWizard.Tests.Library;

public sealed class RecycleBinRestoreTests
{
    /// <summary>The moment of the move, in world time.</summary>
    private static readonly DateTime Noon = new(2026, 12, 7, 12, 0, 0, DateTimeKind.Utc);
    private const string Song = @"C:\Out\Song\Song - 01.gp";

    /// <summary>The files that exist "on disk" in these tests; a fake item adds its file when it is restored.</summary>
    private readonly HashSet<string> disk = new(StringComparer.OrdinalIgnoreCase);

    private FakeItem Item(string path, DateTime deletedAt, string problem = "", bool silentlyDoesNothing = false) =>
        new(path, deletedAt, problem, disk, silentlyDoesNothing);

    private static TimeZoneInfo Zone(int hoursAhead) =>
        TimeZoneInfo.CreateCustomTimeZone($"test {hoursAhead}", TimeSpan.FromHours(hoursAhead), "test zone", "test zone");

    /// <summary>A file moved in one quick call.</summary>
    private static MovedFile Moved(string path, DateTime movedAt) => new(path, movedAt, movedAt);

    private RestoreResult Run(MovedFile[] moved, params FakeItem[] items) => RunIn(2, moved, items);

    private RestoreResult RunIn(int hoursAhead, MovedFile[] moved, params FakeItem[] items) =>
        RecycleBinRestore.Restore(moved, items, disk.Contains, Zone(hoursAhead));

    [Fact]
    public void Restore_PutsEachFileBack_MatchedByItsPath()
    {
        string other = @"C:\Out\Song\Song - 01.mid";
        var first = Item(Song, Noon);
        var second = Item(other, Noon);

        var result = Run([Moved(Song, Noon), Moved(other, Noon)], second, first);

        Assert.Equal(2, result.Restored);
        Assert.Empty(result.NotRestored);
        Assert.True(first.WasRestored);
        Assert.True(second.WasRestored);
    }

    [Fact]
    public void Restore_SameNameDeletedTwice_TheNewerMoveGetsTheNewerItem()
    {
        var older = Item(Song, Noon.AddHours(-3));
        var newer = Item(Song, Noon);

        var result = Run([Moved(Song, Noon.AddSeconds(4))], older, newer);

        Assert.Equal(1, result.Restored);
        Assert.True(newer.WasRestored);
        Assert.False(older.WasRestored);
    }

    [Fact]
    public void Restore_SameNameDeletedTwice_TheOlderMoveGetsTheOlderItem()
    {
        var older = Item(Song, Noon.AddHours(-3));
        var newer = Item(Song, Noon);

        // The newer bin item is too far away in time to be taken for the older move.
        var result = Run([Moved(Song, Noon.AddHours(-3).AddSeconds(2))], newer, older);

        Assert.Equal(1, result.Restored);
        Assert.True(older.WasRestored);
        Assert.False(newer.WasRestored);
    }

    [Fact]
    public void Restore_ItemOutsideTheTolerance_IsNotTaken()
    {
        var tooOld = Item(Song, Noon.AddHours(-1));

        var result = Run([Moved(Song, Noon)], tooOld);

        Assert.Equal(0, result.Restored);
        Assert.False(tooOld.WasRestored);
        Assert.Contains("no longer in the Recycle Bin", result.NotRestored.Single().Reason);
    }

    [Fact]
    public void Restore_FileMissingFromTheBin_IsNamedAndTheOthersStillComeBack()
    {
        string gone = @"C:\Out\Song\Song - 02.gp";
        var present = Item(Song, Noon);

        var result = Run([Moved(gone, Noon), Moved(Song, Noon)], present);

        Assert.Equal(1, result.Restored);
        Assert.Equal(gone, result.NotRestored.Single().File);
        Assert.True(present.WasRestored);
    }

    [Fact]
    public void Restore_NameTakenAgain_IsNotOverwrittenAndNotRestored()
    {
        disk.Add(Song);
        var item = Item(Song, Noon);

        var result = Run([Moved(Song, Noon)], item);

        Assert.Equal(0, result.Restored);
        Assert.False(item.WasRestored);
        Assert.Contains("not replaced", result.NotRestored.Single().Reason);
    }

    [Fact]
    public void Restore_ShellFails_NamesTheFileWithTheReason()
    {
        var item = Item(Song, Noon, "Access is denied.");

        var result = Run([Moved(Song, Noon)], item);

        Assert.Equal(0, result.Restored);
        Assert.Equal("Access is denied.", result.NotRestored.Single().Reason);
    }

    [Fact]
    public void Restore_ShellSaysDoneButTheFileIsNotThere_CountsAsNotRestored()
    {
        var item = Item(Song, Noon, silentlyDoesNothing: true);

        var result = Run([Moved(Song, Noon)], item);

        Assert.Equal(0, result.Restored);
        Assert.Equal("Windows did not put it back.", result.NotRestored.Single().Reason);
    }

    [Fact]
    public void Restore_PathsCompareWithoutCase()
    {
        var item = Item(Song.ToUpperInvariant(), Noon);

        var result = Run([Moved(Song, Noon)], item);

        Assert.Equal(1, result.Restored);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(-5)]
    public void Restore_ABinTimeInWorldTimeOrInLocalTime_BothComeBack(int hoursAhead)
    {
        string other = @"C:\Out\Song\Song - 01.mid";
        var worldTime = Item(Song, Noon);
        var localTime = Item(other, Noon.AddHours(hoursAhead));

        var result = RunIn(hoursAhead, [Moved(Song, Noon), Moved(other, Noon)], worldTime, localTime);

        Assert.Equal(2, result.Restored);
        Assert.Empty(result.NotRestored);
    }

    [Theory]
    [InlineData(2, true)]
    [InlineData(2, false)]
    [InlineData(-5, true)]
    [InlineData(-5, false)]
    public void Restore_AnOlderItemJustAsMuchOlderAsTheZoneDiffers_IsNotTaken(int hoursAhead, bool isBinInWorldTime)
    {
        DateTime rightTime = isBinInWorldTime ? Noon : Noon.AddHours(hoursAhead);
        var older = Item(Song, rightTime.AddHours(-Math.Abs(hoursAhead)));
        var right = Item(Song, rightTime);

        var result = RunIn(hoursAhead, [Moved(Song, Noon)], older, right);

        Assert.Equal(1, result.Restored);
        Assert.True(right.WasRestored);
        Assert.False(older.WasRestored);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(-5)]
    public void Restore_AnItemOutsideTheToleranceInBothClocks_IsNotTaken(int hoursAhead)
    {
        var betweenTheClocks = Item(Song, Noon.AddMinutes(30));
        var justTooOld = Item(Song, Noon.AddHours(hoursAhead).AddMinutes(-2));

        var result = RunIn(hoursAhead, [Moved(Song, Noon)], betweenTheClocks, justTooOld);

        Assert.Equal(0, result.Restored);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void Restore_AGroupWhoseCallTookThreeMinutes_ComesBackWhole(int binHoursAhead)
    {
        string[] songs = [Song, @"C:\Out\Song\Song - 02.gp", @"C:\Out\Song\Song - 03.gp"];
        var fromAnHourBefore = Item(Song, Noon.AddHours(binHoursAhead - 1));
        FakeItem[] items =
        [
            fromAnHourBefore,
            Item(songs[0], Noon.AddHours(binHoursAhead)),
            Item(songs[1], Noon.AddHours(binHoursAhead).AddSeconds(90)),
            Item(songs[2], Noon.AddHours(binHoursAhead).AddMinutes(3)),
        ];

        var result = RunIn(2, [.. songs.Select(path => new MovedFile(path, Noon, Noon.AddMinutes(3)))], items);

        Assert.Equal(3, result.Restored);
        Assert.False(fromAnHourBefore.WasRestored);
    }

    private sealed class FakeItem(string originalPath, DateTime deletedAt, string problem, HashSet<string> disk, bool silentlyDoesNothing) : IRecycleBinItem
    {
        public string OriginalPath { get; } = originalPath;
        public DateTime DeletedAt { get; } = deletedAt;
        public bool WasRestored { get; private set; }

        public string Restore()
        {
            if (problem.Length > 0)
            {
                return problem;
            }

            WasRestored = true;
            if (!silentlyDoesNothing)
            {
                disk.Add(OriginalPath);
            }

            return "";
        }
    }

    private sealed class Reports(Action<int> report) : IProgress<int>
    {
        public void Report(int value) => report(value);
    }

    [Fact]
    public void Restore_ReportsEachFile_AlsoOneThatCannotComeBack()
    {
        var reports = new List<int>();
        var item = Item(Song, Noon);

        RecycleBinRestore.Restore([Moved(Song, Noon), Moved(@"C:\Out\gone.gp", Noon)], [item], disk.Contains, Zone(2), new Reports(reports.Add));

        Assert.Equal([1, 2], reports);
    }

    [Fact]
    public void Restore_Stopped_LeavesTheRestInTheBin()
    {
        string other = @"C:\Out\Song\Song - 01.mid";
        var first = Item(Song, Noon);
        var second = Item(other, Noon);
        using var stop = new CancellationTokenSource();

        var result = RecycleBinRestore.Restore([Moved(Song, Noon), Moved(other, Noon)], [first, second], disk.Contains, Zone(2), new Reports(_ => stop.Cancel()), stop: stop.Token);

        Assert.True(result.WasStopped);
        Assert.Equal(1, result.Restored);
        Assert.Empty(result.NotRestored);
        Assert.False(second.WasRestored);
    }

    [Fact]
    public void Restore_AnItemThatThrows_IsNamed_AndTheOthersStillComeBack()
    {
        string other = @"C:\Out\Song\Song - 01.mid";
        var fine = Item(other, Noon);

        var result = RecycleBinRestore.Restore([Moved(Song, Noon), Moved(other, Noon)], [new ThrowingItem(Song, Noon), fine], disk.Contains, Zone(2));

        Assert.Equal(1, result.Restored);
        Assert.True(fine.WasRestored);
        Assert.Equal(Song, result.NotRestored.Single().File);
    }

    [Theory]
    [InlineData(false, "The drive is not connected. The file is still in the Recycle Bin of that drive.")]
    [InlineData(true, "It is no longer in the Recycle Bin (it may have been emptied).")]
    public void Restore_AFileWithNoItem_SaysWhetherItsDriveIsThere(bool isDriveThere, string reason)
    {
        var result = RecycleBinRestore.Restore([Moved(Song, Noon)], [], disk.Contains, Zone(2), driveExists: _ => isDriveThere);

        Assert.Equal(reason, result.NotRestored.Single().Reason);
    }

    private sealed class ThrowingItem(string originalPath, DateTime deletedAt) : IRecycleBinItem
    {
        public string OriginalPath { get; } = originalPath;
        public DateTime DeletedAt { get; } = deletedAt;

        public string Restore() => throw new UnauthorizedAccessException("refused");
    }
}
