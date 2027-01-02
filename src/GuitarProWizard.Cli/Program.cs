using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Cli;

/// <summary>
/// Command line: --input &lt;folder&gt; --output &lt;folder&gt; [--preset "&lt;name&gt;"] [--settings &lt;file&gt;] [--dry-run]
/// [--key "&lt;song&gt;=&lt;key&gt;"]... [--only-chosen-keys] [--move-copies]
/// </summary>
public static class Program
{
    public static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        try
        {
            return await RunCommandAsync(args);
        }
        catch (Exception problem)
        {
            // Last safety net: a clear message and a saved log instead of a raw crash report.
            Console.Error.WriteLine($"The run stopped because of a problem: {problem.Message}");
            string logPath = CrashLog.Write(problem, "command line tool");
            if (logPath.Length > 0)
            {
                Console.Error.WriteLine($"The details are saved in {logPath}");
            }

            return CommandLineExit.UnexpectedProblem;
        }
    }

    private static async Task<int> RunCommandAsync(string[] args)
    {
        if (args.Any(CommandLineOptions.IsHelpRequest))
        {
            Console.WriteLine(CommandLineOptions.Usage);
            return CommandLineExit.Success;
        }

        var options = CommandLineOptions.Parse(args, out string error);
        if (options == null)
        {
            Console.Error.WriteLine(error);
            Console.Error.WriteLine(CommandLineOptions.Usage);
            return CommandLineExit.BadArguments;
        }

        var settings = LoadSettings(options, out error);
        if (settings == null)
        {
            Console.Error.WriteLine(error);
            return CommandLineExit.BadArguments;
        }

        string keyProblem = CommandLineKeys.Problem(options, settings);
        if (keyProblem.Length > 0)
        {
            Console.Error.WriteLine(keyProblem);
            return CommandLineExit.BadArguments;
        }

        // Nobody reads a notice after the run, so the command line also refuses what the window leaves out.
        if (ProductInfo.IsDemo && DemoFeatures.NeededBy(settings) is { } feature)
        {
            Console.Error.WriteLine(DemoLimits.FeatureSentence(feature));
            return CommandLineExit.BadArguments;
        }

        var problems = SettingsValidator.Validate(settings).Where(problem => problem.StopsRun).ToList();
        if (problems.Count > 0)
        {
            problems.ForEach(problem => Console.Error.WriteLine(problem.Message));
            return CommandLineExit.BadArguments;
        }

        string diskProblem = options.DryRun ? "" : DiskSpace.ProblemFor(settings.Output.OutputFolder);
        if (diskProblem.Length > 0)
        {
            Console.Error.WriteLine(CommandLineNotices.ForCommandLine(diskProblem));
            return CommandLineExit.BadArguments;
        }

        if (!options.DryRun)
        {
            // Nobody may be at the PC, so low space is a line here and not a question.
            DiskSpace.MayGoOn(settings.Output.OutputFolder, null, Console.Error.WriteLine);
        }

        var onlyFiles = options.OnlyChosenKeys ? settings.Input.KeyChoices.Select(choice => choice.File).ToList() : null;
        return await RunAsync(settings, options, onlyFiles);
    }

    private static WizardSettings? LoadSettings(CommandLineOptions options, out string error)
    {
        error = "";
        WizardSettings? settings;
        if (options.SettingsFile.Length > 0)
        {
            settings = SettingsStore.LoadFile(options.SettingsFile, out error, out string note);
            if (settings == null)
            {
                return null;
            }

            if (note.Length > 0)
            {
                Console.WriteLine(note);
            }
        }
        else if (!BuiltInPresets.Exists(options.Preset) && BuiltInPresets.RenamedTo(options.Preset) == null)
        {
            error = $"Unknown preset \"{options.Preset}\". Presets: {string.Join("; ", BuiltInPresets.Names)}";
            return null;
        }
        else
        {
            settings = BuiltInPresets.Create(options.Preset);
            if (settings.PresetName != options.Preset)
            {
                // An old name still works and gives the old output; this line tells which name to use from now on.
                Console.WriteLine(CommandLineNotices.OldPresetLine(options.Preset, settings.PresetName));
            }
        }

        settings.Input.InputFolder = Path.GetFullPath(options.Input);
        settings.Output.OutputFolder = Path.GetFullPath(options.Output);
        foreach (var choice in options.KeyChoices)
        {
            settings.Input.KeyChoices.RemoveAll(existing => existing.File.Equals(choice.File, StringComparison.OrdinalIgnoreCase));
            settings.Input.KeyChoices.Add(choice);
        }

        return settings;
    }

    private static async Task<int> RunAsync(WizardSettings settings, CommandLineOptions options, IReadOnlyCollection<string>? onlyFiles)
    {
        using var cancellation = new CancellationTokenSource();
        Console.CancelKeyPress += (_, eventArgs) =>
        {
            // The first Ctrl+C stops the run after the current song; a second one, while it is stopping, ends the program.
            eventArgs.Cancel = !cancellation.IsCancellationRequested;
            cancellation.Cancel();
        };

        var progress = new ConsoleProgress();
        // Nobody is there to answer the question before copies move, so the option gives the yes; without it they stay.
        using IDisposable? moveScope = options.MoveCopies ? new RecycleBinQuestion(_ => true).Use() : null;
        var result = await new BatchProcessor(songStores: MovedSongs.OfTheApp).RunAsync(settings, options.DryRun, progress, cancellation.Token, onlyFiles);
        // A dry run writes nothing, so its "successful" songs are only planned.
        string doneWord = options.DryRun ? "Planned" : "Done";
        Console.WriteLine($"{doneWord} {result.Successful} · Failed {result.Failed} · Skipped {result.Skipped} · Stopped {result.Cancelled}");
        Console.WriteLine($"Total time {TimeEstimator.FormatDuration(result.Elapsed)}");
        if (options.DryRun)
        {
            RunSizeNotices.DryRunLines(result, ProductInfo.IsDemo).ForEach(Console.WriteLine);
        }

        CommandLineNotices.Of(result).ForEach(Console.WriteLine);
        // A dry run writes no log.txt, so the folders behind "see Log" are listed here.
        if (options.DryRun)
        {
            result.UnreadableFolders.ForEach(folder => Console.WriteLine("  " + folder));
        }
        string leftInPlace = LibraryChecks.LeftInPlaceNotice(result.Files);
        if (leftInPlace.Length > 0)
        {
            Console.WriteLine(leftInPlace);
        }

        foreach (var file in result.SongsNeedingKeyChoice)
        {
            // To copy: replace <key> by one of the keys that fit; the app never fills in a guess.
            Console.WriteLine($"  Unclear key: {CommandLineNotices.KeyOption(file.RelativePath)}  (fits: {file.Facts?.Key.Text})");
        }

        CommandLineKeys.UnusedLines(options, result).ForEach(Console.WriteLine);

        if (result.ReportFolder.Length > 0)
        {
            Console.WriteLine($"Report: {result.ReportFolder}");
        }

        return CommandLineExit.CodeOf(result);
    }
}

/// <summary>Prints the progress line (same text as the app) about once a second, and every failure.</summary>
public sealed class ConsoleProgress : IProgress<BatchProgress>
{
    private static readonly TimeSpan LineInterval = TimeSpan.FromSeconds(1);
    private readonly object gate = new();
    /// <summary>Environment.TickCount64 at the last line, which never jumps as the clock on the wall does; null before the first.</summary>
    private long? lastLineTime;

    public void Report(BatchProgress value)
    {
        lock (gate)
        {
            bool isFailure = value.FinishedFileStatus == FileStatus.Failed;
            if (isFailure)
            {
                Console.WriteLine("  " + value.LogLine);
            }

            if (lastLineTime is long last && Environment.TickCount64 - last < LineInterval.TotalMilliseconds)
            {
                return;
            }

            lastLineTime = Environment.TickCount64;
            Console.WriteLine($"{value.FilesDone} / {value.FilesTotal}  {value.Fraction:P0}  elapsed {TimeEstimator.FormatDuration(value.Elapsed)}  " +
                $"{value.TimeLeftText}  done {value.Successful} failed {value.Failed} skipped {value.Skipped}");
        }
    }
}
