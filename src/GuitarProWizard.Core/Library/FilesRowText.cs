namespace GuitarProWizard.Core.Library;

/// <summary>What a screen reader calls a song of the files panel: its name, then what its row shows beside it.</summary>
public static class FilesRowText
{
    /// <summary>"Waltz.gp, pinned, 12 to check"; <paramref name="toCheckText"/> is "" when the song has nothing to check.</summary>
    public static string Spoken(string name, bool isPinned, string toCheckText, string folder = "")
    {
        string[] parts = [name, folder, isPinned ? "pinned" : "", toCheckText];
        return string.Join(", ", parts.Where(part => part.Length > 0));
    }
}
