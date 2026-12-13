using System.Diagnostics;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Benchmarks;

/// <summary>
/// The "baseline" command (SS-PERF-BASELINE): measures the Core-side performance scenarios against the owner's budgets and writes baseline.md and
/// baseline.json. Stopwatch timing with a warm-up, not BenchmarkDotNet, so a run takes minutes. The songs it reads are never written.
/// </summary>
public static class BaselineCommand
{
    private const string StressFolderParts = "claude/ss-corpus";
    private const string LibraryFolderName = "Metal";
    private const string ScratchFolderName = "ScoreShaper-benchmarks";

    public static string DefaultStressFolder => Path.Combine(Path.GetTempPath(), StressFolderParts);

    public static string DefaultLibraryFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), LibraryFolderName);

    /// <summary>The perf log's file writes would be inside the timings, and tool runs must never touch the real settings of the app: both go to a scratch folder.</summary>
    public static void UseScratchSettings(string scratchFolder)
    {
        PerfLog.Configure(false, scratchFolder);
        TrackRanges.Store = new TrackRangeStore(scratchFolder);
    }

    public static int Run(string outputFolder, string stressFolder, string libraryFolder)
    {
        string thousandBarSong = Path.Combine(stressFolder, BaselineScenarios.ThousandBarSong);
        if (!File.Exists(thousandBarSong))
        {
            Console.Error.WriteLine($"The stress songs are not in {stressFolder} (missing {BaselineScenarios.ThousandBarSong}). Write them first with: corpus <empty temp folder>");
            return 1;
        }

        string scratch = Path.Combine(Path.GetTempPath(), ScratchFolderName, "baseline-settings");
        UseScratchSettings(scratch);

        var machine = BaselineMachine.Read();
        Console.WriteLine(machine.Line);
        var clock = Stopwatch.StartNew();
        string startedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);

        var rows = new List<BaselineRow>();
        Console.WriteLine("1. Open songs");
        rows.AddRange(BaselineScenarios.Open(stressFolder, libraryFolder));
        Console.WriteLine("3. Piano roll");
        rows.AddRange(BaselineScenarios.PianoRoll());
        Console.WriteLine("4. Play to first note-on");
        rows.AddRange(BaselineScenarios.Play(thousandBarSong));
        Console.WriteLine("5. MIDI keyboard key to note-on");
        rows.Add(BaselineScenarios.MidiKey());
        // The tools run last: a tool that does not finish is left going in the background and must not slow the other scenarios.
        Console.WriteLine("2. Score tools on the 1000-bar song");
        var (toolSummary, toolDetail) = BaselineTools.Run(thousandBarSong, scratch);
        rows.AddRange(toolSummary);

        var report = new BaselineReport(machine, startedAt, Math.Round(clock.Elapsed.TotalSeconds), rows, toolDetail);
        report.Write(outputFolder);
        Console.WriteLine(report.ToMarkdown());
        Console.WriteLine($"Wrote {Path.Combine(outputFolder, BaselineReport.MarkdownName)} and {BaselineReport.JsonName} in {clock.Elapsed.TotalSeconds:0} s");
        return 0;
    }
}
