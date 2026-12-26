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
    private const int ExitSuccess = 0;
    private const int ExitSomeFilesFailed = 1;
    private const int ExitBadArguments = 2;
    private const int ExitStopped = 3;
    private const int ExitUnexpectedProblem = 4;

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

            return ExitUnexpectedProblem;
        }
    }

    private static async Task<int> RunCommandAsync(string[] args)
    {
        if (args.Any(CommandLineOptions.IsHelpRequest))
        {
            Console.WriteLine(CommandLineOptions.Usage);
            return ExitSuccess;
        }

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

        var problems = SettingsValidator.Validate(settings).Where(problem => problem.StopsRun).ToList();
        if (problems.Count > 0)
        {
            problems.ForEach(problem => Console.Error.WriteLine($"{problem.Field}: {problem.Message}"));
            return ExitBadArguments;
        }

        string diskProblem = options.DryRun ? "" : DiskSpace.ProblemFor(settings.Output.OutputFolder);
        if (diskProblem.Length > 0)
        {
            Console.Error.WriteLine(diskProblem);
            return ExitBadArguments;
        }

        var onlyFiles = options.OnlyChosenKeys ? settings.Input.KeyChoices.Select(choice => choice.File).ToList() : null;
        return await RunAsync(settings, options.DryRun, onlyFiles, options.MoveCopies);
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
                Console.WriteLine($"Preset \"{options.Preset}\" is now called \"{settings.PresetName}\".");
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

    private static async Task<int> RunAsync(WizardSettings settings, bool dryRun, IReadOnlyCollection<string>? onlyFiles, bool moveCopies)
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
        using IDisposable? moveScope = moveCopies ? new RecycleBinQuestion(_ => true).Use() : null;
        var result = await new BatchProcessor(songStores: MovedSongs.OfTheApp).RunAsync(settings, dryRun, progress, cancellation.Token, onlyFiles);
        // A dry run writes nothing, so its "successful" songs are only planned.
        string doneWord = dryRun ? "Planned" : "Done";
        Console.WriteLine($"{doneWord} {result.Successful} · Failed {result.Failed} · Skipped {result.Skipped} · Stopped {result.Cancelled}");
        Console.WriteLine($"Total time {TimeEstimator.FormatDuration(result.Elapsed)}");
        result.Notices.ForEach(Console.WriteLine);
        string leftInPlace = LibraryChecks.LeftInPlaceNotice(result.Files);
        if (leftInPlace.Length > 0)
        {
            Console.WriteLine(leftInPlace);
        }

        foreach (var file in result.SongsNeedingKeyChoice)
        {
            // To copy: replace <key> by one of the keys that fit; the app never fills in a guess.
            Console.WriteLine($"  Unclear key: --key \"{file.RelativePath}=<key>\"  (fits: {file.Facts?.Key.Text})");
        }

        if (result.ReportFolder.Length > 0)
        {
            Console.WriteLine($"Report: {result.ReportFolder}");
        }

        // A run that stopped itself (full disk, drive gone) has songs that failed; the user did not stop it.
        if (result.StoppedBecause.Length > 0)
        {
            return ExitSomeFilesFailed;
        }

        if (result.WasCancelled)
        {
            return ExitStopped;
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
            bool isFailure = value.FinishedFileStatus == FileStatus.Failed;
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
                $"{value.TimeLeftText}  done {value.Successful} failed {value.Failed} skipped {value.Skipped}");
        }
    }
}

public sealed class CommandLineOptions
{
    public const string Usage =
        "Usage: ScoreShaper.Cli --input <folder> --output <folder> [--preset \"<name>\"] [--settings <file>] [--dry-run]\n" +
        "       [--key \"<song path in the input folder>=<key like G/Em>\"]... [--only-chosen-keys] [--move-copies]\n" +
        "\n" +
        "Options:\n" +
        "  --input <folder>        the folder with the songs (required)\n" +
        "  --output <folder>       the folder for the results (required)\n" +
        "  --preset \"<name>\"      a built-in preset (default \"Practice parts of about 16 bars, repeats left out\")\n" +
        "  --settings <file>       a saved settings file, used instead of a preset\n" +
        "  --dry-run               show what would be made, write nothing\n" +
        "  --key \"<song>=<key>\"   the key of a song whose key is unclear, like \"Some Song.gp5=G/Em\"; repeat it for more songs\n" +
        "  --only-chosen-keys      process only the songs given a key with --key\n" +
        "  --move-copies           move exact copies to the Recycle Bin when the settings say so (else they stay and are skipped)\n" +
        "  --help, -h, /?          show this text\n" +
        "\n" +
        "Exit codes: 0 all fine, 1 some files failed, 2 wrong options or settings, 3 stopped with Ctrl+C, 4 an unexpected problem.";

    /// <summary>True for --help, -h and /?: the usage is printed and nothing runs.</summary>
    public static bool IsHelpRequest(string argument) => argument is "--help" or "-h" or "/?";

    private const string OptionPrefix = "--";
    private const string DryRunOption = "--dry-run";
    private const string OnlyChosenKeysOption = "--only-chosen-keys";
    private const string MoveCopiesOption = "--move-copies";

    public string Input { get; private set; } = "";
    public string Output { get; private set; } = "";
    public string Preset { get; private set; } = BuiltInPresets.DefaultPresetName;
    public string SettingsFile { get; private set; } = "";
    public bool DryRun { get; private set; }
    /// <summary>Process only the songs given a key with --key (or in the settings file): the second pass of "Move to key".</summary>
    public bool OnlyChosenKeys { get; private set; }
    /// <summary>Move exact copies to the Recycle Bin when the settings ask for it; without this they are only skipped.</summary>
    public bool MoveCopies { get; private set; }
    public List<KeyChoice> KeyChoices { get; } = [];

    public static CommandLineOptions? Parse(string[] args, out string error)
    {
        var options = new CommandLineOptions();
        error = "";
        for (int index = 0; index < args.Length; index++)
        {
            string name = args[index];
            if (name == DryRunOption)
            {
                options.DryRun = true;
                continue;
            }

            if (name == OnlyChosenKeysOption)
            {
                options.OnlyChosenKeys = true;
                continue;
            }

            if (name == MoveCopiesOption)
            {
                options.MoveCopies = true;
                continue;
            }

            if (!KnownValueOptions.Contains(name))
            {
                error = $"Unknown option {name}.";
                return null;
            }

            // A value never starts with "--": "--input --output b" is a missing input folder, not a folder named "--output".
            bool hasValue = index + 1 < args.Length && !args[index + 1].StartsWith(OptionPrefix, StringComparison.Ordinal);
            if (!hasValue)
            {
                error = $"Missing value after {name}.";
                return null;
            }

            error = options.Set(name, args[++index]);
            if (error.Length > 0)
            {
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

    private static readonly HashSet<string> KnownValueOptions = ["--input", "--output", "--preset", "--settings", "--key"];

    /// <summary>Stores one option; returns "" or why the value is wrong.</summary>
    private string Set(string name, string value)
    {
        switch (name)
        {
            case "--input": Input = value; break;
            case "--output": Output = value; break;
            case "--preset": Preset = value; break;
            case "--settings": SettingsFile = value; break;
            case "--key": return AddKeyChoice(value);
        }

        return "";
    }

    /// <summary>Reads "Some Song.gp5=G/Em": the song's path inside the input folder, then its key.</summary>
    private string AddKeyChoice(string value)
    {
        int separator = value.LastIndexOf('=');
        string file = separator > 0 ? value[..separator].Trim() : "";
        string key = separator > 0 ? value[(separator + 1)..].Trim() : "";
        if (file.Length == 0 || !GuitarProWizard.Core.Pitch.KeyNames.TryParse(key, out _))
        {
            return $"--key needs a song and a key, like --key \"Some Song.gp5=G/Em\" (got \"{value}\").";
        }

        KeyChoices.Add(new KeyChoice { File = file, Key = key });
        return "";
    }
}
