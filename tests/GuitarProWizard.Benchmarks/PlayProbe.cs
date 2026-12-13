using System.Diagnostics;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.Benchmarks;

/// <summary>
/// The "play-probe" command (SS-PERF-PLAY): the app's playback seen through an output that makes no sound, so nothing is heard and no window is touched.
///   play-probe start &lt;song&gt; [runs]                       Play request to the first note-on handed to the output (p50, p95, max)
///   play-probe loop &lt;song&gt; &lt;seconds&gt; [loop seconds]     how late every note-on is against its scheduled time while a stretch of the song loops
///   play-probe key &lt;song&gt; [events]                        a MIDI keyboard event to its note-on, alone and beside the playing song
/// The real engine, transport and key player run as in the app, with the app's sound-thread pattern (<see cref="ProbePump"/>). What is not in the numbers:
/// the Windows MIDI call, the synth, the keyboard driver and the window's thread.
/// </summary>
public static class PlayProbe
{
    public const string CommandName = "play-probe";
    private const int DefaultRuns = 50;
    private const int DefaultKeyEvents = 2000;
    private const double DefaultLoopSeconds = 30;
    private const double MillisecondsPerSecond = 1000;
    private const int GiveUpMilliseconds = 3000;
    private const int SettleMilliseconds = 30;
    private const int KeyGapMilliseconds = 4;
    private const int LowestKey = 36;
    private const int KeyRange = 61;
    private const int KeyVelocity = 90;
    private const int GuitarProgram = 25;
    private const double ProgressSeconds = 60;
    private const double LateReportMilliseconds = 10;
    private const double SeriouslyLateMilliseconds = 30;
    private const double SlowRunMilliseconds = 29;

    public static int Run(string[] args)
    {
        if (args.Length < 3)
        {
            Console.Error.WriteLine("Usage: play-probe start <song> [runs] | loop <song> <seconds> [loop seconds] | key <song> [events]");
            return 1;
        }

        // heavy.mjs starts jobs at below-normal priority; the app runs at normal priority, and its sound thread must be measured in that class.
        using var self = Process.GetCurrentProcess();
        self.PriorityClass = ProcessPriorityClass.Normal;
        Console.WriteLine($"process priority class: {self.PriorityClass}");
        string path = Path.GetFullPath(args[2]);
        using var session = ProbeSession.Open(path);
        if (session is null)
        {
            return 1;
        }

        switch (args[1])
        {
            case "start":
                return Start(session, args.Length > 3 ? int.Parse(args[3], System.Globalization.CultureInfo.InvariantCulture) : DefaultRuns);
            case "loop" when args.Length > 3:
                double loopSeconds = args.Length > 4 ? double.Parse(args[4], System.Globalization.CultureInfo.InvariantCulture) : DefaultLoopSeconds;
                return Loop(session, double.Parse(args[3], System.Globalization.CultureInfo.InvariantCulture), loopSeconds);
            case "key":
                return Key(session, args.Length > 3 ? int.Parse(args[3], System.Globalization.CultureInfo.InvariantCulture) : DefaultKeyEvents);
            default:
                Console.Error.WriteLine("Unknown play-probe command.");
                return 1;
        }
    }

    // ---- (a) Play to first note-on ----

    private static int Start(ProbeSession session, int runs)
    {
        Console.WriteLine($"song {session.Name}: {session.Sound.Events.Count} messages, {session.Sound.LengthMilliseconds / MillisecondsPerSecond:0} s, {session.Screen.Score.Tracks.Count} tracks");
        int bars = session.Screen.Score.MasterBars.Count;
        foreach (var (label, bar, fromFirstNote) in new[] { ("start of the song", 0, true), ("middle of the song", bars / 2, false) })
        {
            var total = new List<double>();
            var begin = new List<double>();
            var restart = new List<double>();
            int messages = 0;
            for (int run = -5; run < runs; run++)
            {
                // Odd runs press Play while the song already plays (the app stops it first, inside the same request).
                bool isRestart = run >= 0 && run % 2 == 1;
                var result = session.PlayOnce(bar, fromFirstNote, isRestart);
                if (result is null)
                {
                    Console.WriteLine($"  {label}: FAILED, no note-on within {GiveUpMilliseconds} ms");
                    return 1;
                }

                if (run < 0)
                {
                    continue;
                }

                (isRestart ? restart : total).Add(result.Value.LatencyMilliseconds);
                if (result.Value.LatencyMilliseconds > SlowRunMilliseconds)
                {
                    Console.WriteLine($"    slow run {run}: {result.Value.LatencyMilliseconds:0.0} ms, {result.Value.Collections} GCs during it, begin {result.Value.BeginMilliseconds:0.00} ms");
                }

                begin.Add(result.Value.BeginMilliseconds);
                messages = result.Value.MessagesBeforeFirstNoteOn;
            }

            Console.WriteLine($"  {label}: messages before the first note-on {messages}");
            Console.WriteLine("    " + ProbeStats.Line("Play from stopped to first note-on", total));
            Console.WriteLine("    " + ProbeStats.Line("Play while playing to first note-on", restart));
            Console.WriteLine("    " + ProbeStats.Line("  of it EditorTransport.Begin", begin));
        }

        Console.WriteLine($"GCs {GC.CollectionCount(0)}/{GC.CollectionCount(1)}/{GC.CollectionCount(2)}, GC pause {GC.GetTotalPauseDuration().TotalMilliseconds:0} ms");
        return 0;
    }

    // ---- (b) lateness over a loop ----

    private static int Loop(ProbeSession session, double seconds, double loopSeconds)
    {
        var (loopStart, loopEnd) = session.DensestWindow(loopSeconds * MillisecondsPerSecond);
        var expected = session.Sound.Events.Skip(session.Sound.IndexAt(loopStart)).TakeWhile(message => message.Milliseconds < loopEnd)
            .Where(message => message.IsNoteOn).ToList();
        Console.WriteLine($"song {session.Name}: loop {loopStart / MillisecondsPerSecond:0.0}-{loopEnd / MillisecondsPerSecond:0.0} s holds {expected.Count} note-ons; playing {seconds:0} s");

        session.Output.Reset();
        session.Engine.SetSpeed(100);
        session.Engine.SetSilentChunks([]);
        session.Engine.SetLoop(loopStart, loopEnd);
        session.Clock.Arm();
        session.Engine.Play(session.Sound, loopStart);
        double lead = session.Clock.FirstReadAfterArm + PlaybackEngine.LeadMilliseconds;
        session.Pump.Wake();

        var watch = Stopwatch.StartNew();
        double nextProgress = ProgressSeconds;
        while (watch.Elapsed.TotalSeconds < seconds)
        {
            Thread.Sleep(500);
            if (watch.Elapsed.TotalSeconds >= nextProgress)
            {
                Console.WriteLine($"  {watch.Elapsed.TotalSeconds:0} s: {session.Engine.Report.Played} notes sent, {session.Engine.Report.SkippedLate} skipped late");
                nextProgress += ProgressSeconds;
            }
        }

        session.Engine.Stop();
        Thread.Sleep(SettleMilliseconds);
        var report = session.Engine.Report;
        var lateness = LatenessOf(session.Output.NoteOns, expected, lead, loopEnd - loopStart, out int notMatched);
        Console.WriteLine($"sound.log line: notes {report.Played}, skipped late {report.SkippedLate}, most late {report.MostLateMilliseconds:0} ms");
        Console.WriteLine(ProbeStats.Line("note-on lateness against its scheduled time", lateness));
        Console.WriteLine($"  over {LateReportMilliseconds:0} ms: {lateness.Count(value => value > LateReportMilliseconds)}, over {SeriouslyLateMilliseconds:0} ms: {lateness.Count(value => value > SeriouslyLateMilliseconds)}, note-ons not matched to the schedule: {notMatched}");
        Console.WriteLine($"GCs {GC.CollectionCount(0)}/{GC.CollectionCount(1)}/{GC.CollectionCount(2)}, GC pause {GC.GetTotalPauseDuration().TotalMilliseconds:0} ms");
        return report.SkippedLate == 0 ? 0 : 2;
    }

    /// <summary>
    /// Each recorded note-on against when the engine meant to send it: the loop's first note-on is due one lead after the Play read of the clock, and every
    /// round is one loop length later. A recorded message that is not the next expected one means the engine left some out; the schedule skips ahead to it.
    /// </summary>
    private static List<double> LatenessOf(IReadOnlyList<(double Milliseconds, int Message)> recorded, List<SoundEvent> expected, double lead, double loopLength, out int notMatched)
    {
        var lateness = new List<double>(recorded.Count);
        notMatched = 0;
        long position = 0;
        foreach (var (milliseconds, message) in recorded)
        {
            int guard = 0;
            while (guard++ < expected.Count && expected[(int)(position % expected.Count)].Packed != message)
            {
                position++;
            }

            if (guard > expected.Count)
            {
                notMatched++;
                continue;
            }

            var due = expected[(int)(position % expected.Count)];
            long round = position / expected.Count;
            double firstDue = expected[0].Milliseconds;
            double late = milliseconds - (lead + (due.Milliseconds - firstDue) + (round * loopLength));
            lateness.Add(late);
            if (late > LateReportMilliseconds)
            {
                Console.WriteLine($"  late note: {late:0.0} ms, round {round}, note {position % expected.Count} of {expected.Count} in the round, {milliseconds / MillisecondsPerSecond:0.0} s into the run");
            }

            position++;
        }

        return lateness;
    }

    // ---- (c) MIDI keyboard key to note-on ----

    private static int Key(ProbeSession session, int events)
    {
        var keys = new LiveKeyPlayer(session.Output, () => session.Engine.IsPlaying);
        var voice = new LiveVoice(0, GuitarProgram, false);
        Console.WriteLine($"song {session.Name}: {events} key events each, a key every {KeyGapMilliseconds} ms");
        var alone = KeyRun(session, keys, voice, events);
        Console.WriteLine(ProbeStats.Line("key to note-on, nothing playing", alone));

        var (loopStart, loopEnd) = session.DensestWindow(DefaultLoopSeconds * MillisecondsPerSecond);
        session.Engine.SetSpeed(100);
        session.Engine.SetSilentChunks([]);
        session.Engine.SetLoop(loopStart, loopEnd);
        session.Engine.Play(session.Sound, loopStart);
        session.Pump.Wake();
        var beside = KeyRun(session, keys, voice, events);
        session.Engine.Stop();
        Console.WriteLine(ProbeStats.Line("key to note-on, song playing beside it", beside) + $" (the song sent {session.Output.NoteOns.Count} note-ons meanwhile)");
        return 0;
    }

    /// <summary>Events from a thread of their own (as a driver's callback is): each note-on is stamped before it goes in and when the output gets it.</summary>
    private static List<double> KeyRun(ProbeSession session, LiveKeyPlayer keys, LiveVoice voice, int events)
    {
        var sentAt = new List<double>(events);
        var thread = new Thread(() =>
        {
            for (int index = 0; index < events; index++)
            {
                int key = LowestKey + (index % KeyRange);
                var press = MidiInputEvent.NoteOn(key, KeyVelocity, index);
                sentAt.Add(session.Clock.Milliseconds);
                keys.Play(press, voice);
                keys.Play(MidiInputEvent.NoteOff(key, index), voice);
                Thread.Sleep(KeyGapMilliseconds);
            }
        })
        { Priority = ThreadPriority.AboveNormal, Name = "probe keyboard" };
        session.Output.Reset();
        session.Output.WatchedThread = thread;
        thread.Start();
        thread.Join();
        session.Output.WatchedThread = null;
        return [.. session.Output.WatchedNoteOns.Select((noteOn, index) => noteOn.Milliseconds - sentAt[index])];
    }
}

/// <summary>One open song with the app's playback parts around it, all on an output that makes no sound.</summary>
internal sealed class ProbeSession : IDisposable
{
    private const int GiveUpMilliseconds = 3000;
    private const int SettleMilliseconds = 30;

    private ProbeSession(string name, EditorScreen screen, EditorTransport transport)
    {
        Name = name;
        Screen = screen;
        Transport = transport;
        Clock = new ProbeClock();
        Output = new RecordingOutput(Clock);
        Engine = new PlaybackEngine(Output, Clock);
        Pump = new ProbePump(Engine);
        Sound = transport.SoundNow();
    }

    public string Name { get; }

    public EditorScreen Screen { get; }

    public EditorTransport Transport { get; }

    public ProbeClock Clock { get; }

    public RecordingOutput Output { get; }

    public PlaybackEngine Engine { get; }

    public ProbePump Pump { get; }

    public SoundTimeline Sound { get; }

    public static ProbeSession? Open(string path)
    {
        var result = EditorSongs.Open(path, Path.GetDirectoryName(path) ?? "", "");
        if (result.Song is null)
        {
            Console.Error.WriteLine($"Could not open {path}: {result.Message}");
            return null;
        }

        var screen = new EditorScreen(result.Song);
        screen.SetViewport(1100, 700, 1);
        var transport = new EditorTransport(screen);

        // The app makes the song's sound while nothing happens, so Play starts at once.
        if (!transport.PrepareAhead())
        {
            Console.Error.WriteLine("The song's sound could not be made.");
            return null;
        }

        return new ProbeSession(Path.GetFileName(path), screen, transport);
    }

    /// <summary>The stretch of the song, this long, that holds the most note-ons (the hardest to play on time).</summary>
    public (double Start, double End) DensestWindow(double lengthMilliseconds)
    {
        var noteOns = Sound.Events.Where(message => message.IsNoteOn).Select(message => message.Milliseconds).ToList();
        if (noteOns.Count == 0 || Sound.LengthMilliseconds <= lengthMilliseconds)
        {
            return (noteOns.Count == 0 ? 0 : noteOns[0], Sound.LengthMilliseconds);
        }

        int best = 0;
        int bestStart = 0;
        int tail = 0;
        for (int head = 0; head < noteOns.Count; head++)
        {
            while (noteOns[head] - noteOns[tail] >= lengthMilliseconds)
            {
                tail++;
            }

            if (head - tail + 1 > best)
            {
                best = head - tail + 1;
                bestStart = tail;
            }
        }

        double start = noteOns[bestStart];
        return (start, Math.Min(start + lengthMilliseconds, Sound.LengthMilliseconds));
    }

    /// <summary>
    /// One Play as the Editor does it: the cursor goes to the bar, <see cref="EditorTransport.Begin"/> says where the sound starts, the player stops what plays
    /// and the engine starts. Null when no note-on came. LatencyMilliseconds leaves out the song's own rest between the start place and its first note.
    /// </summary>
    public (double LatencyMilliseconds, double BeginMilliseconds, int MessagesBeforeFirstNoteOn, int Collections)? PlayOnce(int bar, bool fromFirstNote, bool stopFirst)
    {
        if (stopFirst)
        {
            Engine.Stop();
            Thread.Sleep(SettleMilliseconds);
            Engine.SetSpeed(100);
            Output.Reset();
            Clock.Arm();
            Engine.Play(Sound, 0);
            Pump.Wake();
            Thread.Sleep(SettleMilliseconds * 2);
        }

        Screen.Cursor.GoToBar(bar);
        int collectionsBefore = GC.CollectionCount(0);
        double requested = Clock.Milliseconds;
        int stopMessages = 0;
        if (stopFirst)
        {
            Engine.Stop();
            stopMessages = Output.MessageCount;
        }

        Output.Reset();
        long beginStarted = Stopwatch.GetTimestamp();
        var (start, _) = Transport.Begin(fromFirstNote: fromFirstNote);
        double beginMilliseconds = Stopwatch.GetElapsedTime(beginStarted).TotalMilliseconds;
        if (start is null)
        {
            return null;
        }

        Engine.SetSpeed(100);
        Engine.SetLoop(null, null);
        Engine.SetSilentChunks(start.SilentChunks);
        Engine.Play(start.Sound, start.Milliseconds, start.Until, start.CountIn);
        Pump.Wake();
        if (!Output.WaitForFirstNoteOn(GiveUpMilliseconds))
        {
            Engine.Stop();
            return null;
        }

        double rest = Sound.Events.First(message => message.IsNoteOn && message.Milliseconds >= start.Milliseconds).Milliseconds - start.Milliseconds;
        double latency = Output.FirstNoteOnMilliseconds - requested - rest;
        int messages = Output.MessagesBeforeFirstNoteOn + stopMessages;
        Engine.Stop();
        Transport.Pause();
        Thread.Sleep(SettleMilliseconds);
        return (latency, beginMilliseconds, messages, GC.CollectionCount(0) - collectionsBefore);
    }

    public void Dispose()
    {
        Engine.Stop();
        Pump.Dispose();
        Output.Dispose();
        Transport.Dispose();
        Screen.Dispose();
    }
}
