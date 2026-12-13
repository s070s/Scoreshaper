using System.Diagnostics;
using System.Globalization;

namespace GuitarProWizard.Core.Settings;

/// <summary>
/// Timing lines for performance work in perf.log next to the problem logs: startup marks, Editor input to screen,
/// Play to the first note, UI freezes and memory. Off unless the environment variable SCORESHAPER_PERF is 1; when off,
/// every call returns at once and nothing is measured or written.
/// </summary>
public static class PerfLog
{
    public const string SwitchVariable = "SCORESHAPER_PERF";
    public const string SwitchOnValue = "1";
    public const string FileName = "perf.log";

    /// <summary>A UI thread that does not answer for longer than this is a freeze (owner budget 2026-12-11).</summary>
    public const double FreezeMilliseconds = 100;

    public const string StartupKind = "startup";
    public const string InputKind = "input";
    public const string PlayKind = "play";
    public const string FreezeKind = "freeze";
    public const string GarbageKind = "gc";
    public const string LoadKind = "load";
    public const string MemoryKind = "memory";
    public const string RollKind = "roll";
    public const string BackupKind = "backup";

    private const double BytesPerMegabyte = 1024 * 1024;

    private static readonly Lock WriteLock = new();
    private static readonly HashSet<string> StartupMarksWritten = [];

    // Stopwatch time of the last Play request and what it was; 0 when no first note is awaited.
    private static long playRequestedAt;
    private static string playRequestName = "";
    private static volatile string lastActivity = "";

    public static bool IsOn { get; private set; } = Environment.GetEnvironmentVariable(SwitchVariable) == SwitchOnValue;

    public static string Folder { get; private set; } = CrashLog.Folder;

    /// <summary>The last input or command a probe saw: the hint a freeze line names.</summary>
    public static string LastActivity => lastActivity;

    /// <summary>Turns the log on or off and sets its folder (tests; the app reads the environment variable).</summary>
    public static void Configure(bool isOn, string folder)
    {
        lock (WriteLock)
        {
            IsOn = isOn;
            Folder = folder;
            StartupMarksWritten.Clear();
            playRequestedAt = 0;
        }
    }

    /// <summary>The line of one measurement, as it is written; memory only on startup and memory lines.</summary>
    public static string LineOf(DateTime when, string kind, string what, double milliseconds, string memory = "") => string.Create(
        CultureInfo.InvariantCulture,
        $"{when:yyyy-MM-dd HH:mm:ss.fff}  {kind,-7}  {milliseconds,8:0.0} ms  {what}{(memory.Length > 0 ? "  " + memory : "")}");

    /// <summary>Writes one timing line.</summary>
    public static void Write(string kind, string what, double milliseconds)
    {
        if (!IsOn)
        {
            return;
        }

        Append(LineOf(DateTime.Now, kind, what, milliseconds));
    }

    /// <summary>Runs the action and writes how long it took; when the log is off it only runs the action (BR-GF25, the roll's open, scroll, drag and edit probes).</summary>
    public static void Time(string kind, string what, Action action)
    {
        if (!IsOn)
        {
            action();
            return;
        }

        long started = Stopwatch.GetTimestamp();
        try
        {
            action();
        }
        finally
        {
            Write(kind, what, Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        }
    }

    /// <summary>Notes what the user just did, so a freeze right after it names it.</summary>
    public static void Activity(string what)
    {
        if (IsOn)
        {
            lastActivity = what;
        }
    }

    /// <summary>Time since the process started, with memory; each mark is written once per run.</summary>
    public static void StartupMark(string what)
    {
        if (!IsOn)
        {
            return;
        }

        lock (WriteLock)
        {
            if (!StartupMarksWritten.Add(what))
            {
                return;
            }
        }

        double sinceStart = (DateTime.Now - Process.GetCurrentProcess().StartTime).TotalMilliseconds;
        Append(LineOf(DateTime.Now, StartupKind, what, sinceStart, MemoryText()));
    }

    /// <summary>The memory in use now.</summary>
    public static void MemoryMark(string what)
    {
        if (!IsOn)
        {
            return;
        }

        Append(LineOf(DateTime.Now, MemoryKind, what, 0, MemoryText()));
    }

    /// <summary>
    /// The memory still in use after a full collection: what is kept alive, not what waits for the collector (a song closed and opened
    /// again and again must not keep growing this). The collection blocks the caller, so it is made only when the log is on.
    /// </summary>
    public static void LiveMemoryMark(string what)
    {
        if (!IsOn)
        {
            return;
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        Append(LineOf(DateTime.Now, MemoryKind, what, 0, MemoryText()));
    }

    /// <summary>A Play command (or a typed note) starts: the next note sent gives the Play-to-note time.</summary>
    public static void PlayRequested(string what)
    {
        if (!IsOn)
        {
            return;
        }

        lock (WriteLock)
        {
            playRequestName = what;
            playRequestedAt = Stopwatch.GetTimestamp();
        }

        lastActivity = what;
    }

    /// <summary>A note-on went out to the sound device; the first one after a Play request is written.</summary>
    public static void NoteOnSent()
    {
        if (!IsOn)
        {
            return;
        }

        string what;
        long requestedAt;
        lock (WriteLock)
        {
            if (playRequestedAt == 0)
            {
                return;
            }

            requestedAt = playRequestedAt;
            what = playRequestName;
            playRequestedAt = 0;
        }

        Write(PlayKind, what + " to first note-on", Stopwatch.GetElapsedTime(requestedAt).TotalMilliseconds);
    }

    private static string MemoryText() => string.Create(
        CultureInfo.InvariantCulture,
        $"working set {Environment.WorkingSet / BytesPerMegabyte:0} MB, managed heap {GC.GetTotalMemory(false) / BytesPerMegabyte:0} MB");

    /// <summary>Adds one line; never throws (the log is a help and must not stop the app).</summary>
    private static void Append(string line)
    {
        lock (WriteLock)
        {
            try
            {
                Directory.CreateDirectory(Folder);
                File.AppendAllText(Path.Combine(Folder, FileName), line + Environment.NewLine);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // A full or read-only disk loses the line, nothing more.
            }
        }
    }
}
