using System.Diagnostics;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;

namespace GuitarProWizard.Benchmarks;

/// <summary>
/// The "open-probe" command: opens one song several times through <see cref="EditorSongs.Open"/> and prints the time of each open and the
/// process's peak working set, so one open fix can be measured before and after (set DOTNET_gcServer=1 and DOTNET_GCConserveMemory=7 for the App's GC).
/// </summary>
public static class OpenProbe
{
    public const string CommandName = "open-probe";
    public const int DefaultOpenCount = 4;
    private const double BytesPerMegabyte = 1024 * 1024;

    public static int Run(string path, int opens)
    {
        string folder = Path.GetDirectoryName(Path.GetFullPath(path)) ?? "";
        for (int index = 1; index <= opens; index++)
        {
            var watch = Stopwatch.StartNew();
            var result = EditorSongs.Open(path, folder, "");
            watch.Stop();
            if (result.Song is null)
            {
                Console.WriteLine($"open {index}: FAILED {result.Message}");
                return 1;
            }

            var process = Process.GetCurrentProcess();
            Console.WriteLine($"open {index}: {watch.Elapsed.TotalMilliseconds:0} ms, working set now {process.WorkingSet64 / BytesPerMegabyte:0} MB, peak {process.PeakWorkingSet64 / BytesPerMegabyte:0} MB, "
                + $"GCs {GC.CollectionCount(0)}/{GC.CollectionCount(1)}/{GC.CollectionCount(2)}, GC pause {GC.GetTotalPauseDuration().TotalMilliseconds:0} ms, {result.Song.Score.Tracks.Count} tracks, {result.Song.Score.MasterBars.Count} bars");
        }

        PrintStages(path);
        return 0;
    }

    /// <summary>The parts of one open timed on their own (a separate pass, so it is not part of the numbers above).</summary>
    public static void PrintStages(string path)
    {
        var watch = Stopwatch.StartNew();
        byte[] bytes = ScoreReader.ReadSongFile(path);
        double readMilliseconds = watch.Elapsed.TotalMilliseconds;
        watch.Restart();
        NestingGuard.Check(bytes);
        double guardMilliseconds = watch.Elapsed.TotalMilliseconds;
        watch.Restart();
        ScoreReader.Load(bytes);
        Console.WriteLine($"stages: read file {readMilliseconds:0} ms, nesting check {guardMilliseconds:0} ms, ScoreReader.Load {watch.Elapsed.TotalMilliseconds:0} ms");
    }
}
