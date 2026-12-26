using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Playback;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Batch;

/// <summary>The status and files of one part under a song row.</summary>
public sealed record PartFiles(FileStatus Status, IReadOnlyList<string> Outputs);

/// <summary>
/// What the right-click menu of a result row does with the row's file: Open in the Editor, Show in folder and Open with
/// your default program. A part row uses its own file and is greyed when it has none; a song row opens its one written part,
/// else its original song.
/// </summary>
public static class ResultRowActions
{
    // The files the menu can use, best first: the editor shows more of a Guitar Pro file than of the others.
    private static readonly string[] MenuExtensions =
        [GuitarProWriter.Extension, MidiWriter.Extension, MusicXmlWriter.Extension, TextTabWriter.Extension];

    /// <summary>True when the row wrote a file that the menu can open or show.</summary>
    public static bool HasFile(FileStatus status, IReadOnlyList<string> outputs)
    {
        bool isWritten = status is not (FileStatus.Pending or FileStatus.Processing or FileStatus.Failed
            or FileStatus.Skipped or FileStatus.Cancelled);
        return isWritten && outputs.Any(IsMenuFile);
    }

    private static bool IsMenuFile(string path) => MenuRank(path) >= 0;

    private static int MenuRank(string path) =>
        Array.FindIndex(MenuExtensions, extension => Path.GetExtension(path).Equals(extension, StringComparison.OrdinalIgnoreCase));

    /// <summary>A song row opens a written file only when it has exactly one part and that part was written.</summary>
    public static bool SongRowOpensItsPart(IReadOnlyList<PartFiles> parts) =>
        parts.Count == 1 && HasFile(parts[0].Status, parts[0].Outputs);

    /// <summary>True when the two Open lines of a song row have something to open.</summary>
    public static bool CanOpenSongRow(IReadOnlyList<PartFiles> parts, string sourcePath) =>
        SongRowOpensItsPart(parts) || SongFile(sourcePath) != null;

    /// <summary>The menu line; a song row with several parts says that it opens the original song.</summary>
    public static string EditorMenuText(int partCount) => partCount > 1 ? "Open the original song in the Editor" : "Open in the Editor";

    public static string DefaultProgramMenuText(int partCount) =>
        partCount > 1 ? "Open the original song with your default program" : "Open with your default program";

    /// <summary>
    /// The file that exists: the full-speed one before the practice speeds, then in the order of the menu's file kinds.
    /// Null when no such file is on the disk any more.
    /// </summary>
    public static string? TargetFile(IReadOnlyList<string> outputs) => outputs
        .Where(output => IsMenuFile(output) && File.Exists(output))
        .OrderBy(PartPlayback.SpeedRank)
        .ThenBy(MenuRank)
        .FirstOrDefault();

    /// <summary>The original song file of a song row (what Open in the Editor and Open with your default program use there); null when it is not on the disk any more.</summary>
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
