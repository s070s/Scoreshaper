using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Batch;

/// <summary>What the command line says about its key options: why a run cannot use them, and which typed keys it did not need.</summary>
public static class CommandLineKeys
{
    /// <summary>"" when the run can go ahead, else why the options are wrong. Keys that only stand in the settings file are not checked.</summary>
    public static string Problem(CommandLineOptions options, WizardSettings settings)
    {
        if (options.KeyChoices.Count > 0 && settings.Pitch.Mode != TransposeMode.ToKey)
        {
            return "--key only works when songs are moved to a key, for example with --preset \"Songs moved to C Major\".";
        }

        var missing = options.KeyChoices.FirstOrDefault(choice => !IsSongInFolder(choice.File, settings.Input.InputFolder));
        if (missing != null)
        {
            return $"There is no song {missing.File} in the input folder.";
        }

        return options.OnlyChosenKeys && settings.Input.KeyChoices.Count == 0 ? "--only-chosen-keys needs at least one --key." : "";
    }

    /// <summary>One line for each typed key that a song did not use, because its own key is clear and is another one.</summary>
    public static List<string> UnusedLines(CommandLineOptions options, BatchResult result)
    {
        var lines = new List<string>();
        foreach (var choice in options.KeyChoices)
        {
            var song = result.Files.FirstOrDefault(file => file.RelativePath.Equals(choice.File, StringComparison.OrdinalIgnoreCase));
            var key = song?.Facts?.Key;
            if (key?.Key is MusicalKey clear && KeyNames.TryParse(choice.Key, out MusicalKey typed) && typed.Class != clear.Class)
            {
                lines.Add($"Key of {choice.File} is clear ({key.Text}), so --key was not used.");
            }
        }

        return lines;
    }

    // A full path would be found on the disk, but the run knows songs only by their place in the input folder.
    private static bool IsSongInFolder(string file, string inputFolder) =>
        !Path.IsPathRooted(file) && File.Exists(Path.Combine(inputFolder, file));
}
