using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Playback;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Batch;

/// <summary>
/// What the right-click menu of a result row does with the row's file: Open in the editor, Show in folder and Open with
/// your default program all use the same file, and are greyed when the row has none (failed, skipped, stopped, preview only).
/// </summary>
public static class ResultRowActions
{
    /// <summary>True when the row wrote a Guitar Pro or MIDI file that the menu can open or show.</summary>
    public static bool HasFile(FileStatus status, IReadOnlyList<string> outputs) => PartPlayback.WhyNotPlayable(status, outputs).Length == 0;

    /// <summary>
    /// The file that exists: the full-speed one before the practice speeds, and Guitar Pro before its MIDI copy (the editor
    /// shows more of it). Null when no such file is on the disk any more.
    /// </summary>
    public static string? TargetFile(IReadOnlyList<string> outputs)
    {
        string? chosen = PartPlayback.ChooseFile(outputs);
        if (chosen == null || !PartPlayback.IsMidi(chosen))
        {
            return chosen;
        }

        string guitarProCopy = Path.ChangeExtension(chosen, GuitarProWriter.Extension);
        bool hasGuitarProCopy = outputs.Contains(guitarProCopy, StringComparer.OrdinalIgnoreCase) && File.Exists(guitarProCopy);
        return hasGuitarProCopy ? guitarProCopy : chosen;
    }

    /// <summary>The original song file of a song row (what Open in the editor and Open with your default program use there); null when it is not on the disk any more.</summary>
    public static string? SongFile(string sourcePath) => sourcePath.Length > 0 && File.Exists(sourcePath) ? sourcePath : null;
}

/// <summary>
/// The line "Drag parts into your music program" above the results table stays until the musician has dragged once, and the
/// teaching tip "New: drag parts out" shows once after the first finished run. Both are kept in the settings (SeenTips).
/// </summary>
public static class DragHints
{
    /// <summary>Recorded when a drag out of the table was dropped.</summary>
    public const string DraggedOnceName = "parts-dragged";

    /// <summary>Recorded by Got it on the tip.</summary>
    public const string TipName = "drag-parts";

    public static bool ShowHintLine(WizardSettings settings) => !settings.HasSeenTip(DraggedOnceName);

    /// <summary>The tip is for someone who has not dragged yet and has not pressed Got it; it needs a finished run with parts to point at.</summary>
    public static bool ShowTip(WizardSettings settings, bool hasFinishedRunWithParts) =>
        hasFinishedRunWithParts && !settings.HasSeenTip(TipName) && !settings.HasSeenTip(DraggedOnceName);
}
