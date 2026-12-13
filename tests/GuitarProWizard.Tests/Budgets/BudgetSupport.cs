using System.Diagnostics;
using AlphaTab.Model;
using GuitarProWizard.Benchmarks;
using GuitarProWizard.Core.Loading;

namespace GuitarProWizard.Tests.Budgets;

/// <summary>
/// A speed or memory budget test (SS-PERF-GUARD). It runs only when the environment variable <see cref="EnvironmentVariable"/> is 1, so the normal
/// <c>dotnet test</c> run lists it as skipped and never fails on a busy PC. Run the budget tests with the command in MAINTAINING.md ("Budget tests").
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class BudgetFactAttribute : FactAttribute
{
    public const string EnvironmentVariable = "SCORESHAPER_BUDGETS";

    public BudgetFactAttribute()
    {
        if (Environment.GetEnvironmentVariable(EnvironmentVariable) != "1")
        {
            Skip = $"A budget test: set {EnvironmentVariable}=1 to run it (MAINTAINING.md, \"Budget tests\").";
        }
    }
}

/// <summary>The budget tests measure the clock, so no other test runs beside them.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class BudgetCollection
{
    public const string Name = "Budgets";
}

/// <summary>Shared pieces of the budget tests: the 1000-bar song, the sample counts and the percentile rule.</summary>
public static class BudgetSupport
{
    public const string ThousandBarName = "long-1000-bars-6-tracks";
    public const int WarmUps = 5;
    public const int Samples = 100;
    public const double BytesPerMegabyte = 1024 * 1024;
    private const double P50 = 0.5;
    private const double P95 = 0.95;

    /// <summary>The app runs at normal priority; heavy.mjs starts the test run below normal, which would make the timed code later than it is in the app.</summary>
    public static void UseNormalPriority()
    {
        using var self = Process.GetCurrentProcess();
        self.PriorityClass = ProcessPriorityClass.Normal;
    }

    public static string ThousandBarAlphaTex() => StressSongs.Cases().Single(stressCase => stressCase.Name == ThousandBarName).AlphaTex;

    public static Score ThousandBarScore() => ScoreReader.ImportAlphaTex(ThousandBarAlphaTex());

    /// <summary>The nearest-rank percentile: the smallest sample that at least this fraction of the samples do not exceed.</summary>
    public static double Percentile(IReadOnlyList<double> samples, double fraction)
    {
        var sorted = samples.Order().ToList();
        int rank = (int)Math.Ceiling(fraction * sorted.Count);
        return sorted[Math.Clamp(rank - 1, 0, sorted.Count - 1)];
    }

    public static double P95Of(IReadOnlyList<double> samples) => Percentile(samples, P95);

    /// <summary>One line for the test output: n, p50, p95 and the slowest sample, in milliseconds.</summary>
    public static string Line(string label, IReadOnlyList<double> samples) =>
        $"{label}: n={samples.Count} p50 {Percentile(samples, P50):0.00} p95 {Percentile(samples, P95):0.00} max {samples.Max():0.00} ms";

    public static double Milliseconds(Action work)
    {
        long started = Stopwatch.GetTimestamp();
        work();
        return Stopwatch.GetElapsedTime(started).TotalMilliseconds;
    }
}
