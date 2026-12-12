using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App;

/// <summary>
/// The window's side of <see cref="PerfLog"/>: a heartbeat on the UI thread that writes any freeze, and the time from an
/// Editor key or click to the screen being drawn again. Started only when the log is on, so it costs nothing otherwise.
/// </summary>
public static class PerfProbes
{
    // The heartbeat ticks this often; a tick later than this plus the freeze limit is a freeze.
    private static readonly TimeSpan HeartbeatInterval = TimeSpan.FromMilliseconds(50);

    private static DispatcherTimer? heartbeat;

    /// <summary>Starts the freeze watch on the UI thread (once).</summary>
    public static void StartHeartbeat(Dispatcher dispatcher)
    {
        if (!PerfLog.IsOn || heartbeat != null)
        {
            return;
        }

        // Input priority: anything that keeps the window from answering a key or click also delays the tick.
        long lastTick = Stopwatch.GetTimestamp();
        heartbeat = new DispatcherTimer(HeartbeatInterval, DispatcherPriority.Input, (_, _) =>
        {
            double late = Stopwatch.GetElapsedTime(lastTick).TotalMilliseconds - HeartbeatInterval.TotalMilliseconds;
            if (late > PerfLog.FreezeMilliseconds)
            {
                PerfLog.Write(PerfLog.FreezeKind, "UI thread did not answer, after: " + PerfLog.LastActivity, late);
            }

            lastTick = Stopwatch.GetTimestamp();
        }, dispatcher);
    }

    /// <summary>Times every key and left click in the element until the screen is drawn again.</summary>
    public static void WatchInput(UIElement element, string area)
    {
        if (!PerfLog.IsOn)
        {
            return;
        }

        // handledEventsToo: the Editor marks most keys as handled, and those are the ones to time.
        element.AddHandler(UIElement.PreviewKeyDownEvent, new KeyEventHandler((_, keyEvent) => TimeToScreen(element, $"{area} key {Keyboard.Modifiers} {keyEvent.Key}")), handledEventsToo: true);
        element.AddHandler(UIElement.PreviewMouseLeftButtonDownEvent, new MouseButtonEventHandler((_, _) => TimeToScreen(element, $"{area} click")), handledEventsToo: true);
    }

    /// <summary>
    /// Background priority runs after the input itself, the layout and the drawing it caused (all higher priorities),
    /// so the time is input to a drawn screen.
    /// </summary>
    private static void TimeToScreen(UIElement element, string what)
    {
        PerfLog.Activity(what);
        long started = Stopwatch.GetTimestamp();
        element.Dispatcher.BeginInvoke(DispatcherPriority.Background, () => PerfLog.Write(PerfLog.InputKind, what, Stopwatch.GetElapsedTime(started).TotalMilliseconds));
    }
}
