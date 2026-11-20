using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Watching;

/// <summary>How a run started by the watch folder differs from one the musician starts.</summary>
public static class WatchBatch
{
    /// <summary>
    /// Changes the settings copy of a watch batch. A song that changed since its files were made writes them again over
    /// the old ones (only that song's own file names are touched); a new song finds no file and writes as usual.
    /// Nobody may be watching the screen, so exact copies are only skipped, never moved to the Recycle Bin.
    /// </summary>
    public static void Apply(WizardSettings settings)
    {
        settings.Output.IfFileExists = ExistingFileMode.Overwrite;
        if (settings.Library.ExactCopies == CopyMode.RecycleBin)
        {
            settings.Library.ExactCopies = CopyMode.Skip;
        }
    }

    /// <summary>The log line for a changed song whose earlier files were written over.</summary>
    public static string ReplacedLine(string song) => $"Replaced the files of {song}";
}
