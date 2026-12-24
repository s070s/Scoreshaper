using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Playback;

/// <summary>Where the engine sends MIDI messages: Windows' sound in the app, a list in the tests. Must never throw.</summary>
public interface ISoundOutput
{
    /// <summary>One channel message, packed as <see cref="SoundEvent.Packed"/>.</summary>
    void Send(int message);

    /// <summary>
    /// False while the output is not open (it opens with the first message), so there is nothing to silence or reset and sending to it would only open it.
    /// An output that is always ready need not say.
    /// </summary>
    bool IsOpen => true;

    /// <summary>
    /// True when the device already holds this setting message (an instrument, bank, volume or pan that is the same as the last one it got), so the chase can leave it out.
    /// An output that does not track what it sent says false.
    /// </summary>
    bool HasSetting(int message) => false;

    /// <summary>How many times the output has been opened. When it changes while a song plays, the device was closed and opened again, so it holds none of the settings. An output that is never closed says 0.</summary>
    int Opened => 0;

    /// <summary>True when the output is open or can be opened now (it tries again, at most once a second). An output that is always ready says true.</summary>
    bool IsAvailable => true;
}

/// <summary>Clicks played before the song starts (a bar of the metronome): their times count from the start of the count-in.</summary>
public sealed record CountIn(IReadOnlyList<SoundEvent> Clicks, double LengthMilliseconds);

/// <summary>A clock in milliseconds that only goes forward: a stopwatch in the app, a hand-moved one in the tests.</summary>
public interface IPlaybackClock
{
    double Milliseconds { get; }
}

/// <summary>
/// Plays a <see cref="SoundTimeline"/> to a sound output by the clock. Nothing is played on its own: <see cref="Pump"/>
/// sends what is due, and the app's sound thread calls it every millisecond or so. Playing from the middle first resets
/// the channels and sends the settings of that place (the chase); the clock starts a short lead after they are sent, so the first notes
/// are not crowded with them. A pump that comes very late (the PC was busy or asleep) skips the notes that are too
/// old instead of playing them all at once. The song ends 1.5 seconds after the end of its music (the last bar, not only the last note), so the last notes ring out.
/// Every method may be called from any thread.
/// </summary>
public sealed class PlaybackEngine(ISoundOutput output, IPlaybackClock clock)
{
    public const double TailMilliseconds = 1500;
    public const double LeadMilliseconds = 10;
    public const double LateLimitMilliseconds = 200;

    /// <summary>An output that was open and stays closed this long while the song plays is lost (headphones pulled out, the device gone): the play stops and says so.</summary>
    public const double OutputLostMilliseconds = 3000;

    /// <summary>
    /// The sound's note times are whole microseconds and a start from the score is not: a note this close to a start belongs to the start (at its front),
    /// and a note this close before the end of a range or loop belongs to what comes after it (no pluck that ends the same millisecond).
    /// </summary>
    public const double EdgeToleranceMilliseconds = 1;
    public const int SlowestSpeedPercent = 50;
    public const int FastestSpeedPercent = 150;

    /// <summary>A loop shorter than this would go round more often than the sound thread looks; it is played once instead.</summary>
    public const double ShortestLoopMilliseconds = 50;

    private const int ChannelCount = 16;
    private const int KeyCount = 128;
    private const int ResetAllControllers = 121;
    private const int AllNotesOff = 123;
    private const double PercentPerWhole = 100;

    private readonly object gate = new();
    private readonly int[,] sounding = new int[ChannelCount, KeyCount];
    private readonly int[,] soundingChunk = new int[ChannelCount, KeyCount];
    private readonly Dictionary<(int Channel, int Controller), int> liveControllers = [];
    private HashSet<int> silentChunks = [];
    private IReadOnlyList<SoundEvent> countInClicks = [];
    private int countInNext;
    private double countInStart;
    private double floor;
    private double? rangeEnd;
    private double musicEnd;
    private bool runsUntilStopped;
    private SoundTimeline? timeline;
    private int next;
    private double clockStart;
    private double songStart;
    private double speed = 1;
    private double endAt;
    private bool isAtEnd;
    private bool isQuiet;
    private (SoundTimeline Song, double Start, double End, bool HasSettings)? loopScan;
    private (double Start, double End)? loop;
    private SpeedTrainer? trainer;
    private int loopPass;
    private double lastPosition;
    private PlayReport report = new(0, 0, 0);
    private int seenOpened;
    private double? closedSince;
    private bool hasLostOutput;

    /// <summary>How the notes went out since the last Play: for the sound log.</summary>
    public PlayReport Report
    {
        get
        {
            lock (gate)
            {
                return report;
            }
        }
    }

    /// <summary>Raised once when the song (or the played range) has ended by itself, on the thread that called <see cref="Pump"/>.</summary>
    public event Action? Finished;

    /// <summary>Raised once, on the thread that called <see cref="Pump"/>, when the output was closed and stayed closed (see <see cref="OutputLostMilliseconds"/>): the play has stopped.</summary>
    public event Action? OutputLost;

    public bool IsPlaying { get; private set; }

    /// <summary>How late the sound is heard after it is sent (the output's own delay): the play position is moved back by it.</summary>
    public double OutputDelayMilliseconds { get; set; }

    /// <summary>The speed in percent of the song's own tempo (50 to 150).</summary>
    public int SpeedPercent { get; private set; } = (int)PercentPerWhole;

    /// <summary>The song time (milliseconds) that is heard now; where playing stopped when it is not playing.</summary>
    public double Position
    {
        get
        {
            lock (gate)
            {
                if (IsPlaying)
                {
                    lastPosition = Math.Clamp(SongTimeAt(clock.Milliseconds - OutputDelayMilliseconds), floor, endAt);
                }

                return lastPosition;
            }
        }
    }

    /// <summary>
    /// The song time that is heard now, not held at the start like <see cref="Position"/>: during a count-in (and the short lead before the first sound) it is
    /// before the start, so a recording knows when the music will begin. Meaningful only while playing.
    /// </summary>
    public double HeardSongTime
    {
        get
        {
            lock (gate)
            {
                return SongTimeAt(clock.Milliseconds - OutputDelayMilliseconds);
            }
        }
    }

    /// <summary>
    /// Starts the song at <paramref name="from"/> and plays it to <paramref name="until"/> (the end of the song when null),
    /// after the clicks of <paramref name="countIn"/> when there is one. <paramref name="endOfMusic"/> is the end of the last bar: the closing rests are part of the
    /// song, though no message of the sound stands there. A set loop's end counts too.
    /// </summary>
    public void Play(SoundTimeline song, double from, double? until = null, CountIn? countIn = null, double endOfMusic = 0)
    {
        lock (gate)
        {
            // Right after a Stop the notes are ended and the controllers reset already: sending that again only makes the first note wait (every message costs the device about 0.1 ms).
            if (!isQuiet)
            {
                SilenceAll();
            }

            report = new PlayReport(0, 0, 0);
            liveControllers.Clear();
            loopPass = 0;
            timeline = song;
            rangeEnd = until;
            musicEnd = endOfMusic;
            runsUntilStopped = false;
            endAt = EndOf(song);
            isAtEnd = false;
            IsPlaying = true;
            double start = Math.Clamp(from, 0, endAt);
            StartAt(start, null);
            if (countIn is not null)
            {
                countInClicks = countIn.Clicks;
                countInStart = start - countIn.LengthMilliseconds;
                songStart = countInStart;
            }
        }
    }

    /// <summary>
    /// A recording goes on past the last bar until Stop (the take adds the bars it needs); false ends the play at the end of the music again. A played range keeps
    /// its end. The next <see cref="Play"/> ends it.
    /// </summary>
    public void SetRunsUntilStopped(bool goesOn)
    {
        lock (gate)
        {
            runsUntilStopped = goesOn;
            if (timeline is not null)
            {
                // Never before the start of the play: a seek may have gone past the end of the music.
                endAt = Math.Max(EndOf(timeline), floor);
                isAtEnd = false;
            }
        }
    }

    /// <summary>The song changed while playing (the metronome was switched): it goes on at the same time, with no chase.</summary>
    public void ChangeTimeline(SoundTimeline song)
    {
        lock (gate)
        {
            double songTime = IsPlaying ? SongTimeAt(clock.Milliseconds) : 0;
            timeline = song;
            endAt = EndOf(song);
            next = song.IndexAt(Math.Max(songTime, floor));
        }
    }

    /// <summary>
    /// Sets a controller of a channel now (a track's volume or pan moved while playing) and keeps the value for what is sent later of the song (the chase after a
    /// seek, a loop or a reopened device, and the song's own messages of that controller), until the next <see cref="Play"/> brings a song that holds it.
    /// </summary>
    public void SetChannelController(int channel, int controller, int value)
    {
        lock (gate)
        {
            liveControllers[(channel, controller)] = value;
            if (output.IsOpen)
            {
                output.Send(SoundEvent.Of(0, 0, SoundEvent.ControllerKind, channel, controller, value).Packed);
            }
        }
    }

    /// <summary>The MIDI tracks (chunks) that are silent: their notes are not played, and the ones sounding now end.</summary>
    public void SetSilentChunks(IEnumerable<int> chunks)
    {
        lock (gate)
        {
            silentChunks = [.. chunks];
            for (int channel = 0; channel < ChannelCount; channel++)
            {
                for (int key = 0; key < KeyCount; key++)
                {
                    if (silentChunks.Contains(soundingChunk[channel, key]))
                    {
                        EndNote(channel, key);
                    }
                }
            }
        }
    }

    /// <summary>Stops the sound: every sounding note ends at once.</summary>
    public void Stop()
    {
        lock (gate)
        {
            if (IsPlaying)
            {
                lastPosition = Math.Clamp(SongTimeAt(clock.Milliseconds - OutputDelayMilliseconds), floor, endAt);
            }

            IsPlaying = false;
            SilenceAll();
            // The channels go back to their plain settings, so a short preview after playing sounds as it should.
            ResetControllers();
            isQuiet = true;
        }
    }

    /// <summary>Goes on playing from another place: the notes that sound end, and the settings of the new place are sent.</summary>
    public void Seek(double milliseconds)
    {
        lock (gate)
        {
            if (!IsPlaying)
            {
                lastPosition = Math.Clamp(milliseconds, 0, endAt);
                return;
            }

            SilenceAll();
            isAtEnd = false;
            StartAt(Math.Clamp(milliseconds, 0, endAt), null);
        }
    }

    /// <summary>Plays faster or slower (50 to 150 percent); the music goes on from where it is, without a jump.</summary>
    public void SetSpeed(int percent)
    {
        lock (gate)
        {
            double now = clock.Milliseconds;
            if (IsPlaying && now > clockStart)
            {
                (songStart, clockStart) = (SongTimeAt(now), now);
            }

            SpeedPercent = Math.Clamp(percent, SlowestSpeedPercent, FastestSpeedPercent);
            speed = SpeedPercent / PercentPerWhole;
            trainer = null;
        }
    }

    /// <summary>
    /// The loop gets faster each time round, as the trainer says (<see cref="SpeedTrainer.SpeedAtPass"/>), until a new speed is set with <see cref="SetSpeed"/> or the next
    /// <see cref="Play"/>. Call it after <see cref="SetSpeed"/> and before <see cref="Play"/>; null ends it. The first pass plays at the speed set.
    /// </summary>
    public void SetSpeedTrainer(SpeedTrainer? value)
    {
        lock (gate)
        {
            trainer = value;
            loopPass = 0;
        }
    }

    /// <summary>Plays the range again and again (song milliseconds); null plays on to the end.</summary>
    public void SetLoop(double? start, double? end)
    {
        lock (gate)
        {
            loop = start is { } from && end is { } to && to - from >= ShortestLoopMilliseconds ? (from, to) : null;
        }
    }

    /// <summary>Sends what is due by the clock. Call it often (every millisecond or two) while playing.</summary>
    public void Pump()
    {
        bool hasFinished;
        bool hasLost;
        lock (gate)
        {
            hasFinished = PumpDue();
            hasLost = hasLostOutput;
            hasLostOutput = false;
        }

        if (hasLost)
        {
            OutputLost?.Invoke();
            return;
        }

        if (hasFinished)
        {
            Finished?.Invoke();
        }
    }

    private bool PumpDue()
    {
        if (!IsPlaying || timeline is null)
        {
            return false;
        }

        double now = clock.Milliseconds;
        if (!KeepsOutput(now))
        {
            return false;
        }

        double songTime = SongTimeAt(now);
        if (loop is { } range && songTime >= range.End)
        {
            SendUpTo(range.End, songTime - LateLimitMilliseconds, includesLimit: false, noteOnsBefore: NoteOnsBefore());
            SilenceNotes();
            double wrapClock = clockStart + ((range.End - songStart) / speed);
            loopPass++;
            if (trainer is { } running)
            {
                // The next time round is faster; the speed changes here, where the loop starts again, so there is no jump (and no count-in: it plays once, before the first pass).
                SpeedPercent = running.SpeedAtPass(loopPass);
                speed = SpeedPercent / PercentPerWhole;
            }

            // Far behind (the PC slept): start the loop now instead of going round it many times at once.
            // A loop with nothing but notes in it leaves the channels as they were, so the next round needs no reset and no chase: they would make its first notes late.
            StartAt(range.Start, now - wrapClock > range.End - range.Start ? now : wrapClock, sendsSettings: LoopHasSettings(range));
            songTime = SongTimeAt(now);
        }

        SendUpTo(Math.Min(songTime, endAt), songTime - LateLimitMilliseconds, noteOnsBefore: NoteOnsBefore());
        if (songTime < endAt)
        {
            return false;
        }

        if (!isAtEnd)
        {
            // The end of a played range: its notes stop there, as the song goes on after it.
            isAtEnd = true;
            SilenceNotes();
        }

        if (songTime < endAt + (TailMilliseconds * speed))
        {
            return false;
        }

        lastPosition = endAt;
        IsPlaying = false;
        return true;
    }

    /// <summary>
    /// Looks at the output once per pump. An output that was opened again since the last pump holds none of the song's settings, so the chase of the place is sent again
    /// (the notes that sound go on); one that was open and stays closed for <see cref="OutputLostMilliseconds"/> ends the play. False when the play ended.
    /// </summary>
    private bool KeepsOutput(double now)
    {
        bool wasOpened = seenOpened > 0;
        if (wasOpened && !output.IsOpen && !output.IsAvailable)
        {
            closedSince ??= now;
            if (now - closedSince.Value < OutputLostMilliseconds)
            {
                return true;
            }

            SilenceNotesWithoutOutput();
            lastPosition = Math.Clamp(SongTimeAt(now - OutputDelayMilliseconds), floor, endAt);
            IsPlaying = false;
            hasLostOutput = true;
            return false;
        }

        closedSince = null;
        int opened = output.Opened;
        if (opened != seenOpened)
        {
            seenOpened = opened;
            if (wasOpened)
            {
                SendChase();
            }
        }

        return true;
    }

    /// <summary>The device is gone: what sounded is gone with it, so only the engine's own count of sounding notes is cleared (nothing is sent).</summary>
    private void SilenceNotesWithoutOutput()
    {
        Array.Clear(sounding);
        Array.Clear(soundingChunk);
    }

    /// <summary>Sends the settings of the place that plays now (not the ones the device already holds); no note is ended and no controller reset.</summary>
    private void SendChase()
    {
        foreach (var setting in ChannelState.ChaseBefore(timeline!, next).Select(WithLiveValue))
        {
            if (!output.HasSetting(setting.Packed))
            {
                output.Send(setting.Packed);
            }
        }
    }

    /// <summary>The time from which a note-on is left out: the end of a played range or of the loop, less the edge tolerance (nothing is left out when neither is set).</summary>
    private double NoteOnsBefore()
    {
        double limit = double.PositiveInfinity;
        if (rangeEnd is { } end && end < timeline!.LengthMilliseconds)
        {
            limit = end - EdgeToleranceMilliseconds;
        }

        return loop is { } range ? Math.Min(limit, range.End - EdgeToleranceMilliseconds) : limit;
    }

    private bool LoopHasSettings((double Start, double End) range)
    {
        if (loopScan is { } scan && ReferenceEquals(scan.Song, timeline) && scan.Start == range.Start && scan.End == range.End)
        {
            return scan.HasSettings;
        }

        var events = timeline!.Events;
        bool hasSettings = false;
        for (int index = timeline.IndexAt(range.Start); index < events.Count && events[index].Milliseconds < range.End && !hasSettings; index++)
        {
            hasSettings = !events[index].IsNoteOn && !events[index].IsNoteOff;
        }

        loopScan = (timeline, range.Start, range.End, hasSettings);
        return hasSettings;
    }

    private double EndOf(SoundTimeline song)
    {
        if (runsUntilStopped && rangeEnd is null)
        {
            return double.PositiveInfinity;
        }

        double end = Math.Max(song.LengthMilliseconds, Math.Max(musicEnd, loop?.End ?? 0));
        return Math.Min(rangeEnd ?? end, end);
    }

    private double SongTimeAt(double clockMilliseconds) => songStart + ((clockMilliseconds - clockStart) * speed);

    /// <summary>
    /// Sets the channels for the place and starts the clock there. The clock starts one lead after the settings are sent (when <paramref name="clockMilliseconds"/> is null),
    /// so a long chase never makes the first notes late; a settings message the device already holds is not sent again.
    /// </summary>
    private void StartAt(double from, double? clockMilliseconds, bool sendsSettings = true)
    {
        var song = timeline!;
        next = song.IndexAt(from - EdgeToleranceMilliseconds);
        if (sendsSettings)
        {
            if (!isQuiet)
            {
                ResetControllers();
            }

            SendChase();
        }

        seenOpened = output.Opened;
        closedSince = null;
        isQuiet = false;
        (songStart, clockStart) = (from, clockMilliseconds ?? (clock.Milliseconds + LeadMilliseconds));
        (floor, lastPosition) = (from, from);
        countInClicks = [];
        countInNext = 0;
    }

    /// <summary>
    /// Sends every message up to the time (the end of a loop is not included: its notes belong to the next time round).
    /// A note-on older than <paramref name="lateBefore"/> is skipped: its time has passed; so is one at or after <paramref name="noteOnsBefore"/>.
    /// </summary>
    private void SendUpTo(double milliseconds, double lateBefore, bool includesLimit = true, double noteOnsBefore = double.PositiveInfinity)
    {
        for (; countInNext < countInClicks.Count && countInStart + countInClicks[countInNext].Milliseconds <= milliseconds; countInNext++)
        {
            Send(countInClicks[countInNext], countInStart + countInClicks[countInNext].Milliseconds < lateBefore);
        }

        var events = timeline!.Events;
        for (; next < events.Count && (events[next].Milliseconds < milliseconds || (includesLimit && events[next].Milliseconds == milliseconds)); next++)
        {
            if (events[next].IsNoteOn && events[next].Milliseconds >= noteOnsBefore)
            {
                continue;
            }

            Send(events[next], events[next].Milliseconds < lateBefore);
            Count(events[next], lateBefore + LateLimitMilliseconds - events[next].Milliseconds);
        }
    }

    /// <summary>Counts a note-on of the song: sent (with how long after its time) or skipped as late.</summary>
    private void Count(SoundEvent message, double lateness)
    {
        if (!message.IsNoteOn || silentChunks.Contains(message.Chunk))
        {
            return;
        }

        report = lateness > LateLimitMilliseconds
            ? report with { SkippedLate = report.SkippedLate + 1 }
            : report with { Played = report.Played + 1, MostLateMilliseconds = Math.Max(report.MostLateMilliseconds, lateness) };
    }

    /// <summary>Sends one message; a late note-on or one of a silent chunk is left out, and so is the note-off of a note that is not sounding.</summary>
    private void Send(SoundEvent message, bool isLate)
    {
        if (message.IsNoteOn)
        {
            if (isLate || silentChunks.Contains(message.Chunk))
            {
                return;
            }

            sounding[message.Channel, message.Data1]++;
            soundingChunk[message.Channel, message.Data1] = message.Chunk;
        }
        else if (message.IsNoteOff)
        {
            if (sounding[message.Channel, message.Data1] == 0)
            {
                return;
            }

            sounding[message.Channel, message.Data1]--;
        }

        isQuiet = false;
        output.Send(WithLiveValue(message).Packed);
        if (message.IsNoteOn)
        {
            PerfLog.NoteOnSent();
        }
    }

    /// <summary>A controller message of the song with the value a live change (<see cref="SetChannelController"/>) gave that channel's controller; any other message as it is.</summary>
    private SoundEvent WithLiveValue(SoundEvent message) =>
        message.Kind == SoundEvent.ControllerKind && liveControllers.TryGetValue((message.Channel, message.Data1), out int value) ? message with { Data2 = (byte)value } : message;

    /// <summary>Ends every note the engine started (a note struck twice gets two note-offs).</summary>
    private void SilenceNotes()
    {
        for (int channel = 0; channel < ChannelCount; channel++)
        {
            for (int key = 0; key < KeyCount; key++)
            {
                EndNote(channel, key);
            }
        }
    }

    private void EndNote(int channel, int key)
    {
        for (; sounding[channel, key] > 0; sounding[channel, key]--)
        {
            output.Send(SoundEvent.Of(0, 0, SoundEvent.NoteOffKind, channel, key, 0).Packed);
        }
    }

    /// <summary>Ends every note, also one the engine does not know of (all notes off on every channel).</summary>
    private void SilenceAll()
    {
        SilenceNotes();
        SendToEveryChannel(AllNotesOff);
    }

    private void ResetControllers() => SendToEveryChannel(ResetAllControllers);

    // An output that is not open has no sound to end and no channel to reset, and opening it costs about 400 ms (at the app's close too).
    private void SendToEveryChannel(int controller)
    {
        if (!output.IsOpen)
        {
            return;
        }

        for (int channel = 0; channel < ChannelCount; channel++)
        {
            output.Send(SoundEvent.Of(0, 0, SoundEvent.ControllerKind, channel, controller, 0).Packed);
        }
    }
}
