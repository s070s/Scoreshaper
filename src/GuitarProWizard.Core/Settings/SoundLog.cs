using System.Globalization;
using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.Core.Settings;

/// <summary>
/// One line per play in sound.log next to the problem logs: how many notes went out, how many came too late to play, the
/// latest one, and the play line's timing. It shows whether a slow PC cut notes. Only the newest lines are kept.
/// </summary>
public static class SoundLog
{
    public const int LinesToKeep = 200;

    /// <summary>The file is cut back to <see cref="LinesToKeep"/> lines only once it is longer than this (about twice that many lines), so a play adds one line without reading the file.</summary>
    public const long TrimAboveBytes = 40_000;
    public const string FileName = "sound.log";

    // Plays end on the window's thread and are written on pool threads, so two writes may meet.
    private static readonly object FileLock = new();

    /// <summary>The line of one play, as it is written; <paramref name="engineName"/> ("Windows", "ScoreShaper") ends it, nothing is added when it is empty.</summary>
    public static string LineOf(DateTime when, PlayReport report, double lineDelayMilliseconds, string engineName = "")
    {
        string engineText = engineName.Length == 0 ? "" : $", sound {engineName}";
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{when:yyyy-MM-dd HH:mm:ss}  notes {report.Played}, skipped late {report.SkippedLate}, most late {report.MostLateMilliseconds:0} ms, play line {lineDelayMilliseconds:0} ms later{engineText}");
    }

    /// <summary>The note of a play that had a backing audio file: the sound's delay, the audio's delay and the milliseconds of the audio's start that its delay left out (0 when the sound is the slower one), so the sync can be checked.</summary>
    public static string AudioLineOf(DateTime when, string audioName, double offsetSeconds, double engineDelayMilliseconds, double audioLatencyMilliseconds, double startCutMilliseconds) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"{when:yyyy-MM-dd HH:mm:ss}  audio {audioName}, offset {offsetSeconds:0.###} s, sound delay {engineDelayMilliseconds:0} ms, audio delay {audioLatencyMilliseconds:0} ms, start cut by {startCutMilliseconds:0.0} ms");

    /// <summary>Adds a line about the audio of one play in the folder; never throws.</summary>
    public static void WriteAudio(string folder, string line) => Append(folder, line);

    /// <summary>Adds the line of one play in the folder (nothing for a play without notes); never throws.</summary>
    public static void Write(string folder, PlayReport report, double lineDelayMilliseconds, string engineName = "")
    {
        if (report.IsEmpty)
        {
            return;
        }

        Append(folder, LineOf(DateTime.Now, report, lineDelayMilliseconds, engineName));
    }

    private static void Append(string folder, string line)
    {
        try
        {
            lock (FileLock)
            {
                Directory.CreateDirectory(folder);
                string path = Path.Combine(folder, FileName);
                File.AppendAllText(path, line + Environment.NewLine);
                if (new FileInfo(path).Length > TrimAboveBytes)
                {
                    string[] lines = File.ReadAllLines(path);
                    File.WriteAllLines(path, lines.Skip(Math.Max(0, lines.Length - LinesToKeep)));
                }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The log is a help, not a must: a full or read-only disk must not stop the sound.
        }
    }
}
