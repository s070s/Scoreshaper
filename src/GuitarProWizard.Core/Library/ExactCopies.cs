using System.Runtime.InteropServices;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;

namespace GuitarProWizard.Core.Library;

/// <summary>
/// Finds files that are exact copies (every byte the same). Files are grouped by size, then by SHA-256, and every
/// candidate is finally compared byte by byte, so only true copies are reported. In each group a file that is saved already
/// is the original, else the one with the shortest name (then the oldest, then the first in path order); the others are its copies.
/// </summary>
public static class ExactCopies
{
    /// <summary>Copy path → the original it copies. Files that cannot be read are left out.</summary>
    /// <param name="savedFiles">Files an earlier run has saved results for; one of them stays before a file without.</param>
    public static Dictionary<string, string> Find(
        IReadOnlyList<string> sortedFiles, IReadOnlySet<string>? savedFiles = null, CancellationToken cancel = default)
    {
        var copies = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        // Files without content are left out: a failed download is told that it is empty, not that it is a copy.
        var sameSize = sortedFiles.GroupBy(file =>
        {
            cancel.ThrowIfCancellationRequested();
            return SizeOrMinusOne(file);
        }).Where(group => group.Key > 0 && group.Count() > 1);
        foreach (var sizeGroup in sameSize)
        {
            var sameHash = sizeGroup.GroupBy(file =>
            {
                cancel.ThrowIfCancellationRequested();
                return FileSum.OfFile(file);
            }).Where(group => group.Key.Length > 0 && group.Count() > 1);
            foreach (var hashGroup in sameHash)
            {
                AddConfirmedCopies(hashGroup.ToList(), savedFiles, copies, cancel);
            }
        }

        return copies;
    }

    private static void AddConfirmedCopies(
        List<string> files, IReadOnlySet<string>? savedFiles, Dictionary<string, string> copies, CancellationToken cancel)
    {
        // Each group holds files with exactly the same bytes (confirmed by comparing them with the group's first file).
        var groups = new List<List<string>>();
        foreach (string file in files)
        {
            cancel.ThrowIfCancellationRequested();
            var group = groups.FirstOrDefault(candidate => SameBytes(candidate[0], file));
            if (group == null)
            {
                groups.Add([file]);
            }
            else
            {
                group.Add(file);
            }
        }

        foreach (var sameBytes in groups.Where(candidate => candidate.Count > 1))
        {
            // One file reached under two names is no copy of itself: moving "the copy" would move the only file.
            var group = sameBytes.DistinctBy(RealPaths.Of, StringComparer.OrdinalIgnoreCase).ToList();
            string original = KeptFile(group, savedFiles);
            foreach (string file in group.Where(candidate => candidate != original))
            {
                copies[file] = original;
            }
        }
    }

    /// <summary>
    /// The file that stays: one that is saved already, else the shortest file name ("Alpha.atex", not "Alpha copy.atex"), then the oldest,
    /// then the first by path.
    /// </summary>
    private static string KeptFile(List<string> group, IReadOnlySet<string>? savedFiles) =>
        group.OrderByDescending(file => savedFiles?.Contains(file) == true)
            .ThenBy(file => Path.GetFileName(file).Length)
            .ThenBy(File.GetCreationTimeUtc)
            .ThenBy(File.GetLastWriteTimeUtc)
            .ThenBy(file => file, StringComparer.OrdinalIgnoreCase)
            .First();

    private static long SizeOrMinusOne(string file)
    {
        try
        {
            return new FileInfo(file).Length;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return -1;
        }
    }

    private static bool SameBytes(string first, string second)
    {
        try
        {
            return File.ReadAllBytes(first).AsSpan().SequenceEqual(File.ReadAllBytes(second));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}

/// <summary>
/// Moves a file to the Windows Recycle Bin, so it can be restored from there. USB sticks, memory cards and network
/// drives have no Recycle Bin (Windows would delete the file for good), so files there are left in place.
/// </summary>
public static class RecycleBin
{
    private const uint DeleteOperation = 0x0003; // FO_DELETE; with AllowUndo the file goes to the Recycle Bin
    private const ushort AllowUndo = 0x0040; // FOF_ALLOWUNDO: to the Recycle Bin, not deleted for good
    private const ushort NoConfirmation = 0x0010; // FOF_NOCONFIRMATION
    private const ushort Silent = 0x0004; // FOF_SILENT: no progress window
    private const ushort NoErrorWindow = 0x0400; // FOF_NOERRORUI
    private const ushort WarnBeforeDeleting = 0x4000; // FOF_WANTNUKEWARNING: asks before a file would be deleted for good

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct FileOperation
    {
        public IntPtr Window;
        public uint Operation;
        public string From;
        public string? To;
        public ushort Flags;
        [MarshalAs(UnmanagedType.Bool)] public bool AnyOperationsAborted;
        public IntPtr NameMappings;
        public string? ProgressTitle;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHFileOperation(ref FileOperation operation);

    /// <summary>"" when the file is in the Recycle Bin, otherwise why it could not be moved.</summary>
    public static string Move(string path)
    {
        if (!File.Exists(path))
        {
            return "The file no longer exists.";
        }

        if (!HasRecycleBin(path))
        {
            return "This drive has no Recycle Bin (USB, memory card or network drive), so the file was left in place.";
        }

        // The list of paths ends with two zero characters.
        var operation = new FileOperation
        {
            Operation = DeleteOperation,
            From = Path.GetFullPath(path) + "\0\0",
            Flags = (ushort)(AllowUndo | NoConfirmation | Silent | NoErrorWindow | WarnBeforeDeleting),
        };
        int result = SHFileOperation(ref operation);
        if (result != 0 || operation.AnyOperationsAborted || File.Exists(path))
        {
            return $"Windows could not move it to the Recycle Bin (error {result}).";
        }

        return "";
    }

    /// <summary>
    /// Moves many files to the Recycle Bin in one Windows call (one call per file costs tens of milliseconds each). "" when every
    /// file is in the Recycle Bin, otherwise why not; some files may have been moved then, so the caller looks at each file again.
    /// </summary>
    public static string MoveMany(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0)
        {
            return "";
        }

        if (!HasRecycleBin(paths[0]))
        {
            return "This drive has no Recycle Bin (USB, memory card or network drive), so the files were left in place.";
        }

        // The list of paths is separated by zero characters and ends with two.
        var operation = new FileOperation
        {
            Operation = DeleteOperation,
            From = string.Join('\0', paths.Select(Path.GetFullPath)) + "\0\0",
            Flags = (ushort)(AllowUndo | NoConfirmation | Silent | NoErrorWindow | WarnBeforeDeleting),
        };
        int result = SHFileOperation(ref operation);
        if (result != 0 || operation.AnyOperationsAborted || paths.Any(File.Exists))
        {
            return $"Windows could not move all of them to the Recycle Bin (error {result}).";
        }

        return "";
    }

    /// <summary>Only fixed drives (inside the PC) have a Recycle Bin; network paths (\\server\share) never do.</summary>
    public static bool HasRecycleBin(string path)
    {
        try
        {
            // The drive the path really leads to: a linked folder may lie on a stick or a network drive.
            string? drive = DiskSpace.DriveToAsk(path);
            return drive != null && new DriveInfo(drive).DriveType == DriveType.Fixed;
        }
        catch (Exception error) when (error is ArgumentException or IOException)
        {
            return false;
        }
    }
}
