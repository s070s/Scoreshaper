using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Loading;

/// <summary>Finds the Guitar Pro files to process (spec section 4).</summary>
public static class SourceScanner
{
    private const string OfficeTempPrefix = "~$";

    /// <summary>Folders that cannot be opened are skipped and added to unreadableFolders, so one locked folder never stops a run.</summary>
    public static List<string> Scan(InputSettings input, string outputFolder, List<string>? unreadableFolders = null)
    {
        var files = new List<string>();
        if (!Directory.Exists(input.InputFolder))
        {
            return files;
        }

        var allowedTypes = new HashSet<string>(input.FileTypes, StringComparer.OrdinalIgnoreCase);
        // A folder shortcut (junction or link) can point back up; each real folder is read once, so songs never repeat.
        var visitedFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var pending = new Stack<string>();
        pending.Push(input.InputFolder);
        while (pending.Count > 0)
        {
            string folder = pending.Pop();
            // The output folder (and its _reports folder inside it) is never read as input.
            if (IsSameOrInside(folder, outputFolder))
            {
                continue;
            }

            try
            {
                if (!visitedFolders.Add(RealFolder(folder)))
                {
                    continue;
                }

                AddMatchingFiles(folder, allowedTypes, files);
                if (input.IncludeSubfolders)
                {
                    AddSubfolders(folder, pending);
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                unreadableFolders?.Add(folder);
            }
        }

        files.Sort(StringComparer.OrdinalIgnoreCase);
        return files;
    }

    private static void AddMatchingFiles(string folder, HashSet<string> allowedTypes, List<string> files)
    {
        foreach (string file in Directory.GetFiles(folder))
        {
            string name = Path.GetFileName(file);
            bool isWanted = allowedTypes.Contains(Path.GetExtension(file))
                && !name.StartsWith(OfficeTempPrefix, StringComparison.Ordinal)
                && !IsHiddenOrSystem(file);
            if (isWanted)
            {
                files.Add(file);
            }
        }
    }

    private static void AddSubfolders(string folder, Stack<string> pending)
    {
        foreach (string subfolder in Directory.GetDirectories(folder))
        {
            if (!IsHiddenOrSystem(subfolder))
            {
                pending.Push(subfolder);
            }
        }
    }

    /// <summary>The folder a shortcut points to, or the folder itself.</summary>
    private static string RealFolder(string folder)
    {
        var target = new DirectoryInfo(folder).ResolveLinkTarget(returnFinalTarget: true);
        return NormalizeFolder(target?.FullName ?? folder);
    }

    /// <summary>True when the folder is the parent folder itself or anywhere inside it.</summary>
    public static bool IsSameOrInside(string folder, string parentFolder)
    {
        string fullParent = NormalizeFolder(parentFolder);
        return fullParent.Length > 0 && NormalizeFolder(folder).StartsWith(fullParent, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsHiddenOrSystem(string path)
    {
        var attributes = File.GetAttributes(path);
        return (attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0;
    }

    public static string NormalizeFolder(string folder)
    {
        if (string.IsNullOrWhiteSpace(folder))
        {
            return "";
        }

        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)) + Path.DirectorySeparatorChar;
    }
}
