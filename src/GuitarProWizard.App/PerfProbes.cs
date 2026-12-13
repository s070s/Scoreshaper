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

    // An input slower than this that had a collection in it is written with the collector's share (the input budget is 50 ms).
    private const double SlowInputMilliseconds = 40;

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
        var collections = GarbageCollections.Now();
        heartbeat = new DispatcherTimer(HeartbeatInterval, DispatcherPriority.Input, (_, _) =>
        {
            double late = Stopwatch.GetElapsedTime(lastTick).TotalMilliseconds - HeartbeatInterval.TotalMilliseconds;
            var collectionsNow = GarbageCollections.Now();
            if (late > PerfLog.FreezeMilliseconds)
            {
                PerfLog.Write(PerfLog.FreezeKind, "UI thread did not answer, after: " + PerfLog.LastActivity, late);
                PerfLog.Write(PerfLog.GarbageKind, "Garbage collection in that time: " + collectionsNow.Since(collections), collectionsNow.PauseMilliseconds - collections.PauseMilliseconds);
            }

            collections = collectionsNow;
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
        var collectionsBefore = GarbageCollections.Now();
        element.Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            double milliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            PerfLog.Write(PerfLog.InputKind, what, milliseconds);
            var collectionsAfter = GarbageCollections.Now();
            if (milliseconds > SlowInputMilliseconds && collectionsAfter.PauseMilliseconds > collectionsBefore.PauseMilliseconds)
            {
                PerfLog.Write(PerfLog.GarbageKind, "Garbage collection during that input: " + collectionsAfter.Since(collectionsBefore), collectionsAfter.PauseMilliseconds - collectionsBefore.PauseMilliseconds);
            }
        });
    }

    /// <summary>The collector's pause time and the collections so far, to say how much of a freeze was the collector.</summary>
    private readonly record struct GarbageCollections(double PauseMilliseconds, int Generation0, int Generation1, int Generation2)
    {
        public static GarbageCollections Now() =>
            new(GC.GetTotalPauseDuration().TotalMilliseconds, GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2));

        /// <summary>"gen0 2, gen1 1, gen2 0" (the collections since the earlier count; a collection of gen1 also counts for gen0).</summary>
        public string Since(GarbageCollections earlier) =>
            $"gen0 {Generation0 - earlier.Generation0}, gen1 {Generation1 - earlier.Generation1}, gen2 {Generation2 - earlier.Generation2}";
    }
}
