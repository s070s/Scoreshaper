using System.Diagnostics;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using Xunit.Abstractions;

namespace GuitarProWizard.Tests.Budgets;

/// <summary>
/// Opening a song in Core (<see cref="EditorSongs.Open"/>) and the memory it keeps.
/// - The owner budget "the 1000-bar song opens within 1 s" is NOT met (1.3-1.6 s, the alphaTab parse is the floor). <see cref="OpenCeilingMilliseconds"/> is a
///   regression guard, not the budget: it fails when an open becomes much slower than it is now.
/// - Budget: opening and closing 50 songs grows the memory by less than 10 % (measured -8 %, 6.5 % in the baseline). The test judges the live managed heap after
///   a full collection (steady, so a leak shows and a Windows page return does not), and the working set only against a looser limit (it moves by about 8 points between runs).
/// - Regression guard (the owner's 500 MB line): the process holds under <see cref="BigSongCeilingMegabytes"/> of working set with the 1000-bar song open and
///   a full collection done (about 330 MB in the app, about 260 MB in this test process).
/// </summary>
[Collection(BudgetCollection.Name)]
[Trait("Category", "Budget")]
public sealed class OpenAndMemoryBudgetTests(ITestOutputHelper output)
{
    private const double OpenCeilingMilliseconds = 2500;
    private const double BigSongCeilingMegabytes = 500;
    private const double GrowthBudgetPercent = 10;
    private const double WorkingSetLimitPercent = 25;
    private const int OpenRuns = 5;
    private const int SongCount = 50;
    private const int FirstReadAfter = 10;
    private const int MemoryBars = 150;
    private const int MemoryShapes = 5;
    private const int MemoryViewWidth = 1100;
    private const int MemoryViewHeight = 700;

    private static string WriteThousandBarSong(string folder)
    {
        string path = Path.Combine(folder, BudgetSupport.ThousandBarName + ".gp");
        File.WriteAllBytes(path, GuitarProWriter.ToBytes(BudgetSupport.ThousandBarScore()));
        return path;
    }

    [BudgetFact]
    public void OpeningTheThousandBarSong_StaysUnderTheRegressionGuardCeiling()
    {
        BudgetSupport.UseNormalPriority();
        using var folder = new TempFolder("budget-open");
        string path = WriteThousandBarSong(folder.Path);
        var times = new List<double>();
        for (int run = -BudgetSupport.WarmUps / 2; run < OpenRuns; run++)
        {
            EditorSongResult? result = null;
            double milliseconds = BudgetSupport.Milliseconds(() => result = EditorSongs.Open(path, folder.Path, ""));
            Assert.True(result?.Song is not null, result?.Message);
            if (run >= 0)
            {
                times.Add(milliseconds);
            }
        }

        output.WriteLine(BudgetSupport.Line("Open the 1000-bar song (budget 1000 ms is not met; ceiling is a regression guard)", times));
        double p95 = BudgetSupport.P95Of(times);
        Assert.True(p95 < OpenCeilingMilliseconds, $"Open p95 {p95:0} ms is over the regression guard of {OpenCeilingMilliseconds:0} ms.");
    }

    [BudgetFact]
    public void TheThousandBarSong_KeepsUnderTheCeilingOfWorkingSetAfterTheLoad()
    {
        BudgetSupport.UseNormalPriority();
        using var folder = new TempFolder("budget-big");
        string path = WriteThousandBarSong(folder.Path);
        var result = EditorSongs.Open(path, folder.Path, "");
        Assert.True(result.Song is not null, result.Message);
        using var screen = new EditorScreen(result.Song);
        double after = SettledWorkingSetMegabytes();
        output.WriteLine($"1000-bar song open: working set {after:0} MB after the load and a full collection (guard {BigSongCeilingMegabytes:0} MB)");
        Assert.True(after < BigSongCeilingMegabytes, $"The process holds {after:0} MB with the song open, over the guard of {BigSongCeilingMegabytes:0} MB.");
    }

    [BudgetFact]
    public void OpeningAndClosing50Songs_GrowsTheMemoryByUnder10Percent()
    {
        BudgetSupport.UseNormalPriority();
        using var folder = new TempFolder("budget-fifty");
        var paths = Enumerable.Range(0, SongCount).Select(index => WriteSong(folder.Path, index)).ToList();
        double workingSetTen = 0;
        double heapTen = 0;
        for (int index = 0; index < paths.Count; index++)
        {
            OpenAndClose(paths[index], folder.Path);
            if (index + 1 == FirstReadAfter)
            {
                workingSetTen = SettledWorkingSetMegabytes();
                heapTen = SettledHeapMegabytes();
            }
        }

        double workingSetFifty = SettledWorkingSetMegabytes();
        double heapFifty = SettledHeapMegabytes();
        double heapGrowth = (heapFifty - heapTen) / heapTen * 100;
        double workingSetGrowth = (workingSetFifty - workingSetTen) / workingSetTen * 100;
        output.WriteLine($"50 songs opened and closed: live heap {heapTen:0.0} MB after 10, {heapFifty:0.0} MB after 50, growth {heapGrowth:0.0} % (budget {GrowthBudgetPercent:0} %); "
            + $"working set {workingSetTen:0} MB after 10, {workingSetFifty:0} MB after 50, growth {workingSetGrowth:0.0} % (limit {WorkingSetLimitPercent:0} %)");
        Assert.True(heapGrowth < GrowthBudgetPercent, $"The live memory grew {heapGrowth:0.0} % from the 10th to the 50th song (budget {GrowthBudgetPercent:0} %).");
        Assert.True(workingSetGrowth < WorkingSetLimitPercent, $"The working set grew {workingSetGrowth:0.0} % from the 10th to the 50th song (limit {WorkingSetLimitPercent:0} %).");
    }

    /// <summary>The Editor's path for a song: open it, show its first window, close it.</summary>
    private static void OpenAndClose(string path, string folder)
    {
        var result = EditorSongs.Open(path, folder, "");
        Assert.True(result.Song is not null, result.Message);
        using var screen = new EditorScreen(result.Song);
        screen.SetViewport(MemoryViewWidth, MemoryViewHeight, 1);
        screen.Draw().Dispose();
    }

    /// <summary>Songs of the same size and different notes, so a growth is not just a bigger song.</summary>
    private static string WriteSong(string folder, int index)
    {
        int shape = index % MemoryShapes;
        string bar = $":8 {shape}.6 {shape + 2}.6 {shape + 3}.5 {shape}.4 {shape + 2}.4 {shape + 3}.3 {shape}.2 {shape + 2}.2";
        string alphaTex = $"\\title \"Memory {index}\" . \\track \"Guitar\" " + string.Join(" | ", Enumerable.Repeat(bar, MemoryBars));
        string path = Path.Combine(folder, $"memory-{index:00}.gp");
        File.WriteAllBytes(path, GuitarProWriter.ToBytes(ScoreReader.ImportAlphaTex(alphaTex)));
        return path;
    }

    /// <summary>The live managed memory after a full collection, in megabytes: it does not move with when Windows takes pages back.</summary>
    private static double SettledHeapMegabytes() => GC.GetTotalMemory(true) / BudgetSupport.BytesPerMegabyte;

    /// <summary>The process's working set after a full, compacting collection, in megabytes.</summary>
    private static double SettledWorkingSetMegabytes()
    {
        for (int round = 0; round < 2; round++)
        {
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
            GC.WaitForPendingFinalizers();
        }

        using var self = Process.GetCurrentProcess();
        return self.WorkingSet64 / BudgetSupport.BytesPerMegabyte;
    }
}
