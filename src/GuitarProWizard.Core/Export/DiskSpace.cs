using GuitarProWizard.Core.Loading;

namespace GuitarProWizard.Core.Export;

public enum DiskSpaceAnswer
{
    Fine,
    Ask,
    Refuse,
}

/// <summary>What the free space of the save drive means for a run, with the sentence that says so ("" when all is fine).</summary>
public sealed record DiskSpaceCheck(DiskSpaceAnswer Answer, string Sentence);

/// <summary>Checks before Process that the save drive has room, so a full drive gives one clear message instead of many failed songs.</summary>
public static class DiskSpace
{
    private const long BytesPerMegabyte = 1024 * 1024;

    /// <summary>Room for thousands of song files and the report; below this a big run may fail part way, so the person is asked.</summary>
    public const long LeastFreeForBigRunBytes = 100 * BytesPerMegabyte;

    /// <summary>Below this not even a small run starts.</summary>
    public const long LeastFreeBytes = 10 * BytesPerMegabyte;

    /// <summary>A plain message when the save folder's drive is too full for any run, otherwise "".</summary>
    public static string ProblemFor(string outputFolder)
    {
        var check = Of(FreeBytes(outputFolder));
        return check.Answer == DiskSpaceAnswer.Refuse ? check.Sentence : "";
    }

    /// <summary>Unknown free space (null) is fine: the run reports any file that cannot be saved.</summary>
    public static DiskSpaceCheck Of(long? freeBytes)
    {
        if (freeBytes == null || freeBytes >= LeastFreeForBigRunBytes)
        {
            return new(DiskSpaceAnswer.Fine, "");
        }

        string full = $"The drive of the save folder is nearly full ({freeBytes.Value / BytesPerMegabyte} MB free).";
        return freeBytes >= LeastFreeBytes
            ? new(DiskSpaceAnswer.Ask, $"{full} A run over many songs may not fit.")
            : new(DiskSpaceAnswer.Refuse,
                $"{full} Free up at least {LeastFreeBytes / BytesPerMegabyte} MB or choose another save folder, {Batch.CommandLineNotices.RunAgainAdvice.App}");
    }

    /// <summary>False when the run must not start: see the other overload.</summary>
    public static bool MayGoOn(string outputFolder, Func<string, bool>? ask, Action<string> log) => MayGoOn(Of(FreeBytes(outputFolder)), ask, log);

    /// <summary>
    /// Low space is a question for the person. <paramref name="ask"/> is null when nobody may be at the PC (watch folder, command line):
    /// then one line goes into the log and the run goes on.
    /// </summary>
    public static bool MayGoOn(DiskSpaceCheck check, Func<string, bool>? ask, Action<string> log)
    {
        if (check.Answer != DiskSpaceAnswer.Ask)
        {
            return check.Answer == DiskSpaceAnswer.Fine;
        }

        if (ask != null)
        {
            return ask(check.Sentence);
        }

        log(check.Sentence);
        return true;
    }

    /// <summary>
    /// The drive to ask about a folder: the one the folder really leads to, links followed (a folder that is not there yet goes by its nearest
    /// parent). Null for a network place, whose server is not asked.
    /// </summary>
    internal static string? DriveToAsk(string folder)
    {
        string written = Path.GetFullPath(folder);
        if (IsNetworkPath(written))
        {
            return null;
        }

        string? root = Path.GetPathRoot(RealPaths.Of(written));
        return root == null || IsNetworkPath(root) ? null : root;
    }

    private static bool IsNetworkPath(string path) => path.StartsWith(@"\\", StringComparison.Ordinal);

    /// <summary>Free bytes on the folder's drive, or null when it cannot be told (network paths, missing drives).</summary>
    internal static long? FreeBytes(string folder)
    {
        try
        {
            string? root = DriveToAsk(folder);
            if (root == null)
            {
                return null;
            }

            var drive = new DriveInfo(root);
            return drive.IsReady ? drive.AvailableFreeSpace : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // Not knowing is no reason to stop: the run reports any file that cannot be saved.
            return null;
        }
    }
}
