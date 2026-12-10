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
    public const string FileName = "sound.log";

    /// <summary>The line of one play, as it is written.</summary>
    public static string LineOf(DateTime when, PlayReport report, double lineDelayMilliseconds) => string.Create(
        CultureInfo.InvariantCulture,
        $"{when:yyyy-MM-dd HH:mm:ss}  notes {report.Played}, skipped late {report.SkippedLate}, most late {report.MostLateMilliseconds:0} ms, play line {lineDelayMilliseconds:0} ms later");

    /// <summary>Adds the line of one play in the folder (nothing for a play without notes); never throws.</summary>
    public static void Write(string folder, PlayReport report, double lineDelayMilliseconds)
    {
        if (report.IsEmpty)
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, FileName);
            var lines = File.Exists(path) ? File.ReadAllLines(path).ToList() : [];
            lines.Add(LineOf(DateTime.Now, report, lineDelayMilliseconds));
            File.WriteAllLines(path, lines.Skip(Math.Max(0, lines.Count - LinesToKeep)));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The log is a help, not a must: a full or read-only disk must not stop the sound.
        }
    }
}
