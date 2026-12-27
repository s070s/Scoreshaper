namespace GuitarProWizard.Core.Editing;

/// <summary>Several files dropped at once: only the first is taken, and a sentence says so, as Windows' first is not always the one the user sees first.</summary>
public static class DroppedFiles
{
    /// <summary>The first of the dropped files (there is at least one), and "" for one file or the sentence that names the one taken.</summary>
    public static (string First, string Sentence) Take(string[] paths) =>
        (paths[0], paths.Length > 1 ? $"One file at a time: {Path.GetFileName(paths[0])} was taken." : "");
}
