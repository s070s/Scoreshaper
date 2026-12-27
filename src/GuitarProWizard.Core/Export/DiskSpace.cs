namespace GuitarProWizard.Core.Export;

/// <summary>Checks before Process that the save drive has room, so a full drive gives one clear message instead of many failed songs.</summary>
public static class DiskSpace
{
    /// <summary>Room for thousands of song files and the report; below this a big run would fail part way.</summary>
    public const long LeastFreeBytes = 100L * 1024 * 1024;

    /// <summary>A plain message when the save folder's drive is nearly full, otherwise "".</summary>
    public static string ProblemFor(string outputFolder)
    {
        long? freeBytes = FreeBytes(outputFolder);
        if (freeBytes == null || freeBytes >= LeastFreeBytes)
        {
            return "";
        }

        long freeMegabytes = freeBytes.Value / (1024 * 1024);
        return $"The drive of the save folder is nearly full ({freeMegabytes} MB free). " +
            $"Free up at least {LeastFreeBytes / (1024 * 1024)} MB or choose another save folder, {Batch.CommandLineNotices.RunAgainAdvice.App}";
    }

    /// <summary>Free bytes on the folder's drive, or null when it cannot be told (network paths, missing drives).</summary>
    private static long? FreeBytes(string folder)
    {
        try
        {
            string? root = Path.GetPathRoot(Path.GetFullPath(folder));
            bool isNetworkPath = root == null || root.StartsWith(@"\\", StringComparison.Ordinal);
            if (isNetworkPath)
            {
                return null;
            }

            var drive = new DriveInfo(root!);
            return drive.IsReady ? drive.AvailableFreeSpace : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // Not knowing is no reason to stop: the run reports any file that cannot be saved.
            return null;
        }
    }
}
