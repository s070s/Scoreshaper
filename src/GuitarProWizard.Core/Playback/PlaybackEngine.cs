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
/// the channels and sends the settings of that place (the chase); the clock starts a short lead later, so the first notes
/// are not crowded with the settings. A pump that comes very late (the PC was busy or asleep) skips the notes that are too
/// old instead of playing them all at once. The song ends 1.5 seconds after its last message, so the last notes ring out.
/// Every method may be called from any thread.
/// </summary>
public sealed class PlaybackEngine(ISoundOutput output, IPlaybackClock clock)
{
    public const double TailMilliseconds = 1500;
    public const double LeadMilliseconds = 25;
    public const double LateLimitMilliseconds = 200;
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
    private HashSet<int> silentChunks = [];
    private IReadOnlyList<SoundEvent> countInClicks = [];
    private int countInNext;
    private double countInStart;
    private double floor;
    private double? rangeEnd;
    private SoundTimeline? timeline;
    private int next;
    private double clockStart;
    private double songStart;
    private double speed = 1;
    private double endAt;
    private bool isAtEnd;
    private (double Start, double End)? loop;
    private double lastPosition;
    private PlayReport report = new(0, 0, 0);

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
    /// after the clicks of <paramref name="countIn"/> when there is one.
    /// </summary>
    public void Play(SoundTimeline song, double from, double? until = null, CountIn? countIn = null)
    {
        lock (gate)
        {
            SilenceAll();
            report = new PlayReport(0, 0, 0);
            timeline = song;
            rangeEnd = until;
            endAt = EndOf(song);
            isAtEnd = false;
            IsPlaying = true;
            double start = Math.Clamp(from, 0, endAt);
            StartAt(start, clock.Milliseconds + LeadMilliseconds);
            if (countIn is not null)
            {
                countInClicks = countIn.Clicks;
                countInStart = start - countIn.LengthMilliseconds;
                songStart = countInStart;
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
            StartAt(Math.Clamp(milliseconds, 0, endAt), clock.Milliseconds + LeadMilliseconds);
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
        lock (gate)
        {
            hasFinished = PumpDue();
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
        double songTime = SongTimeAt(now);
        if (loop is { } range && songTime >= range.End)
        {
            SendUpTo(range.End, songTime - LateLimitMilliseconds, includesLimit: false);
            SilenceNotes();
            double wrapClock = clockStart + ((range.End - songStart) / speed);
            // Far behind (the PC slept): start the loop now instead of going round it many times at once.
            StartAt(range.Start, now - wrapClock > range.End - range.Start ? now : wrapClock);
            songTime = SongTimeAt(now);
        }

        SendUpTo(Math.Min(songTime, endAt), songTime - LateLimitMilliseconds);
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

    private double EndOf(SoundTimeline song) => Math.Min(rangeEnd ?? song.LengthMilliseconds, song.LengthMilliseconds);

    private double SongTimeAt(double clockMilliseconds) => songStart + ((clockMilliseconds - clockStart) * speed);

    private void StartAt(double from, double clockMilliseconds)
    {
        var song = timeline!;
        ResetControllers();
        next = song.IndexAt(from);
        foreach (var setting in ChannelState.ChaseBefore(song, next))
        {
            output.Send(setting.Packed);
        }

        (songStart, clockStart) = (from, clockMilliseconds);
        (floor, lastPosition) = (from, from);
        countInClicks = [];
        countInNext = 0;
    }

    /// <summary>
    /// Sends every message up to the time (the end of a loop is not included: its notes belong to the next time round).
    /// A note-on older than <paramref name="lateBefore"/> is skipped: its time has passed.
    /// </summary>
    private void SendUpTo(double milliseconds, double lateBefore, bool includesLimit = true)
    {
        for (; countInNext < countInClicks.Count && countInStart + countInClicks[countInNext].Milliseconds <= milliseconds; countInNext++)
        {
            Send(countInClicks[countInNext], countInStart + countInClicks[countInNext].Milliseconds < lateBefore);
        }

        var events = timeline!.Events;
        for (; next < events.Count && (events[next].Milliseconds < milliseconds || (includesLimit && events[next].Milliseconds == milliseconds)); next++)
        {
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

        output.Send(message.Packed);
        if (message.IsNoteOn)
        {
            PerfLog.NoteOnSent();
        }
    }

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
