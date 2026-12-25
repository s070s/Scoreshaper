using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Watching;

/// <summary>How a run started by the watch folder differs from one the musician starts.</summary>
public static class WatchBatch
{
    /// <summary>
    /// Changes the settings copy of a watch batch. "If file exists" stays as the musician set it; a changed song writes
    /// over the files it made itself, in this session or on an earlier day, as long as they are as they were written
    /// (see SavedResults). A file the reports cannot vouch for (the musician's own, or one changed since) is never written
    /// over, whatever the setting.
    /// Nobody may be watching the screen, so exact copies are only skipped, never moved to the Recycle Bin.
    /// A new song is still compared with the whole songs folder for exact copies, and with the songs of the session for the same music.
    /// </summary>
    public static void Apply(WizardSettings settings)
    {
        if (settings.Library.ExactCopies == CopyMode.RecycleBin)
        {
            settings.Library.ExactCopies = CopyMode.Skip;
        }
    }

    /// <summary>The log line for a changed song whose earlier files were written over.</summary>
    public static string ReplacedLine(string song) => $"Replaced the files of {song}";

    /// <summary>The log line for a changed song whose earlier files were not written again (for example fewer parts now).</summary>
    public static string OldFilesKeptLine(string song, int count) => $"Old files of {song} kept: {count}";
}
