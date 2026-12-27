using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Batch;

/// <summary>What the command line tool was asked to do; read here so the tests can reach it.</summary>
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
        "  --dry-run               look at every song, say how many files would be written and which songs would be skipped; write nothing\n" +
        "  --key \"<song>=<key>\"   the key of a song whose key is unclear, like \"Some Song.gp5=G/Em\"; repeat it for more songs\n" +
        "  --only-chosen-keys      process only the songs given a key with --key or picked earlier in the settings file\n" +
        "  --move-copies           move exact copies to the Recycle Bin when the settings say so (else they stay and are skipped)\n" +
        "  --help, -h, /?          show this text\n" +
        "\n" +
        "Exit codes: 0 all fine, 1 some files failed, 2 wrong options or settings, 3 stopped with Ctrl+C, 4 an unexpected problem, "
        + "5 no songs found, or something was left out (see the text above).";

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
            // An empty text (a script variable that is not set) is a missing value too.
            bool hasValue = index + 1 < args.Length && !string.IsNullOrWhiteSpace(args[index + 1])
                && !args[index + 1].StartsWith(OptionPrefix, StringComparison.Ordinal);
            if (!hasValue)
            {
                error = $"Missing value after {name}.";
                return null;
            }

            string value = args[++index];
            // Windows reads a backslash before the closing quote as a quote sign, so the rest of the line becomes part of the value.
            if (value.Contains('"'))
            {
                error = $"The text after {name} holds a quote sign. When a folder in quotes ends with a backslash, leave that backslash out.";
                return null;
            }

            error = options.Set(name, value);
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
        // The run writes a song's path with \, so a path typed with / must be written the same way to be found.
        string file = separator > 0 ? value[..separator].Trim().Replace('/', '\\') : "";
        string key = separator > 0 ? value[(separator + 1)..].Trim() : "";
        if (file.Length == 0 || !GuitarProWizard.Core.Pitch.KeyNames.TryParse(key, out _))
        {
            return $"--key needs a song and a key, like --key \"Some Song.gp5=G/Em\" (got \"{value}\").";
        }

        KeyChoices.Add(new KeyChoice { File = file, Key = key });
        return "";
    }
}
