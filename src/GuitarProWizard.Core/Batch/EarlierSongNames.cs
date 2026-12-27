namespace GuitarProWizard.Core.Batch;

/// <summary>
/// The names the songs of one songs folder had in the newest report that names them, so a song keeps its name when another song file of
/// the same name comes or goes. Read once per run.
/// </summary>
public sealed class EarlierSongNames
{
    private readonly string saveFolder;
    private readonly Dictionary<string, List<SavedFile>> newestFiles;

    public EarlierSongNames(SavedResults results, string saveFolder, string songsFolder)
    {
        this.saveFolder = saveFolder;
        newestFiles = results.NewestBySong(songsFolder);
    }

    /// <summary>
    /// Of two song files that both had the plain name, only one keeps it: the one in the newer report, on a tie the one whose type comes
    /// first. True when that is the other one. The answer does not depend on which of the two is worked on first.
    /// </summary>
    public bool OtherKeepsPlainName(string song, string other, string plainName, string otherNameWithType)
    {
        if (!string.Equals(Of(other, plainName, otherNameWithType), plainName, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        int newer = string.Compare(newestFiles[other][0].ReportFolder, newestFiles[song][0].ReportFolder, StringComparison.OrdinalIgnoreCase);
        return newer > 0 || (newer == 0 && PlaceOfType(other) < PlaceOfType(song));
    }

    private static int PlaceOfType(string song) => Settings.InputFileTypes.All
        .TakeWhile(type => !type.Equals(Path.GetExtension(song), StringComparison.OrdinalIgnoreCase))
        .Count();

    /// <summary>The plain name or the one with the file type, as the song had it; null when no report names the song.</summary>
    public string? Of(string song, string plainName, string nameWithType)
    {
        if (!newestFiles.TryGetValue(song, out var files))
        {
            return null;
        }

        string listed = files.Select(file => file.Written?.SongName ?? "").FirstOrDefault(name => name.Length > 0) ?? "";
        if (listed.Equals(plainName, StringComparison.OrdinalIgnoreCase) || listed.Equals(nameWithType, StringComparison.OrdinalIgnoreCase))
        {
            return listed;
        }

        // A report without the name (version 2.10.0 and older): the files' paths hold it.
        return PathsHold(files, nameWithType) ? nameWithType : plainName;
    }

    /// <summary>True when a file that a report names for this song has the name in its path.</summary>
    public bool HoldsName(string song, string name) => newestFiles.TryGetValue(song, out var files) && PathsHold(files, name);

    private bool PathsHold(List<SavedFile> files, string name)
    {
        string onDisk = Export.FileNamer.SafeName(name);
        return files.Any(file => Path.GetRelativePath(saveFolder, file.FullPath).Contains(onDisk, StringComparison.OrdinalIgnoreCase));
    }
}
