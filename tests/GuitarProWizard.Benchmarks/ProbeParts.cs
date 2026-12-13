using System.Diagnostics;
using System.Runtime;
using System.Runtime.InteropServices;
using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.Benchmarks;

/// <summary>The probe's clock: a stopwatch like the app's, which can also say what it read first after <see cref="Arm"/> (the engine reads it once, in Play, to place its start).</summary>
public sealed class ProbeClock : IPlaybackClock
{
    private readonly long origin = Stopwatch.GetTimestamp();
    private bool isArmed;

    public double FirstReadAfterArm { get; private set; }

    public double Milliseconds
    {
        get
        {
            double now = Stopwatch.GetElapsedTime(origin).TotalMilliseconds;
            if (isArmed)
            {
                isArmed = false;
                FirstReadAfterArm = now;
            }

            return now;
        }
    }

    public void Arm() => isArmed = true;
}

/// <summary>
/// A sound output that makes no sound. It notes when each note-on was handed to it and how many messages came, and it is locked like the app's
/// <c>WindowsMidiOutput</c>, so a key pressed beside a song waits for the song's messages as it would in the app (the Windows call itself costs nothing here).
/// </summary>
public sealed class RecordingOutput(ProbeClock clock) : ISoundOutput, IDisposable
{
    private readonly object gate = new();
    private readonly List<(double Milliseconds, int Message)> noteOns = [];
    private readonly List<(double Milliseconds, int Message)> watchedNoteOns = [];
    private readonly ManualResetEventSlim firstNoteOn = new(false);

    public int MessageCount { get; private set; }

    public int MessagesBeforeFirstNoteOn { get; private set; } = -1;

    public IReadOnlyList<(double Milliseconds, int Message)> NoteOns => noteOns;

    /// <summary>A thread whose note-ons are kept apart (the keyboard thread of the key probe), so the song's own note-ons do not mix with them.</summary>
    public Thread? WatchedThread { get; set; }

    public IReadOnlyList<(double Milliseconds, int Message)> WatchedNoteOns => watchedNoteOns;

    /// <summary>Forgets what was noted, for the next run.</summary>
    public void Reset()
    {
        lock (gate)
        {
            noteOns.Clear();
            watchedNoteOns.Clear();
            MessageCount = 0;
            MessagesBeforeFirstNoteOn = -1;
            firstNoteOn.Reset();
        }
    }

    public double FirstNoteOnMilliseconds => noteOns.Count == 0 ? double.NaN : noteOns[0].Milliseconds;

    public void Dispose() => firstNoteOn.Dispose();

    public bool WaitForFirstNoteOn(int milliseconds) => firstNoteOn.Wait(milliseconds);

    public void Send(int message)
    {
        lock (gate)
        {
            MessageCount++;
            int status = message & 0xFF;
            bool isNoteOn = (status & 0xF0) == SoundEvent.NoteOnKind && ((message >> 16) & 0x7F) > 0;
            if (!isNoteOn)
            {
                return;
            }

            if (WatchedThread is not null && Thread.CurrentThread == WatchedThread)
            {
                watchedNoteOns.Add((clock.Milliseconds, message));
                return;
            }

            noteOns.Add((clock.Milliseconds, message));
            if (MessagesBeforeFirstNoteOn < 0)
            {
                MessagesBeforeFirstNoteOn = MessageCount - 1;
                firstNoteOn.Set();
            }
        }
    }
}

/// <summary>
/// The app's sound thread (App/Sound/SoundThread.cs) for the probe: one highest-priority thread that pumps the engine, then sleeps a millisecond, with the
/// Windows timer at 1 ms and the garbage collector set to avoid long pauses while playing; asleep while the engine does not play.
/// </summary>
public sealed class ProbePump : IDisposable
{
    private readonly PlaybackEngine engine;
    private readonly AutoResetEvent wake = new(false);
    private volatile bool isClosing;
    private readonly Thread thread;

    public ProbePump(PlaybackEngine engine)
    {
        this.engine = engine;
        thread = new Thread(Run) { IsBackground = true, Priority = ThreadPriority.Highest, Name = "probe sound" };
        thread.Start();
    }

    public void Wake() => wake.Set();

    public void Dispose()
    {
        isClosing = true;
        wake.Set();
        thread.Join();
        wake.Dispose();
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

            var oldMode = GCSettings.LatencyMode;
            _ = timeBeginPeriod(1);
            GCSettings.LatencyMode = GCLatencyMode.SustainedLowLatency;
            try
            {
                while (engine.IsPlaying && !isClosing)
                {
                    engine.Pump();
                    Thread.Sleep(1);
                }
            }
            finally
            {
                GCSettings.LatencyMode = oldMode;
                _ = timeEndPeriod(1);
            }
        }
    }

    [DllImport("winmm.dll")]
    private static extern uint timeBeginPeriod(uint milliseconds);

    [DllImport("winmm.dll")]
    private static extern uint timeEndPeriod(uint milliseconds);
}

/// <summary>Sorted-sample figures of a probe, printed in one line.</summary>
public static class ProbeStats
{
    private const double P50 = 0.5;
    private const double P95 = 0.95;
    private const double P99 = 0.99;

    public static string Line(string label, IReadOnlyList<double> samples) => samples.Count == 0
        ? $"{label}: no samples"
        : $"{label}: n={samples.Count} p50 {Measure.Percentile(samples, P50):0.000} p95 {Measure.Percentile(samples, P95):0.000} p99 {Measure.Percentile(samples, P99):0.000} max {samples.Max():0.000} ms";
}
