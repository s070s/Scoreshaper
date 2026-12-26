using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// The path Windows itself has for a file or folder: every link on the way followed, also links, substituted and network drive letters and short names.
/// Two ways to one folder then read the same.
/// </summary>
public static class RealPaths
{
    private const uint ShareAll = 0x7; // read, write, delete: asking for the name never disturbs anyone
    private const uint OpenExisting = 3;
    private const uint BackupSemantics = 0x02000000; // needed to open a folder
    private const int LongestPath = 32_768;
    private const string LongPathPrefix = @"\\?\";
    private const string LongSharePrefix = @"\\?\UNC\";

    private static readonly AsyncLocal<Func<string, string>?> HandedIn = new();

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFile(
        string path, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetFinalPathNameByHandle(SafeFileHandle handle, [Out] char[] path, uint size, uint flags);

    /// <summary>
    /// The real path; for a path that does not exist yet, that of its nearest existing folder with the rest behind it. The written full path when Windows
    /// cannot say, "" for a blank path.
    /// </summary>
    public static string Of(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return "";
        }

        string full = Path.GetFullPath(path);
        if (HandedIn.Value is { } translate)
        {
            string answer = translate(full);
            return answer.Length == 0 ? full : answer;
        }

        string existing = Path.TrimEndingDirectorySeparator(full);
        var notThereYet = new Stack<string>();
        while (!Path.Exists(existing) && Path.GetDirectoryName(existing) is { } parent)
        {
            notThereYet.Push(Path.GetFileName(existing));
            existing = parent;
        }

        string real = AskWindows(existing);
        return real.Length == 0 ? full : notThereYet.Aggregate(real, Path.Combine);
    }

    /// <summary>
    /// For tests, which cannot connect a network drive: the handed-in function answers in place of Windows ("" where Windows could not say) on this
    /// flow of work, until the result is disposed.
    /// </summary>
    public static IDisposable AskInstead(Func<string, string> translate)
    {
        HandedIn.Value = translate;
        return new HandedInEnd();
    }

    private sealed class HandedInEnd : IDisposable
    {
        public void Dispose() => HandedIn.Value = null;
    }

    private static string AskWindows(string path)
    {
        using var handle = CreateFile(path, 0, ShareAll, IntPtr.Zero, OpenExisting, BackupSemantics, IntPtr.Zero);
        if (handle.IsInvalid)
        {
            return "";
        }

        var buffer = new char[LongestPath];
        uint length = GetFinalPathNameByHandle(handle, buffer, LongestPath, 0);
        return length == 0 || length >= LongestPath ? "" : WithoutPrefix(new string(buffer, 0, (int)length));
    }

    private static string WithoutPrefix(string path)
    {
        if (path.StartsWith(LongSharePrefix, StringComparison.Ordinal))
        {
            return @"\\" + path[LongSharePrefix.Length..];
        }

        return path.StartsWith(LongPathPrefix, StringComparison.Ordinal) ? path[LongPathPrefix.Length..] : path;
    }
}
