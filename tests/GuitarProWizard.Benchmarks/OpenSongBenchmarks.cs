using System.Text;
using AlphaTab.Model;
using BenchmarkDotNet.Attributes;
using GuitarProWizard.Core.Loading;

namespace GuitarProWizard.Benchmarks;

/// <summary>Opens a generated Guitar Pro song from disk, the way the app and the command line tool open a song.</summary>
[MemoryDiagnoser]
public class OpenSongBenchmarks
{
    private const int BarCount = 200;

    // One bar of eighth notes on the low strings: fret.string pairs in alphaTex.
    private const string OneBar = ":8 0.6 2.6 3.5 0.4 2.4 3.3 0.2 2.2";

    private string songPath = "";

    [GlobalSetup]
    public void WriteSong()
    {
        var alphaTex = new StringBuilder("\\title \"Benchmark\" . \\track \"Guitar\" ");
        alphaTex.AppendJoin(" | ", Enumerable.Repeat(OneBar, BarCount));
        Score score = ScoreReader.ImportAlphaTex(alphaTex.ToString());
        songPath = Path.Combine(Path.GetTempPath(), $"ScoreShaper-benchmark-{BarCount}-bars.gp");
        File.WriteAllBytes(songPath, AlphaTabBytes.ExportGuitarPro(score));
    }

    [GlobalCleanup]
    public void DeleteSong() => File.Delete(songPath);

    [Benchmark]
    public Score OpenSong() => ScoreReader.LoadFile(songPath);
}
