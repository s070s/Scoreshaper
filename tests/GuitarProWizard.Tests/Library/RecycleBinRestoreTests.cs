using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Library;

namespace GuitarProWizard.Tests.Library;

public sealed class RecycleBinRestoreTests
{
    private static readonly DateTime Noon = new(2026, 12, 7, 12, 0, 0);
    private const string Song = @"C:\Out\Song\Song - 01.gp";

    /// <summary>The files that exist "on disk" in these tests; a fake item adds its file when it is restored.</summary>
    private readonly HashSet<string> disk = new(StringComparer.OrdinalIgnoreCase);

    private FakeItem Item(string path, DateTime deletedAt, string problem = "", bool silentlyDoesNothing = false) =>
        new(path, deletedAt, problem, disk, silentlyDoesNothing);

    private RestoreResult Run(MovedFile[] moved, params FakeItem[] items) =>
        RecycleBinRestore.Restore(moved, items, disk.Contains);

    [Fact]
    public void Restore_PutsEachFileBack_MatchedByItsPath()
    {
        string other = @"C:\Out\Song\Song - 01.mid";
        var first = Item(Song, Noon);
        var second = Item(other, Noon);

        var result = Run([new MovedFile(Song, Noon), new MovedFile(other, Noon)], second, first);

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

        var result = Run([new MovedFile(Song, Noon.AddSeconds(4))], older, newer);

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
        var result = Run([new MovedFile(Song, Noon.AddHours(-3).AddSeconds(2))], newer, older);

        Assert.Equal(1, result.Restored);
        Assert.True(older.WasRestored);
        Assert.False(newer.WasRestored);
    }

    [Fact]
    public void Restore_ItemOutsideTheTolerance_IsNotTaken()
    {
        var tooOld = Item(Song, Noon.AddHours(-1));

        var result = Run([new MovedFile(Song, Noon)], tooOld);

        Assert.Equal(0, result.Restored);
        Assert.False(tooOld.WasRestored);
        Assert.Contains("no longer in the Recycle Bin", result.NotRestored.Single().Reason);
    }

    [Fact]
    public void Restore_FileMissingFromTheBin_IsNamedAndTheOthersStillComeBack()
    {
        string gone = @"C:\Out\Song\Song - 02.gp";
        var present = Item(Song, Noon);

        var result = Run([new MovedFile(gone, Noon), new MovedFile(Song, Noon)], present);

        Assert.Equal(1, result.Restored);
        Assert.Equal(gone, result.NotRestored.Single().File);
        Assert.True(present.WasRestored);
    }

    [Fact]
    public void Restore_NameTakenAgain_IsNotOverwrittenAndNotRestored()
    {
        disk.Add(Song);
        var item = Item(Song, Noon);

        var result = Run([new MovedFile(Song, Noon)], item);

        Assert.Equal(0, result.Restored);
        Assert.False(item.WasRestored);
        Assert.Contains("not replaced", result.NotRestored.Single().Reason);
    }

    [Fact]
    public void Restore_ShellFails_NamesTheFileWithTheReason()
    {
        var item = Item(Song, Noon, "Access is denied.");

        var result = Run([new MovedFile(Song, Noon)], item);

        Assert.Equal(0, result.Restored);
        Assert.Equal("Access is denied.", result.NotRestored.Single().Reason);
    }

    [Fact]
    public void Restore_ShellSaysDoneButTheFileIsNotThere_CountsAsNotRestored()
    {
        var item = Item(Song, Noon, silentlyDoesNothing: true);

        var result = Run([new MovedFile(Song, Noon)], item);

        Assert.Equal(0, result.Restored);
        Assert.Equal("Windows did not put it back.", result.NotRestored.Single().Reason);
    }

    [Fact]
    public void Restore_PathsCompareWithoutCase()
    {
        var item = Item(Song.ToUpperInvariant(), Noon);

        var result = Run([new MovedFile(Song, Noon)], item);

        Assert.Equal(1, result.Restored);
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
}
