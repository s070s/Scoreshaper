using System.Diagnostics;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.Benchmarks;

/// <summary>
/// The Core-side scenarios of the performance baseline (SS-PERF-BASELINE): opening songs, the piano roll's build and redraw, Play to the first
/// note-on, and a MIDI keyboard key to its note-on message. Each is timed with a stopwatch after a warm-up, so a run takes minutes.
/// The scenario of the score tools is in <see cref="BaselineTools"/>.
/// </summary>
public static class BaselineScenarios
{
    public const string ThousandBarSong = "long-1000-bars-6-tracks.gp";
    public const double OpenBudgetMilliseconds = 1000;
    public const double RedrawBudgetMilliseconds = 50;
    public const double PlayBudgetMilliseconds = 30;
    public const double KeyBudgetMilliseconds = 30;

    private const int WarmOpens = 5;
    private const int LargestLibrarySongs = 12;
    private const long LargeSongBytes = 300 * 1024;
    private const int RollRuns = 20;
    private const int RollWarmUps = 3;
    private const int PrepareRuns = 5;
    private const int PlayRuns = 30;
    private const int PlayWarmUps = 5;
    private const double PlayGiveUpMilliseconds = 2000;
    private const int KeyEvents = 1000;
    private const int LowestKey = 36;
    private const int KeyRange = 61;
    private const int KeyVelocity = 90;
    private const int GuitarProgram = 25;
    private const int NoteOnStatus = 0x90;

    private static readonly string[] SongExtensions = [".gp", ".gp3", ".gp4", ".gp5", ".gpx", ".mid", ".midi"];
    private static readonly string[] StressExtensions = [".gp", ".mid"];

    // ---- Scenario 1: open through EditorSongs.Open ----

    /// <summary>Every good stress song and the largest songs of the library: the cold open, then 5 warm opens, each its own row.</summary>
    public static List<BaselineRow> Open(string stressFolder, string libraryFolder)
    {
        var rows = new List<BaselineRow>();
        foreach (string path in StressFiles(stressFolder))
        {
            double? budget = Path.GetFileName(path) == ThousandBarSong ? OpenBudgetMilliseconds : null;
            rows.AddRange(OpenOne(path, "stress", budget, rows.Count == 0));
        }

        if (!Directory.Exists(libraryFolder))
        {
            rows.Add(BaselineRow.NotMeasured("Open library songs", BaselineRow.Skipped, $"the library folder {libraryFolder} does not exist"));
            return rows;
        }

        foreach (string path in LargestLibrarySongPaths(libraryFolder))
        {
            rows.AddRange(OpenOne(path, "library", null, false));
        }

        return rows;
    }

    /// <summary>The stress songs that open (the damaged files are left out), the 1000-bar song first so its cold open is the first of the process.</summary>
    private static IEnumerable<string> StressFiles(string stressFolder) =>
        Directory.EnumerateFiles(stressFolder)
            .Where(path => StressExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase))
            .Where(path => StressSongs.ExpectedFor(path) == StressSongs.Expected.Opens)
            .OrderBy(path => Path.GetFileName(path) == ThousandBarSong ? 0 : 1)
            .ThenBy(path => Path.GetFileName(path), StringComparer.Ordinal);

    private static IEnumerable<string> LargestLibrarySongPaths(string libraryFolder) =>
        Directory.EnumerateFiles(libraryFolder, "*", SearchOption.AllDirectories)
            .Where(path => SongExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase))
            .Select(path => new FileInfo(path))
            .Where(file => file.Length >= LargeSongBytes)
            .OrderByDescending(file => file.Length)
            .Take(LargestLibrarySongs)
            .Select(file => file.FullName);

    private static List<BaselineRow> OpenOne(string path, string group, double? budgetMilliseconds, bool isFirstOfProcess)
    {
        string name = Path.GetFileName(path);
        string label = $"Open {group} {name}";
        GC.Collect();
        var cold = OpenOnce(path);
        if (cold.Result.Song is not { } song)
        {
            return [BaselineRow.NotMeasured(label, BaselineRow.Failed, cold.Result.Message, budgetMilliseconds)];
        }

        string facts = $"{song.Score.Tracks.Count} tracks, {song.Score.MasterBars.Count} bars, {new FileInfo(path).Length / 1024} KB";
        string coldNote = isFirstOfProcess ? $"first open of the process, includes JIT and loading; {facts}" : $"first open of this file; {facts}";
        var rows = new List<BaselineRow> { BaselineRow.FromSamples($"{label} (cold)", [cold.Time.Milliseconds], cold.Time.AllocatedMegabytes, budgetMilliseconds, coldNote) };

        var warm = Enumerable.Range(0, WarmOpens).Select(_ => OpenOnce(path).Time).ToList();
        rows.Add(BaselineRow.FromSamples($"{label} (warm)", warm.Select(time => time.Milliseconds).ToList(), warm.Average(time => time.AllocatedMegabytes), budgetMilliseconds,
            $"{WarmOpens} opens after the cold one"));
        Console.WriteLine($"  {name}: cold {cold.Time.Milliseconds:0} ms, warm p50 {rows[^1].P50Milliseconds:0} ms");
        return rows;
    }

    private static (Measurement Time, EditorSongResult Result) OpenOnce(string path)
    {
        EditorSongResult result = null!;
        string folder = Path.GetDirectoryName(path) ?? "";
        var time = Measure.Once(() => result = EditorSongs.Open(path, folder, ""));
        return (time, result);
    }

    // ---- Scenario 3: piano roll ----

    /// <summary>Model build, open (build and first frame) and full redraw of the 1000-bar song's first track, as <see cref="PianoRollBenchmarks"/> does them.</summary>
    public static List<BaselineRow> PianoRoll()
    {
        using var roll = new PianoRollBenchmarks();
        roll.LoadSong();
        const string view = "track 1 of the 1000-bar song, 1600x800 software frame, 8 bars and 48 pitches in view";
        return
        [
            Repeated("Piano roll model build", () => roll.BuildModel(), RollRuns, RollWarmUps, null, view),
            Repeated("Piano roll open (build and first frame)", () => roll.Open(), RollRuns, RollWarmUps, null, view),
            Repeated("Piano roll full redraw", () => roll.Redraw(), RollRuns, RollWarmUps, RedrawBudgetMilliseconds, view),
        ];
    }

    private static BaselineRow Repeated(string scenario, Action work, int runs, int warmUps, double? budgetMilliseconds, string note)
    {
        for (int warmUp = 0; warmUp < warmUps; warmUp++)
        {
            work();
        }

        GC.Collect();
        var times = Enumerable.Range(0, runs).Select(_ => Measure.Once(work)).ToList();
        return BaselineRow.FromSamples(scenario, times.Select(time => time.Milliseconds).ToList(), times.Average(time => time.AllocatedMegabytes), budgetMilliseconds, note);
    }

    // ---- Scenario 4: Play to the first note-on ----

    /// <summary>
    /// Play on the real <see cref="PlaybackEngine"/> with an output that only notes the first note-on (nothing can sound) and the stopwatch clock the app uses,
    /// pumped as fast as it can be (the app's sound thread pumps about every millisecond). The device's own delay is not in these numbers.
    /// </summary>
    public static List<BaselineRow> Play(string songPath)
    {
        var opened = EditorSongs.Open(songPath, Path.GetDirectoryName(songPath) ?? "", "");
        if (opened.Song is not { } song)
        {
            return [BaselineRow.NotMeasured("Play to first note-on", BaselineRow.Failed, opened.Message, PlayBudgetMilliseconds)];
        }

        var playback = new EditorPlayback(song.Score);
        var prepareTimes = new List<Measurement>();
        bool isPrepared = true;
        string problem = "";
        for (int run = 0; run < PrepareRuns && isPrepared; run++)
        {
            playback.MarkChanged();
            prepareTimes.Add(Measure.Once(() => isPrepared = playback.TryPrepare(out _, out problem)));
        }

        if (!isPrepared || !playback.TryPrepare(out var sound, out problem) || sound is null)
        {
            return [BaselineRow.NotMeasured("Play to first note-on", BaselineRow.Failed, problem, PlayBudgetMilliseconds)];
        }

        double firstNote = sound.Events.First(message => message.IsNoteOn).Milliseconds;
        double middleNote = sound.Events.First(message => message.IsNoteOn && message.Milliseconds >= sound.LengthMilliseconds / 2).Milliseconds;
        return
        [
            BaselineRow.FromSamples("Play: make the song's sound after an edit (MIDI written and read)", prepareTimes.Select(time => time.Milliseconds).ToList(),
                prepareTimes.Average(time => time.AllocatedMegabytes), null,
                "EditorPlayback.TryPrepare on the 1000-bar song; runs before the first Play after any edit, so a Play after an edit adds it to the row below"),
            PlayRow("Play from the start to first note-on", sound, firstNote, "Play request to the first note-on handed to the output; the engine's own 25 ms lead is in it"),
            PlayRow("Play from the middle to first note-on", sound, middleNote, "the engine first sends the channel settings of that place (the chase)"),
        ];
    }

    private static BaselineRow PlayRow(string scenario, SoundTimeline sound, double from, string note)
    {
        for (int warmUp = 0; warmUp < PlayWarmUps; warmUp++)
        {
            PlayToFirstNoteOn(sound, from);
        }

        var times = new List<double>();
        var allocated = new List<double>();
        for (int run = 0; run < PlayRuns; run++)
        {
            long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
            times.Add(PlayToFirstNoteOn(sound, from));
            allocated.Add((GC.GetAllocatedBytesForCurrentThread() - allocatedBefore) / (1024.0 * 1024.0));
        }

        if (times.Any(time => time >= PlayGiveUpMilliseconds))
        {
            return BaselineRow.NotMeasured(scenario, BaselineRow.Failed, "no note-on was handed to the output within 2 s", PlayBudgetMilliseconds);
        }

        return BaselineRow.FromSamples(scenario, times, allocated.Average(), PlayBudgetMilliseconds, note);
    }

    private static double PlayToFirstNoteOn(SoundTimeline sound, double from)
    {
        var output = new FirstNoteOnOutput();
        var engine = new PlaybackEngine(output, new StopwatchClock());
        long requested = Stopwatch.GetTimestamp();
        engine.Play(sound, from);
        while (!output.HasNoteOn && Stopwatch.GetElapsedTime(requested).TotalMilliseconds < PlayGiveUpMilliseconds)
        {
            engine.Pump();
        }

        double milliseconds = Stopwatch.GetElapsedTime(requested).TotalMilliseconds;
        engine.Stop();
        return milliseconds;
    }

    /// <summary>A sound output that makes no sound: it only notes whether a note-on was sent.</summary>
    private sealed class FirstNoteOnOutput : ISoundOutput
    {
        public bool HasNoteOn { get; private set; }

        public void Send(int message)
        {
            int status = message & 0xFF;
            int velocity = (message >> 16) & 0x7F;
            if ((status & 0xF0) == NoteOnStatus && velocity > 0)
            {
                HasNoteOn = true;
            }
        }
    }

    private sealed class StopwatchClock : IPlaybackClock
    {
        private readonly Stopwatch stopwatch = Stopwatch.StartNew();

        public double Milliseconds => stopwatch.Elapsed.TotalMilliseconds;
    }

    // ---- Scenario 5: MIDI keyboard key to note-on ----

    /// <summary>1000 NoteOn events of a keyboard through <see cref="MidiLiveSound"/>, each timed alone. The driver, the window and the synth are not in it.</summary>
    public static BaselineRow MidiKey()
    {
        const string scenario = "MIDI keyboard key to note-on message (MidiLiveSound)";
        var voice = new LiveVoice(0, GuitarProgram, false);
        var events = Enumerable.Range(0, KeyEvents).Select(index => MidiInputEvent.NoteOn(LowestKey + (index % KeyRange), KeyVelocity, index)).ToList();
        var live = new MidiLiveSound();
        foreach (var warmUp in events)
        {
            live.MessagesFor(warmUp, voice, false);
        }

        live.ReleaseAll();
        GC.Collect();
        var times = new List<double>(KeyEvents);
        int noteOns = 0;
        long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        foreach (var played in events)
        {
            long started = Stopwatch.GetTimestamp();
            int[] messages = live.MessagesFor(played, voice, false);
            times.Add(Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            noteOns += messages.Count(message => (message & 0xF0) == NoteOnStatus);
        }

        double allocatedMegabytes = (GC.GetAllocatedBytesForCurrentThread() - allocatedBefore) / (1024.0 * 1024.0) / KeyEvents;
        live.ReleaseAll();
        if (noteOns != KeyEvents)
        {
            return BaselineRow.NotMeasured(scenario, BaselineRow.Failed, $"{noteOns} note-on messages came out for {KeyEvents} events", KeyBudgetMilliseconds);
        }

        return BaselineRow.FromSamples(scenario, times, allocatedMegabytes, KeyBudgetMilliseconds,
            $"{KeyEvents} NoteOn events, guitar voice with its instrument message; the budget is the whole key-to-sound path, of which only this Core step is measured here");
    }
}
