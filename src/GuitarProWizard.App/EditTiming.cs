using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace GuitarProWizard.App;

/// <summary>
/// Opt-in speed check of the Editor: when the environment variable SCORESHAPER_EDIT_TIMING names a file, every key press and toolbar click in
/// the Editor is timed from the moment the Editor receives it to the end of the next render, and one line "label, milliseconds, end tick" is
/// appended to that file.
/// Without the variable nothing is timed or written, and nothing changes for the person using the app.
/// </summary>
internal static class EditTiming
{
    private const string FileVariable = "SCORESHAPER_EDIT_TIMING";

    private static readonly string? LogPath = Environment.GetEnvironmentVariable(FileVariable);
    private static readonly Stopwatch Clock = new();

    private static string label = "";

    public static bool IsOn => !string.IsNullOrEmpty(LogPath);

    /// <summary>Starts the clock for one input; the line is written once the window has been rendered (Loaded runs after Render).</summary>
    public static void Begin(string inputLabel)
    {
        if (!IsOn || Application.Current?.Dispatcher is not { } dispatcher)
        {
            return;
        }

        label = inputLabel;
        Clock.Restart();
        dispatcher.BeginInvoke(DispatcherPriority.Loaded, End);
    }

    private static void End()
    {
        if (!Clock.IsRunning)
        {
            return;
        }

        Clock.Stop();
        // The end time is also written as a raw Stopwatch tick count, so a program on the same PC that noted the tick count when it
        // sent the input can work out the whole time from sending to render, including any wait in the app's message queue.
        File.AppendAllText(LogPath!, $"{label},{Clock.Elapsed.TotalMilliseconds:0.0},{Stopwatch.GetTimestamp()}{Environment.NewLine}");
    }
}
