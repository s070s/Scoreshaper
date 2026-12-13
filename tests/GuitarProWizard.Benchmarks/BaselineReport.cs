using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;

namespace GuitarProWizard.Benchmarks;

/// <summary>One measured thing: how long it took, and how much memory it allocated on the calling thread.</summary>
public readonly record struct Measurement(double Milliseconds, double AllocatedMegabytes);

/// <summary>Times one piece of work with a stopwatch.</summary>
public static class Measure
{
    private const double BytesPerMegabyte = 1024 * 1024;

    public static Measurement Once(Action work)
    {
        long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        long started = Stopwatch.GetTimestamp();
        work();
        double milliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        double allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
        return new Measurement(milliseconds, allocated / BytesPerMegabyte);
    }

    /// <summary>The value at this fraction (0.95 = p95) of the samples, by the nearest-rank rule: the smallest sample that at least that fraction of the samples do not exceed.</summary>
    public static double Percentile(IReadOnlyList<double> samples, double fraction)
    {
        var sorted = samples.Order().ToList();
        int rank = (int)Math.Ceiling(fraction * sorted.Count);
        return sorted[Math.Clamp(rank - 1, 0, sorted.Count - 1)];
    }
}

/// <summary>One line of the baseline table. A row that was not measured has no numbers and says why in <see cref="Note"/>.</summary>
public sealed record BaselineRow(string Scenario, int Count, double? P50Milliseconds, double? P95Milliseconds, double? MaxMilliseconds,
    double? AllocatedMegabytes, double? BudgetMilliseconds, string Verdict, string Note)
{
    public const string Pass = "pass";
    public const string Miss = "miss";
    public const string NoBudget = "no budget";
    public const string Skipped = "skipped";
    public const string Failed = "failed";
    public const string NotMeasurable = "not measurable in Core";

    private const int Decimals = 4;
    private const double P50 = 0.5;
    private const double P95 = 0.95;

    /// <summary>
    /// A row from repeated runs. The budget is judged on p95 (every sample when <paramref name="judgeOnMax"/> is set, for a budget of "each"):
    /// at or under the budget is a pass.
    /// </summary>
    public static BaselineRow FromSamples(string scenario, IReadOnlyList<double> milliseconds, double? allocatedMegabytes, double? budgetMilliseconds,
        string note = "", bool judgeOnMax = false)
    {
        double p50 = Measure.Percentile(milliseconds, P50);
        double p95 = Measure.Percentile(milliseconds, P95);
        double max = milliseconds.Max();
        double judged = judgeOnMax ? max : p95;
        string verdict = budgetMilliseconds is not { } budget ? NoBudget : judged <= budget ? Pass : Miss;
        return new BaselineRow(scenario, milliseconds.Count, Rounded(p50), Rounded(p95), Rounded(max), Rounded(allocatedMegabytes), budgetMilliseconds, verdict, note);
    }

    /// <summary>A row for something that was not measured (skipped, failed, or not measurable in Core).</summary>
    public static BaselineRow NotMeasured(string scenario, string verdict, string note, double? budgetMilliseconds = null) =>
        new(scenario, 0, null, null, null, null, budgetMilliseconds, verdict, note);

    public static double? Rounded(double? value) => value is { } number ? Math.Round(number, Decimals) : null;
}

/// <summary>One score tool of scenario 2: ms to run it on the whole song, then to undo and redo it.</summary>
public sealed record BaselineToolRow(string ToolId, string Label, double? RunMilliseconds, double? UndoMilliseconds, double? RedoMilliseconds,
    double? AllocatedMegabytes, string Verdict, string Note);

/// <summary>The PC and process the numbers were measured on.</summary>
public sealed record BaselineMachine(string Cpu, int LogicalCores, double RamGigabytes, string Os, string Runtime, string Build, string ProcessPriority)
{
    private const double BytesPerGigabyte = 1024.0 * 1024 * 1024;
    private const string CpuKey = @"HARDWARE\DESCRIPTION\System\CentralProcessor\0";
    private const string CpuValue = "ProcessorNameString";

    public string Line =>
        $"Machine: {Cpu}, {LogicalCores} logical cores, {RamGigabytes:0.#} GB RAM, {Os}, {Runtime}, {Build} build, process priority {ProcessPriority}";

    public static BaselineMachine Read()
    {
        using var process = Process.GetCurrentProcess();
        double ramBytes = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
#if DEBUG
        const string build = "Debug";
#else
        const string build = "Release";
#endif
        return new BaselineMachine(CpuName(), Environment.ProcessorCount, Math.Round(ramBytes / BytesPerGigabyte, 1), RuntimeInformation.OSDescription,
            RuntimeInformation.FrameworkDescription, build, process.PriorityClass.ToString());
    }

    private static string CpuName()
    {
        if (OperatingSystem.IsWindows())
        {
            using var key = Registry.LocalMachine.OpenSubKey(CpuKey);
            if (key?.GetValue(CpuValue) is string name && name.Length > 0)
            {
                return name.Trim();
            }
        }

        return Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER") ?? "unknown CPU";
    }
}

/// <summary>Everything one baseline run measured; written as baseline.md and baseline.json.</summary>
public sealed record BaselineReport(BaselineMachine Machine, string StartedAt, double TotalSeconds, IReadOnlyList<BaselineRow> Rows, IReadOnlyList<BaselineToolRow> Tools)
{
    public const string MarkdownName = "baseline.md";
    public const string JsonName = "baseline.json";

    private const int LongestCell = 200;

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public void Write(string folder)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, MarkdownName), ToMarkdown(), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(folder, JsonName), JsonSerializer.Serialize(this, JsonOptions), new UTF8Encoding(false));
    }

    public string ToMarkdown()
    {
        var text = new StringBuilder();
        text.AppendLine("# ScoreShaper Core baseline").AppendLine();
        text.AppendLine(Machine.Line).AppendLine();
        text.AppendLine(CultureInfo.InvariantCulture, $"Started {StartedAt}, took {TotalSeconds:0} s. Times are in milliseconds; the budget is judged on p95 (on the slowest run for a budget of \"each\").").AppendLine();
        text.AppendLine("| Scenario | n | p50 ms | p95 ms | max ms | alloc MB/run | budget ms | result | note |");
        text.AppendLine("|---|---:|---:|---:|---:|---:|---:|---|---|");
        foreach (var row in Rows)
        {
            text.AppendLine(CultureInfo.InvariantCulture,
                $"| {Cell(row.Scenario)} | {row.Count} | {Ms(row.P50Milliseconds)} | {Ms(row.P95Milliseconds)} | {Ms(row.MaxMilliseconds)} | {Ms(row.AllocatedMegabytes)} | {Ms(row.BudgetMilliseconds)} | {row.Verdict} | {Cell(row.Note)} |");
        }

        text.AppendLine().AppendLine("## Score tools on the 1000-bar song, one by one").AppendLine();
        text.AppendLine("| Tool | run ms | undo ms | redo ms | alloc MB (run) | result | note |");
        text.AppendLine("|---|---:|---:|---:|---:|---|---|");
        foreach (var tool in Tools)
        {
            text.AppendLine(CultureInfo.InvariantCulture,
                $"| {Cell(tool.ToolId)} | {Ms(tool.RunMilliseconds)} | {Ms(tool.UndoMilliseconds)} | {Ms(tool.RedoMilliseconds)} | {Ms(tool.AllocatedMegabytes)} | {tool.Verdict} | {Cell(tool.Note)} |");
        }

        return text.ToString();
    }

    /// <summary>Enough digits to read a 0.0003 ms call and a 1200 ms open alike.</summary>
    private static string Ms(double? value) => value switch
    {
        null => "-",
        >= 100 => value.Value.ToString("0", CultureInfo.InvariantCulture),
        >= 10 => value.Value.ToString("0.0", CultureInfo.InvariantCulture),
        >= 1 => value.Value.ToString("0.00", CultureInfo.InvariantCulture),
        _ => value.Value.ToString("0.0000", CultureInfo.InvariantCulture),
    };

    /// <summary>One line without pipes, cut at <see cref="LongestCell"/> characters (a tool's message can name thousands of beats); baseline.json keeps the whole text.</summary>
    private static string Cell(string text)
    {
        string oneLine = text.Replace("|", "/", StringComparison.Ordinal).Replace("\r", " ", StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal);
        return oneLine.Length <= LongestCell ? oneLine : oneLine[..LongestCell] + "...";
    }
}
