using GuitarProWizard.Core.Loading;

namespace GuitarProWizard.Core.Help;

/// <summary>
/// Turns an exception into a plain sentence that says what went wrong and what to do next, instead of passing on
/// Windows' own error text (which may hold a full path, English technical words or the Windows language).
/// </summary>
public static class ErrorText
{
    /// <summary>The next step for a problem that is not a file or folder problem (a reader or writer failure).</summary>
    public const string TryAgainOrSupport = "Try again; if it happens again, write to me through Help > Support and say what you did.";

    /// <summary>The next step for a failed write into a folder the person chose.</summary>
    public const string TryAgainOrChooseFolder = "Try again or choose another folder.";

    /// <summary>The key of <see cref="Exception.Data"/> where a writer leaves the path of the file it could not write, so the sentence can name the file.</summary>
    public const string PathKey = "Path";

    private const string InUse = "it is read-only or open in another program. Close it in the other program, then try again.";
    private const int DiskFullCode = 0x70; // ERROR_DISK_FULL
    private const int HandleDiskFullCode = 0x27; // ERROR_HANDLE_DISK_FULL
    private const int SharingViolationCode = 32; // ERROR_SHARING_VIOLATION
    private const int LockViolationCode = 33; // ERROR_LOCK_VIOLATION
    private const int NotReadyCode = 21; // ERROR_NOT_READY
    private const int DeviceGoneCode = 55; // ERROR_DEV_NOT_EXIST
    private const int DeviceNotConnectedCode = 1167; // ERROR_DEVICE_NOT_CONNECTED
    private const int WindowsErrorMask = 0xFFFF;

    /// <summary>"The song could not be written: it is read-only or open in another program. Close it in the other program, then try again."</summary>
    public static string Describe(Exception error, string whatFailed, string nextStepWhenUnknown) =>
        $"{whatFailed}{NamedFile(error)}: {Reason(error, nextStepWhenUnknown)}";

    /// <summary>
    /// The reason and the next step, for a message that has its own start. A plain sentence of our own checks
    /// (an InvalidDataException thrown by ScoreShaper) is kept as it is; anything unknown becomes a general sentence.
    /// </summary>
    public static string Reason(Exception error, string nextStepWhenUnknown)
    {
        int code = error.HResult & WindowsErrorMask;
        return error switch
        {
            InvalidDataException when ReadFailures.IsFromScoreShaper(error) => error.Message,
            _ when IsDiskFull(error) => "the disk is full. Free up some space, then try again.",
            _ when code is SharingViolationCode or LockViolationCode => InUse,
            UnauthorizedAccessException => InUse,
            _ when IsDriveMissing(error) => "the folder or drive is not there any more. Check that it is connected, or choose another folder.",
            FileNotFoundException => "the file is not there any more. Check that it was not moved or deleted, then try again.",
            PathTooLongException => "the path is too long. Choose a folder with a shorter path.",
            _ => $"an unexpected problem. {nextStepWhenUnknown}",
        };
    }

    /// <summary>True when no further file can be written either: the disk is full, or the drive or folder is gone.</summary>
    public static bool IsFullDiskOrMissingDrive(Exception error) => IsDiskFull(error) || IsDriveMissing(error);

    private static bool IsDiskFull(Exception error) => (error.HResult & WindowsErrorMask) is DiskFullCode or HandleDiskFullCode;

    private static bool IsDriveMissing(Exception error) => error is DirectoryNotFoundException or DriveNotFoundException
        || (error is IOException && (error.HResult & WindowsErrorMask) is NotReadyCode or DeviceGoneCode or DeviceNotConnectedCode);

    private static string NamedFile(Exception error) =>
        error.Data[PathKey] is string path && path.Length > 0 ? $" ({Path.GetFileName(path)})" : "";

    /// <summary>The technical text of the error, for log.txt only; it never goes into a message the musician reads.</summary>
    public static string Details(Exception error) => error.GetBaseException().Message;
}
