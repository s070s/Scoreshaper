using System.Diagnostics;
using System.Runtime;
using System.Runtime.InteropServices;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.App.Sound;

/// <summary>The playback clock of the app: a stopwatch, which goes on through busy and idle times alike.</summary>
internal sealed class StopwatchClock : IPlaybackClock
{
    private readonly Stopwatch stopwatch = Stopwatch.StartNew();

    public double Milliseconds => stopwatch.Elapsed.TotalMilliseconds;
}

/// <summary>
/// One high-priority thread that pumps the engine about every millisecond while it plays, and sleeps otherwise. While
/// playing, Windows' timer runs at one millisecond (it is set back after) and the garbage collector avoids long pauses.
/// </summary>
internal sealed class SoundThread : IDisposable
{
    private const uint TimerMilliseconds = 1;

    private readonly PlaybackEngine engine;
    private readonly AutoResetEvent wake = new(false);
    private volatile bool isClosing;

    public SoundThread(PlaybackEngine engine)
    {
        this.engine = engine;
        var thread = new Thread(Run) { IsBackground = true, Priority = ThreadPriority.Highest, Name = "ScoreShaper sound" };
        thread.Start();
    }

    /// <summary>The engine started playing: the thread begins pumping.</summary>
    public void Wake() => wake.Set();

    public void Dispose()
    {
        isClosing = true;
        wake.Set();
    }

    private void Run()
    {
        while (!isClosing)
        {
            if (!engine.IsPlaying)
            {
                wake.WaitOne();
                continue;
            }

            PumpWhilePlaying();
        }

        wake.Dispose();
    }

    private void PumpWhilePlaying()
    {
        var oldMode = GCSettings.LatencyMode;
        _ = timeBeginPeriod(TimerMilliseconds);
        // Refused while a big song loads in a quiet region: the song then plays with the collector as it is.
        bool isLatencySet = GcLatency.TrySet(GCLatencyMode.SustainedLowLatency);
        try
        {
            while (engine.IsPlaying && !isClosing)
            {
                PumpOnce();
                Thread.Sleep(1);
            }
        }
        finally
        {
            if (isLatencySet)
            {
                _ = GcLatency.TrySet(GcLatency.RestoreTargetFor(oldMode));
            }

            _ = timeEndPeriod(TimerMilliseconds);
        }
    }

    private void PumpOnce()
    {
        try
        {
            engine.Pump();
        }
        catch (Exception error)
        {
            // A failure in one pump (a listener of Finished, a broken song) must not end the sound thread: the song stops instead.
            Trace.TraceWarning($"Playback stopped: {error.Message}");
            engine.Stop();
        }
    }

    [DllImport("winmm.dll")]
    private static extern uint timeBeginPeriod(uint milliseconds);

    [DllImport("winmm.dll")]
    private static extern uint timeEndPeriod(uint milliseconds);
}
