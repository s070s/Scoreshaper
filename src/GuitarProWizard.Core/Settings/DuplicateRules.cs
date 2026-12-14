namespace GuitarProWizard.Core.Settings;

/// <summary>Which settings of the Repeats page a run reads, so the window greys only the ones that do nothing.</summary>
public static class DuplicateRules
{
    /// <summary>
    /// Repeats to keep and Which repeats are read by every Remove choice except Off, and by Also across songs, which runs whatever Remove says
    /// and keeps the first or the last of the parts with the same music.
    /// </summary>
    public static bool RepeatRowsAreUsed(DuplicateRemovalMode mode, bool acrossSongs) => mode != DuplicateRemovalMode.Off || acrossSongs;
}
