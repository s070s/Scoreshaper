using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Batch;

/// <summary>
/// The songs left alone, whole or in part, because their files already exist. The notice after a run, the question before
/// "Run again and replace" and the run itself all take them from here, so they always mean the same songs.
/// </summary>
public static class ExistingFilesSkips
{
    /// <summary>
    /// A song whose files the watch folder left alone as the user's own is not among them: "Overwrite" would not change it.
    /// Nor is a song that only got its song PDF: the PDF was what was missing.
    /// </summary>
    public static List<FileReport> Songs(IReadOnlyList<FileReport> files) => files
        .Where(file => file.Parts.Any(part => part.Reason == PartWriter.ExistsReason) && !file.KeepsUsersFiles)
        .Where(file => !(file.HasNewSongSheet && file.Parts.All(part => part.Status == FileStatus.Skipped)))
        .ToList();

    /// <summary>The sentence after a run, or "" when no song is among them.</summary>
    public static string Notice(IReadOnlyList<FileReport> files)
    {
        var songs = Songs(files);
        if (songs.Count == 0)
        {
            return "";
        }

        string howMany = Counts.Of(songs.Count, "song", "was", "were");
        string howMuch = songs.Any(file => file.Status != FileStatus.Skipped) ? " in full or in part" : "";
        return $"{howMany} skipped{howMuch} because their files already exist. To make them again, choose \"Overwrite\" " +
            "under If file exists (the gear, All settings, Output page), or use More > Delete results… to move the old results to the Recycle Bin first.";
    }

    public static string Question(int songs) =>
        $"Make the files of {Counts.Of(songs, "song")} again? The ones in the save folder are replaced, also parts you changed. " +
        "They do not go to the Recycle Bin.";
}
