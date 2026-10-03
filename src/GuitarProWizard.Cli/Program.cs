using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Cli;

/// <summary>Command line: --input &lt;folder&gt; --output &lt;folder&gt; [--preset "&lt;name&gt;"] [--settings &lt;file&gt;] [--dry-run]</summary>
public static class Program
{
    private const int ExitSuccess = 0;
    private const int ExitSomeFilesFailed = 1;
    private const int ExitBadArguments = 2;

    public static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        var options = CommandLineOptions.Parse(args, out string error);
        if (options == null)
        {
            Console.Error.WriteLine(error);
            Console.Error.WriteLine(CommandLineOptions.Usage);
            return ExitBadArguments;
        }

        var settings = LoadSettings(options, out error);
        if (settings == null)
        {
            Console.Error.WriteLine(error);
            return ExitBadArguments;
        }

        var problems = SettingsValidator.Validate(settings);
        if (problems.Count > 0)
        {
            problems.ForEach(problem => Console.Error.WriteLine($"{problem.Field}: {problem.Message}"));
            return ExitBadArguments;
        }

        return await RunAsync(settings, options.DryRun);
    }

    private static WizardSettings? LoadSettings(CommandLineOptions options, out string error)
    {
        error = "";
        WizardSettings? settings;
        if (options.SettingsFile.Length > 0)
        {
            settings = SettingsStore.LoadFile(options.SettingsFile);
            if (settings == null)
            {
                error = $"Could not read the settings file \"{options.SettingsFile}\".";
                return null;
            }
        }
        else if (!BuiltInPresets.Exists(options.Preset))
        {
            error = $"Unknown preset \"{options.Preset}\". Presets: {string.Join("; ", BuiltInPresets.Names)}";
            return null;
        }
        else
        {
            settings = BuiltInPresets.Create(options.Preset);
        }

        settings.Input.InputFolder = Path.GetFullPath(options.Input);
        settings.Output.OutputFolder = Path.GetFullPath(options.Output);
        return settings;
    }

    private static async Task<int> RunAsync(WizardSettings settings, bool dryRun)
    {
        using var cancellation = new CancellationTokenSource();
        Console.CancelKeyPress += (_, eventArgs) =>
        {
            eventArgs.Cancel = true;
            cancellation.Cancel();
        };

        var progress = new ConsoleProgress();
        var result = await new BatchProcessor().RunAsync(settings, dryRun, progress, cancellation.Token);
        Console.WriteLine($"Successful {result.Successful} · Failed {result.Failed} · Skipped {result.Skipped} · Cancelled {result.Cancelled}");
        Console.WriteLine($"Total time {TimeEstimator.FormatDuration(result.Elapsed)}");
        result.Notices.ForEach(Console.WriteLine);
        if (result.ReportFolder.Length > 0)
        {
            Console.WriteLine($"Report: {result.ReportFolder}");
        }

        return result.Failed > 0 ? ExitSomeFilesFailed : ExitSuccess;
    }
}

/// <summary>Prints the progress line (same text as the app) about once a second, and every failure.</summary>
public sealed class ConsoleProgress : IProgress<BatchProgress>
{
    private static readonly TimeSpan LineInterval = TimeSpan.FromSeconds(1);
    private readonly object gate = new();
    private DateTime lastLineTime = DateTime.MinValue;

    public void Report(BatchProgress value)
    {
        lock (gate)
        {
            bool isFailure = value.LogLine != null && value.LogLine.StartsWith(nameof(FileStatus.Failed), StringComparison.Ordinal);
            if (isFailure)
            {
                Console.WriteLine("  " + value.LogLine);
            }

            if (DateTime.Now - lastLineTime < LineInterval)
            {
                return;
            }

            lastLineTime = DateTime.Now;
            Console.WriteLine($"{value.FilesDone} / {value.FilesTotal}  {value.Fraction:P0}  elapsed {TimeEstimator.FormatDuration(value.Elapsed)}  " +
                $"{value.TimeLeftText}  ok {value.Successful} failed {value.Failed} skipped {value.Skipped}");
        }
    }
}

public sealed class CommandLineOptions
{
    public const string Usage =
        "Usage: GuitarProWizard.Cli --input <folder> --output <folder> [--preset \"<name>\"] [--settings <file>] [--dry-run]";

    public string Input { get; private set; } = "";
    public string Output { get; private set; } = "";
    public string Preset { get; private set; } = BuiltInPresets.DefaultPresetName;
    public string SettingsFile { get; private set; } = "";
    public bool DryRun { get; private set; }

    public static CommandLineOptions? Parse(string[] args, out string error)
    {
        var options = new CommandLineOptions();
        error = "";
        for (int index = 0; index < args.Length; index++)
        {
            string name = args[index];
            if (name == "--dry-run")
            {
                options.DryRun = true;
                continue;
            }

            if (index + 1 >= args.Length)
            {
                error = $"Missing value after {name}.";
                return null;
            }

            string value = args[++index];
            if (!options.TrySet(name, value))
            {
                error = $"Unknown option {name}.";
                return null;
            }
        }

        if (options.Input.Length == 0 || options.Output.Length == 0)
        {
            error = "Both --input and --output are required.";
            return null;
        }

        return options;
    }

    private bool TrySet(string name, string value)
    {
        switch (name)
        {
            case "--input": Input = value; return true;
            case "--output": Output = value; return true;
            case "--preset": Preset = value; return true;
            case "--settings": SettingsFile = value; return true;
            default: return false;
        }
    }
}
