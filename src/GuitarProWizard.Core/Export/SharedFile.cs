namespace GuitarProWizard.Core.Export;

/// <summary>Files that several runs or windows use at the same time.</summary>
internal static class SharedFile
{
    private const string LockEnding = ".lock";
    private const int TriesWhileInUse = 50;
    private static readonly TimeSpan PauseBetweenTries = TimeSpan.FromMilliseconds(100);

    /// <summary>Holds the file for the caller alone until the result is disposed; the lock file beside it goes away with it.</summary>
    public static FileStream Lock(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        return WhenFree(() => new FileStream(path + LockEnding, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose));
    }

    /// <summary>Tries again for a few seconds while another program has the file; the last problem goes to the caller.</summary>
    public static T WhenFree<T>(Func<T> open)
    {
        for (int attempt = 1; attempt < TriesWhileInUse; attempt++)
        {
            try
            {
                return open();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(PauseBetweenTries);
            }
        }

        return open();
    }
}
