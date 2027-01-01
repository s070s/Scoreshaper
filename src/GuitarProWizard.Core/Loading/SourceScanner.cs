using System.Text.RegularExpressions;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Loading;

/// <summary>Finds the Guitar Pro files to process (spec section 4).</summary>
public static class SourceScanner
{
    private const string OfficeTempPrefix = "~$";
    // A Mac packs a small companion file of this name beside each file of a zip; it holds no music.
    private const string MacCompanionPrefix = "._";
    // Android keeps a deleted file, and one still being made, in its folder under such a name.
    private static readonly Regex PhoneLeftover = new(@"^\.(trashed|pending)-\d+-", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    // The folders of deleted files of Linux, Mac and network disks.
    private static readonly Regex OtherSystemBin = new(@"^(\.Trash|\.Trashes|\.Trash-\d+|#recycle|@Recycle)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS: reading the file fetches it from the cloud. .NET has no name for it.
    private const FileAttributes RecallOnDataAccess = (FileAttributes)0x00400000;

    // A look into a hidden folder for a song file, two levels down; folders with the system mark stay closed.
    private static readonly EnumerationOptions HiddenFolderLook = new()
    {
        RecurseSubdirectories = true,
        MaxRecursionDepth = 2,
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.System,
    };

    /// <summary>
    /// Folders that cannot be opened are skipped and added to unreadableFolders, so one locked folder never stops a run.
    /// Files that are left out are counted in skipped, so the run can say what was not read.
    /// stopAfter ends the scan once that many songs are found; a cancelled token ends it with an OperationCanceledException.
    /// </summary>
    public static List<string> Scan(
        InputSettings input, string outputFolder, List<string>? unreadableFolders = null, SkippedFiles? skipped = null,
        int stopAfter = int.MaxValue, CancellationToken cancel = default)
    {
        var files = new List<string>();
        if (!Directory.Exists(input.InputFolder))
        {
            return files;
        }

        var allowedTypes = new HashSet<string>(input.FileTypes, StringComparer.OrdinalIgnoreCase);
        // A folder shortcut (junction or link) can point back up; each real folder is read once, so songs never repeat.
        var visitedFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // Each folder goes with its real path, so only the two start folders and each link are asked for it.
        string realOutputFolder = RealPaths.Of(outputFolder);
        // Filled by each results folder before its files and subfolders are looked at.
        var madeFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // A results folder chosen as songs folder: the MIDI twins of its parts and the MIDI made for dragging are left out.
        var partTwins = PartMidiTwins.Of(input, cancel);
        var pending = new Stack<(string Folder, string RealFolder)>();
        pending.Push((input.InputFolder, RealPaths.Of(input.InputFolder)));
        while (pending.Count > 0 && files.Count < stopAfter)
        {
            cancel.ThrowIfCancellationRequested();
            var (folder, realFolder) = pending.Pop();
            // The output folder (and its _reports folder inside it) is never read as input.
            if (IsSameOrInside(realFolder, realOutputFolder))
            {
                continue;
            }

            try
            {
                if (!visitedFolders.Add(NormalizeFolder(realFolder)))
                {
                    continue;
                }

                bool isEarlierResults = folder != input.InputFolder && EarlierResults.HoldsReports(folder);
                if (isEarlierResults)
                {
                    madeFiles.UnionWith(SavedResults.Read(folder, cancel).NamedFiles);
                }

                AddMatchingFiles(folder, allowedTypes, madeFiles, partTwins, files, skipped);
                if (input.IncludeSubfolders)
                {
                    AddSubfolders(folder, realFolder, isEarlierResults, partTwins.IsInResults, allowedTypes, pending, skipped);
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                unreadableFolders?.Add(folder);
            }
        }

        files.Sort(StringComparer.OrdinalIgnoreCase);
        return files.Count > stopAfter ? files.GetRange(0, stopAfter) : files;
    }

    private static void AddMatchingFiles(
        string folder, HashSet<string> allowedTypes, HashSet<string> madeFiles, PartMidiTwins partTwins, List<string> files, SkippedFiles? skipped)
    {
        // The file info already holds the attributes, so a temp file that vanishes meanwhile cannot drop the folder.
        foreach (var info in new DirectoryInfo(folder).EnumerateFiles())
        {
            string file = Path.Combine(folder, info.Name);
            string name = info.Name;
            string extension = info.Extension;
            if (madeFiles.Count > 0 && madeFiles.Contains(Path.GetFullPath(file)))
            {
                skipped?.CountMadeByScoreShaper();
                continue;
            }

            if (partTwins.Holds(file))
            {
                skipped?.CountPartMidi();
                continue;
            }

            if (!IsReadableType(extension, allowedTypes))
            {
                // Hidden and system files (desktop.ini, Thumbs.db) are never song files and are not worth a word.
                if (!IsHiddenOrSystem(info.Attributes))
                {
                    skipped?.CountOtherType(extension);
                }

                continue;
            }

            if (name.StartsWith(OfficeTempPrefix, StringComparison.Ordinal))
            {
                skipped?.CountOfficeTemp();
            }
            else if (IsSongFile(name, info.Attributes, allowedTypes))
            {
                files.Add(file);
            }
            else
            {
                skipped?.CountHidden();
            }
        }
    }

    /// <summary>
    /// Which files are songs, for a run and for the watch folder: a chosen type that is neither hidden, nor a system
    /// file, nor a Mac's companion file, nor a file a phone has deleted or not finished.
    /// </summary>
    public static bool IsSongFile(string fileName, FileAttributes attributes, HashSet<string> allowedTypes) =>
        IsReadableType(Path.GetExtension(fileName), allowedTypes) && !IsHiddenOrSystem(attributes)
        && !fileName.StartsWith(MacCompanionPrefix, StringComparison.Ordinal) && !PhoneLeftover.IsMatch(fileName);

    /// <summary>A folder of this name holds what another system has deleted, so it is never read below the songs folder.</summary>
    public static bool IsBinOfAnotherSystem(string folderName) => OtherSystemBin.IsMatch(folderName);

    /// <summary>True when the file is shown in its folder but its content is only in the cloud (OneDrive).</summary>
    public static bool IsOnlyInTheCloud(string path)
    {
        var file = new FileInfo(path);
        // A file that is not there reports every attribute, so that is asked first.
        return file.Exists && (file.Attributes & (FileAttributes.Offline | RecallOnDataAccess)) != 0;
    }

    /// <summary>The songs that can be read without a download; note says how many are left out, "" when none.</summary>
    public static List<string> LeaveOutCloudOnly(List<string> files, out string note)
    {
        var onThisPc = files.Where(file => !IsOnlyInTheCloud(file)).ToList();
        int leftOut = files.Count - onThisPc.Count;
        note = leftOut switch
        {
            0 => "",
            1 => "1 song is only in the cloud and was not read.",
            _ => $"{leftOut:N0} songs are only in the cloud and were not read.",
        };
        return onThisPc;
    }

    private static bool IsReadableType(string extension, HashSet<string> allowedTypes) =>
        allowedTypes.Contains(extension)
        || (InputFileTypes.GoesWithMidi(extension) && allowedTypes.Contains(InputFileTypes.Midi));

    private static void AddSubfolders(
        string folder, string realFolder, bool isEarlierResults, bool isInResults, HashSet<string> allowedTypes,
        Stack<(string Folder, string RealFolder)> pending, SkippedFiles? skipped)
    {
        // The folder info already holds the attributes: asked by name again, a folder whose name ends in a dot is not found.
        foreach (var info in new DirectoryInfo(folder).EnumerateDirectories())
        {
            string subfolder = Path.Combine(folder, info.Name);
            var attributes = info.Attributes;
            bool isForDragging = isInResults && info.Name.Equals(Export.DragMidi.FolderName, StringComparison.OrdinalIgnoreCase);
            if ((isEarlierResults && EarlierResults.IsOwnFolder(info.Name)) || IsBinOfAnotherSystem(info.Name) || isForDragging)
            {
                continue;
            }

            if (IsHiddenOrSystem(attributes))
            {
                // The Recycle Bin and System Volume Information of a drive have both marks, so they are never named.
                if ((attributes & FileAttributes.System) == 0 && HoldsSongFile(subfolder, allowedTypes))
                {
                    skipped?.CountHiddenFolder();
                }

                continue;
            }

            bool isLink = (attributes & FileAttributes.ReparsePoint) != 0;
            string realSubfolder = isLink ? RealPaths.Of(subfolder) : Path.Combine(realFolder, Path.GetFileName(subfolder));
            pending.Push((subfolder, realSubfolder));
        }
    }

    private static bool HoldsSongFile(string folder, HashSet<string> allowedTypes)
    {
        try
        {
            return new DirectoryInfo(folder).EnumerateFiles("*", HiddenFolderLook).Any(file => IsReadableType(file.Extension, allowedTypes));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The folder is left out either way; the folder around it was read well.
            return false;
        }
    }

    /// <summary>True when the folder is the parent folder itself or anywhere inside it.</summary>
    public static bool IsSameOrInside(string folder, string parentFolder)
    {
        string fullParent = NormalizeFolder(parentFolder);
        return fullParent.Length > 0 && NormalizeFolder(folder).StartsWith(fullParent, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsHiddenOrSystem(FileAttributes attributes) => (attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0;

    public static string NormalizeFolder(string folder)
    {
        if (string.IsNullOrWhiteSpace(folder))
        {
            return "";
        }

        // TrimEnd, because the top of a drive keeps its backslash under Path.TrimEndingDirectorySeparator and would get a second one.
        return Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
    }
}

/// <summary>Counts of the files a scan left out, so a run can tell the musician what was not read and why.</summary>
public sealed class SkippedFiles
{
    // Kinds the app can read but that are not ticked (.xml by default), by ending in lower case.
    private readonly SortedDictionary<string, int> untickedTypes = [];
    private int hidden;
    private int hiddenFolders;
    private int officeTemp;
    private int otherTypes;
    private int madeByScoreShaper;
    private int partMidi;
    // Songs of other programs, by ending in lower case.
    private readonly SortedDictionary<string, int> unreadableTypes = [];

    /// <summary>The endings of music files that ScoreShaper cannot read.</summary>
    public static IReadOnlyList<string> UnreadableMusicTypes { get; } = [".cap", ".capx", ".ptb", ".tg", ".mscz"];

    /// <summary>The name of the tick box (All settings) that reads each ending, without the endings in brackets.</summary>
    public static IReadOnlyDictionary<string, string> BoxNames { get; } = new Dictionary<string, string>
    {
        [InputFileTypes.GuitarPro7] = "Guitar Pro 7-8",
        [InputFileTypes.GuitarPro6] = "Guitar Pro 6",
        [InputFileTypes.GuitarPro5] = "Guitar Pro 5",
        [InputFileTypes.GuitarPro4] = "Guitar Pro 4",
        [InputFileTypes.GuitarPro3] = "Guitar Pro 3",
        [InputFileTypes.Midi] = "MIDI",
        [InputFileTypes.MidiLong] = "MIDI",
        [InputFileTypes.MusicXml] = "MusicXML",
        [InputFileTypes.MusicXmlCompressed] = "MusicXML",
        [InputFileTypes.MusicXmlPlain] = "MusicXML as .xml",
        [InputFileTypes.AlphaTex] = "alphaTex",
        [InputFileTypes.AlphaTexLong] = "alphaTex",
    };

    /// <summary>True when files were met that no tick box reads.</summary>
    public bool MetOtherTypes => otherTypes > 0 || unreadableTypes.Count > 0;

    /// <summary>"Not read: 2 .xml files (tick MusicXML as .xml under File types to read them).", or "" when no song file of an unticked type was met.</summary>
    public string UntickedText => untickedTypes.Count == 0 ? "" : $"Not read: {string.Join(", ", UntickedParts())}.";

    private IEnumerable<string> UntickedParts() => untickedTypes.Select(pair =>
        $"{pair.Value} {pair.Key} {(pair.Value == 1 ? "file" : "files")} (tick {BoxNames[pair.Key]} under File types to read {(pair.Value == 1 ? "it" : "them")})");

    public void CountOtherType(string extension)
    {
        string lowerCase = extension.ToLowerInvariant();
        // .rmi and .kar have no tick box of their own: the one for .mid reads them.
        lowerCase = InputFileTypes.GoesWithMidi(lowerCase) ? InputFileTypes.Midi : lowerCase;
        if (InputFileTypes.All.Contains(lowerCase))
        {
            untickedTypes[lowerCase] = untickedTypes.GetValueOrDefault(lowerCase) + 1;
            return;
        }

        if (UnreadableMusicTypes.Contains(lowerCase))
        {
            unreadableTypes[lowerCase] = unreadableTypes.GetValueOrDefault(lowerCase) + 1;
            return;
        }

        otherTypes++;
    }

    public void CountHidden() => hidden++;

    public void CountHiddenFolder() => hiddenFolders++;

    public void CountOfficeTemp() => officeTemp++;

    public void CountMadeByScoreShaper() => madeByScoreShaper++;

    public void CountPartMidi() => partMidi++;

    /// <summary>"Left out: 214 files made by ScoreShaper.", and the sentence about MIDI files of parts, or "" when there are none.</summary>
    public string MadeByScoreShaperText => string.Join(" ", new[] { MadeText, PartMidiText }.Where(sentence => sentence.Length > 0));

    private string MadeText => madeByScoreShaper == 0
        ? ""
        : $"Left out: {madeByScoreShaper:N0} {(madeByScoreShaper == 1 ? "file" : "files")} made by ScoreShaper.";

    private string PartMidiText => partMidi switch
    {
        0 => "",
        1 => "Left out: 1 MIDI file of a part that is read as a Guitar Pro file.",
        _ => $"Left out: {partMidi:N0} MIDI files of parts that are read as Guitar Pro files.",
    };

    /// <summary>"Not read: 2 .xml files (tick MusicXML as .xml under File types to read them), 1 hidden file, 5 files of other types.", or "" when nothing was left out.</summary>
    /// <param name="withExportAdvice">False when the run says already what to do with songs of other programs.</param>
    public string Describe(bool withExportAdvice = true)
    {
        var parts = UntickedParts().ToList();

        if (hidden > 0)
        {
            parts.Add($"{hidden} hidden {(hidden == 1 ? "file" : "files")}");
        }

        if (hiddenFolders > 0)
        {
            parts.Add($"{hiddenFolders} hidden {(hiddenFolders == 1 ? "folder" : "folders")}");
        }

        if (officeTemp > 0)
        {
            parts.Add($"{officeTemp} Office temp {(officeTemp == 1 ? "file" : "files")}");
        }

        parts.AddRange(unreadableTypes.Select(pair => $"{pair.Value:N0} {pair.Key} {(pair.Value == 1 ? "file" : "files")}"));

        if (otherTypes > 0)
        {
            parts.Add(otherTypes == 1 ? "1 file of another type" : $"{otherTypes} files of other types");
        }

        string notRead = parts.Count == 0 ? "" : $"Not read: {string.Join(", ", parts)}.";
        string advice = withExportAdvice && unreadableTypes.Count > 0
            ? $"Export the {Counts.Listed([.. unreadableTypes.Keys])} songs as MusicXML or MIDI first to use them."
            : "";
        return string.Join(" ", new[] { notRead, advice, MadeByScoreShaperText }.Where(sentence => sentence.Length > 0));
    }
}
