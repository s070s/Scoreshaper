using System.Diagnostics;
using GuitarProWizard.Core.Editing;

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

        return 0;
    }
}
