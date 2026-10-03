using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Loading;

/// <summary>Finds the Guitar Pro files to process (spec section 4).</summary>
public static class SourceScanner
{
    private const string OfficeTempPrefix = "~$";

    public static List<string> Scan(InputSettings input, string outputFolder)
    {
        var files = new List<string>();
        if (!Directory.Exists(input.InputFolder))
        {
            return files;
        }

        var allowedTypes = new HashSet<string>(input.FileTypes, StringComparer.OrdinalIgnoreCase);
        string fullOutputFolder = NormalizeFolder(outputFolder);
        var pending = new Stack<string>();
        pending.Push(input.InputFolder);
        while (pending.Count > 0)
        {
            string folder = pending.Pop();
            if (IsSkippedFolder(folder, fullOutputFolder))
            {
                continue;
            }

            AddMatchingFiles(folder, allowedTypes, files);
            if (!input.IncludeSubfolders)
            {
                continue;
            }

            foreach (string subfolder in Directory.GetDirectories(folder))
            {
                if (!IsHiddenOrSystem(subfolder))
                {
                    pending.Push(subfolder);
                }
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

    private static bool IsSkippedFolder(string folder, string fullOutputFolder)
    {
        if (fullOutputFolder.Length == 0)
        {
            return false;
        }

        // The output folder (and its _reports folder inside it) is never read as input.
        string fullFolder = NormalizeFolder(folder);
        return fullFolder.StartsWith(fullOutputFolder, StringComparison.OrdinalIgnoreCase);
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
