using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using GuitarProWizard.Core.Export;

namespace GuitarProWizard.Core.Settings;

/// <summary>
/// Saves the full details of an unexpected problem in %LocalAppData%\ScoreShaper\logs, so it can be found and fixed
/// later even when the message on screen was short. Only the newest logs are kept.
/// </summary>
public static class CrashLog
{
    public const int LogsToKeep = 20;
    private const string LogsFolderName = "logs";
    private const string FilePrefix = "problem-";
    private const string LastStartFileName = "last-start.txt";

    /// <summary>The "where" of a log written when a background problem ends the app; the next start looks for it.</summary>
    public const string BackgroundCloseWhere = "background work (the app had to close)";

    public static string Folder { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), ProductInfo.Name, LogsFolderName);

    /// <summary>
    /// The folder as the support details name it: "%LocalAppData%\ScoreShaper\logs" instead of a path that holds the
    /// Windows user name, because support details are pasted into public comments. Other folders stay as they are.
    /// </summary>
    public static string FolderForSupport(string folder)
    {
        const string LocalAppDataName = "%LocalAppData%";
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (localAppData.Length == 0 || !folder.StartsWith(localAppData, StringComparison.OrdinalIgnoreCase))
        {
            return folder;
        }

        return LocalAppDataName + folder[localAppData.Length..];
    }

    /// <summary>
    /// Replaces the Windows profile folder (which holds the user name) with "%UserProfile%", because the details are copied to be pasted
    /// into comments. Other text stays as it is.
    /// </summary>
    public static string HideUserFolder(string text) =>
        HideUserFolder(text, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));

    public static string HideUserFolder(string text, string userProfile)
    {
        const string UserProfileName = "%UserProfile%";
        return userProfile.Length == 0 ? text : text.Replace(userProfile, UserProfileName, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// At start: the path of the newest problem log when it is newer than the last start and says the app had to close, else "".
    /// Marks this start, so the same log is reported once; never throws.
    /// </summary>
    public static string TakeUnseenCloseLog() => TakeUnseenCloseLog(Folder);

    public static string TakeUnseenCloseLog(string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
            string markerPath = Path.Combine(folder, LastStartFileName);
            DateTime lastStart = File.Exists(markerPath) ? File.GetLastWriteTimeUtc(markerPath) : DateTime.MinValue;
            string newestLog = Directory.GetFiles(folder, FilePrefix + "*.txt").Order(StringComparer.Ordinal).LastOrDefault() ?? "";
            SafeFile.WriteAllText(markerPath, DateTime.Now.ToString("O", CultureInfo.InvariantCulture), new UTF8Encoding(false));
            bool isUnseenClose = newestLog.Length > 0
                && File.GetLastWriteTimeUtc(newestLog) > lastStart
                && File.ReadLines(newestLog).Take(3).Any(line => line.Contains(BackgroundCloseWhere, StringComparison.Ordinal));
            return isUnseenClose ? newestLog : "";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return "";
        }
    }

    /// <summary>Writes one log and returns its path, or "" when it could not be saved; never throws.</summary>
    public static string Write(Exception problem, string where)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            string time = DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss-fff", CultureInfo.InvariantCulture);
            string path = Path.Combine(Folder, $"{FilePrefix}{time}.txt");
            SafeFile.WriteAllText(path, Describe(problem, where), new UTF8Encoding(false));
            RemoveOldLogs();
            return path;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The log is a help, not a must: a full or read-only disk must not cause a second problem.
            return "";
        }
    }

    /// <summary>The text "Copy details" puts on the clipboard: the whole log (the Windows profile folder hidden), or a plain sentence when there is none; never throws.</summary>
    public static string ReadForSupport(string logPath)
    {
        if (logPath.Length == 0)
        {
            return "The problem log could not be saved.";
        }

        try
        {
            return HideUserFolder(File.ReadAllText(logPath));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return "The problem log could not be read.";
        }
    }

    private static string Describe(Exception problem, string where)
    {
        var text = new StringBuilder();
        text.AppendLine(CultureInfo.InvariantCulture, $"Time: {DateTime.Now:O}");
        text.AppendLine(CultureInfo.InvariantCulture, $"Where: {where}");
        text.AppendLine(CultureInfo.InvariantCulture, $"{ProductInfo.Name}: {AppVersion()}");
        text.AppendLine(CultureInfo.InvariantCulture, $"Windows: {RuntimeInformation.OSDescription} ({RuntimeInformation.OSArchitecture})");
        text.AppendLine(CultureInfo.InvariantCulture, $".NET: {RuntimeInformation.FrameworkDescription}");
        text.AppendLine();
        text.AppendLine(problem.ToString());
        return text.ToString();
    }

    private static string AppVersion() =>
        Assembly.GetEntryAssembly()?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";

    /// <summary>Whether the folder holds a problem log. The start mark and the sound log that lie beside them are none.</summary>
    public static bool HasProblemLogs(string folder)
    {
        try
        {
            return Directory.Exists(folder) && Directory.EnumerateFiles(folder, FilePrefix + "*.txt").Any();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Tidying never throws, so the log just saved is named even when an old one cannot be removed.</summary>
    private static void RemoveOldLogs()
    {
        foreach (string oldLog in OldLogs())
        {
            TryRemove(oldLog);
        }
    }

    private static List<string> OldLogs()
    {
        try
        {
            // The names hold the time, so sorting by name sorts by age.
            return Directory.GetFiles(Folder, FilePrefix + "*.txt").Order(StringComparer.Ordinal).SkipLast(LogsToKeep).ToList();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private static void TryRemove(string oldLog)
    {
        try
        {
            File.Delete(oldLog);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // A read-only or open log stays; the next problem tries again.
        }
    }
}
