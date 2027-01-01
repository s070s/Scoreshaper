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
/// are not crowded with them. A pump that comes late (the PC was busy) skips the notes that are too old instead of playing them all at once; one that comes
/// more than <see cref="SleepGapMilliseconds"/> late (the PC was asleep) stops the play at the place it had reached.
/// The song ends 1.5 seconds after the end of its music (the last bar, not only the last note), so the last notes ring out.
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

    /// <summary>A pump that starts this long after the one before it ended means the PC was asleep.</summary>
    public const double SleepGapMilliseconds = 5000;

    public const string AsleepSentence = "The PC was asleep, so playing stopped here. Press Play to go on.";

    private const int ChannelCount = 16;
    private const int ResetAllControllers = 121;
    private const int AllNotesOff = 123;
    private const int ModulationController = 1;
    private const int ExpressionController = 11;
    private const int SustainController = 64;
    private const int FullControllerValue = 127;
    // The two data bytes of a pitch bend at rest (8192: the middle).
    private const int BendMiddleLow = 0;
    private const int BendMiddleHigh = 64;
    private const double PercentPerWhole = 100;

    /// <summary>A time round of a loop that was sent to its end but may still be heard (the output's delay).</summary>
    private sealed record Round(double SongStart, double ClockStart, double Speed, double Floor, double End, double HeardUntil);

    private readonly object gate = new();
    private readonly SoundingKeys sounding = new();
    private readonly Dictionary<(int Channel, int Controller), int> liveControllers = [];
    private readonly Dictionary<int, int> liveDrumVolumes = [];
    private readonly Dictionary<int, int> liveDrumPans = [];
    private int? drumPanChunk;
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
    private double lastPumpEnd;
    private double reachedPlace;
    private Round? roundBefore;

    /// <summary>Whether a person holds the key on the channel (a MIDI keyboard or the keyboard piano): its note is then left sounding.</summary>
    public Func<int, int, bool> IsKeyHeld { get; set; } = (_, _) => false;

    /// <summary>Whether a person holds a key or the pedal on the channel: it is then not cleared as a whole.</summary>
    public Func<int, bool> IsAnythingHeld { get; set; } = _ => false;

    /// <summary>Whether a person's foot holds the sustain pedal of the channel down.</summary>
    public Func<int, bool> IsPedalDown { get; set; } = _ => false;

    /// <summary>True when the play since the last <see cref="Play"/> was ended because the PC was asleep.</summary>
    public bool StoppedAfterSleep { get; private set; }

    /// <summary>The song time reached before the PC slept, where a recording has to end; null while the PC has not slept since the last <see cref="Play"/>.</summary>
    public double? PlaceBeforeSleep
    {
        get
        {
            lock (gate)
            {
                return StoppedAfterSleep || HasSlept() ? reachedPlace : null;
            }
        }
    }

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
                    lastPosition = HeardPlace();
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
                return RoundBeforeHeard() ?? SongTimeAt(clock.Milliseconds - OutputDelayMilliseconds);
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
            liveDrumVolumes.Clear();
            liveDrumPans.Clear();
            drumPanChunk = song.Drums.PanChunk(silentChunks);
            loopPass = 0;
            timeline = song;
            rangeEnd = until;
            musicEnd = endOfMusic;
            runsUntilStopped = false;
            endAt = EndOf(song);
            isAtEnd = false;
            IsPlaying = true;
            StoppedAfterSleep = false;
            double start = Math.Clamp(from, 0, endAt);
            StartAt(start, null);
            if (countIn is not null)
            {
                countInClicks = countIn.Clicks;
                countInStart = start - countIn.LengthMilliseconds;
                songStart = countInStart;
                reachedPlace = countInStart;
                // The count-in clicks on the drum channel, which the song itself may not use.
                SendFullDrumVolume();
                // The first message may have had to open the output: that time is no sleep.
                lastPumpEnd = clock.Milliseconds;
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
            if (IsPlaying && !HasSlept())
            {
                SendDueBeforeChange(songTime);
            }

            timeline = song;
            drumPanChunk = song.Drums.PanChunk(silentChunks);
            endAt = EndOf(song);
            // What is before the present time has been sent. Before the start, a note a hair before it still belongs to it, as in StartAt.
            next = song.IndexAt(Math.Max(songTime, floor - EdgeToleranceMilliseconds));
            if (IsPlaying && song.Drums.HasNotes)
            {
                // The clicks may just have been switched on in a song without drums.
                SendFullDrumVolume();
            }
        }
    }

    // What became due since the last pump is still sent from the old song, or a note is missed or left sounding. A message exactly at this time is
    // left for the new song, and the end of a loop is left to the next pump, which jumps back.
    private void SendDueBeforeChange(double songTime)
    {
        double limit = Math.Min(songTime, endAt);
        if (loop is { } range)
        {
            limit = Math.Min(limit, range.End);
        }

        SendUpTo(limit, songTime - LateLimitMilliseconds, includesLimit: false, noteOnsBefore: NoteOnsBefore());
    }

    /// <summary>
    /// Sets a controller of a channel now (a track's volume or pan moved while playing) and keeps the value for what is sent later of the song (the chase after a
    /// seek, a loop or a reopened device, and the song's own messages of that controller), until the next <see cref="Play"/> brings a song that holds it.
    /// </summary>
    public void SetChannelController(int channel, int controller, int value, int chunk = ClickTrack.ClickChunk)
    {
        lock (gate)
        {
            if (channel == DrumMix.Channel && chunk != ClickTrack.ClickChunk && controller is DrumMix.VolumeController or DrumMix.PanController)
            {
                SetDrumTrackLevel(chunk, controller, value);
                return;
            }

            liveControllers[(channel, controller)] = value;
            SendWhenOpen(SoundEvent.Of(0, 0, SoundEvent.ControllerKind, channel, controller, value));
        }
    }

    // A drum track's volume is worked into its next hits; its pan is the channel's only while it is the track that counts.
    private void SetDrumTrackLevel(int chunk, int controller, int value)
    {
        if (controller == DrumMix.VolumeController)
        {
            liveDrumVolumes[chunk] = value;
            return;
        }

        liveDrumPans[chunk] = value;
        if (chunk == drumPanChunk)
        {
            SendWhenOpen(SoundEvent.Of(0, 0, SoundEvent.ControllerKind, DrumMix.Channel, controller, value));
        }
    }

    private void SendWhenOpen(SoundEvent message)
    {
        if (output.IsOpen)
        {
            output.Send(message.Packed);
        }
    }

    /// <summary>The MIDI tracks (chunks) that are silent: their notes are not played, and the ones sounding now end.</summary>
    public void SetSilentChunks(IEnumerable<int> chunks)
    {
        lock (gate)
        {
            silentChunks = [.. chunks];
            foreach (var (channel, key, offs) in sounding.EndTracks(silentChunks))
            {
                SendNoteOffs(channel, key, offs);
            }

            ChooseDrumPan();
        }
    }

    // Mute or Solo may leave another drum track as the one whose pan counts.
    private void ChooseDrumPan()
    {
        int? chosen = timeline?.Drums.PanChunk(silentChunks);
        if (chosen == drumPanChunk)
        {
            return;
        }

        drumPanChunk = chosen;
        if (IsPlaying && chosen is { } chunk && PanOfDrumTrack(chunk) is { } pan)
        {
            SendWhenOpen(SoundEvent.Of(0, 0, SoundEvent.ControllerKind, DrumMix.Channel, DrumMix.PanController, pan));
        }
    }

    private int? PanOfDrumTrack(int chunk)
    {
        if (liveDrumPans.TryGetValue(chunk, out int live))
        {
            return live;
        }

        for (int index = next - 1; index >= 0; index--)
        {
            var message = timeline!.Events[index];
            if (message.Chunk == chunk && DrumMix.IsTrackSetting(message, DrumMix.PanController))
            {
                return message.Data2;
            }
        }

        return null;
    }

    /// <summary>Stops the sound: every sounding note ends at once.</summary>
    public void Stop()
    {
        lock (gate)
        {
            if (IsPlaying)
            {
                StoppedAfterSleep = HasSlept();
                lastPosition = HeardPlace();
            }

            IsPlaying = false;
            SilenceAll();
            // Bend, pedal and expression go back to plain. Volume and pan stay: every preview and key outside a song sends its own.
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

    /// <summary>
    /// Leaves the loop while it plays, without a break: the round that runs goes on to <paramref name="until"/> (song milliseconds; null = the end of the song).
    /// The speed trainer ends at the speed that plays now. No note is ended or struck again.
    /// </summary>
    public void EndLoop(double? until)
    {
        lock (gate)
        {
            loop = null;
            trainer = null;
            rangeEnd = until;
            if (timeline is not null)
            {
                endAt = EndOf(timeline);
            }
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
            // Read after the sending: the time a pump takes itself (opening the speakers) is no sleep.
            lastPumpEnd = clock.Milliseconds;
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

        if (HasSlept())
        {
            // Nothing of the hours in between is played: the sounding notes end and the place stays.
            Stop();
            return true;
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
            var ending = new Round(songStart, clockStart, speed, floor, range.End, HeardUntil: 0);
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
            roundBefore = ending with { HeardUntil = clockStart };
            songTime = SongTimeAt(now);
        }

        SendUpTo(Math.Min(songTime, endAt), songTime - LateLimitMilliseconds, noteOnsBefore: NoteOnsBefore());
        reachedPlace = Math.Min(songTime, endAt);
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
    private void SilenceNotesWithoutOutput() => sounding.Clear();

    /// <summary>Sends the settings of the place that plays now (not the ones the device already holds); no note is ended and no controller reset.</summary>
    private void SendChase()
    {
        var drums = timeline!.Drums;
        if (drums.HasNotes)
        {
            SendFullDrumVolume();
        }

        // The song's pedal does not lift the pedal a person holds down.
        var chase = ChannelState.ChaseBefore(timeline, next, message => DrumMix.IsOtherPan(message, drumPanChunk))
            .Where(message => !(message.Kind == SoundEvent.ControllerKind && message.Data1 == SustainController && IsPedalDown(message.Channel)));
        foreach (var setting in chase.Select(message => WithLiveValue(drums.AsSent(-1, message, drumPanChunk) ?? message)))
        {
            SendSetting(setting);
        }
    }

    private void SendFullDrumVolume() => SendSetting(DrumMix.FullVolumeSetting);

    private void SendSetting(SoundEvent setting)
    {
        if (!output.HasSetting(setting.Packed))
        {
            output.Send(setting.Packed);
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

    private bool HasSlept() => IsPlaying && clock.Milliseconds - lastPumpEnd > SleepGapMilliseconds;

    // After a sleep the clock has run on without any music, so the place reached stands.
    private double HeardPlace()
    {
        if (HasSlept())
        {
            return Math.Clamp(reachedPlace, floor, endAt);
        }

        return RoundBeforeHeard() ?? Math.Clamp(SongTimeAt(clock.Milliseconds - OutputDelayMilliseconds), floor, endAt);
    }

    // While the delayed sound of the round before is still heard, the place is one of that round; null when the present round is heard.
    private double? RoundBeforeHeard()
    {
        double heardClock = clock.Milliseconds - OutputDelayMilliseconds;
        if (roundBefore is not { } round || heardClock >= round.HeardUntil)
        {
            return null;
        }

        return Math.Clamp(round.SongStart + ((heardClock - round.ClockStart) * round.Speed), round.Floor, round.End);
    }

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
        roundBefore = null;
        (reachedPlace, lastPumpEnd) = (from, clock.Milliseconds);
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

            if (timeline.Drums.AsSent(next, events[next], drumPanChunk, liveDrumVolumes) is not { } message)
            {
                continue;
            }

            Send(message, message.Milliseconds < lateBefore);
            Count(message, lateBefore + LateLimitMilliseconds - message.Milliseconds);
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

    /// <summary>
    /// Sends one message; a late note-on or one of a silent chunk is left out, and so is the note-off of a note that is not sounding. A note-off waits while
    /// another note of its key sounds (<see cref="SoundingKeys"/>).
    /// </summary>
    private void Send(SoundEvent message, bool isLate)
    {
        if (message.IsNoteOn)
        {
            if (isLate || silentChunks.Contains(message.Chunk))
            {
                return;
            }

            SendNoteOffs(message.Channel, message.Data1, sounding.Start(message));
        }
        else if (message.IsNoteOff)
        {
            int offs = sounding.End(message);
            if (offs == 0)
            {
                return;
            }

            SendNoteOffs(message.Channel, message.Data1, offs - 1);
        }

        isQuiet = false;
        output.Send(WithLiveValue(message).Packed);
        if (message.IsNoteOn)
        {
            PerfLog.NoteOnSent();
        }
    }

    /// <summary>A controller message of the song with the value a live change (<see cref="SetChannelController"/>) gave that channel's controller; any other message as it is.</summary>
    private SoundEvent WithLiveValue(SoundEvent message)
    {
        if (DrumMix.IsTrackSetting(message, DrumMix.PanController) && liveDrumPans.TryGetValue(message.Chunk, out int pan))
        {
            return message with { Data2 = (byte)pan };
        }

        return message.Kind == SoundEvent.ControllerKind && liveControllers.TryGetValue((message.Channel, message.Data1), out int value) ? message with { Data2 = (byte)value } : message;
    }

    /// <summary>
    /// Ends every note the engine started (a note struck twice gets two note-offs). A key a person holds gets none: a note-off would end their note too,
    /// and letting the key go ends both.
    /// </summary>
    private void SilenceNotes()
    {
        foreach (var (channel, key, offs) in sounding.EndAll())
        {
            if (!IsKeyHeld(channel, key))
            {
                SendNoteOffs(channel, key, offs);
            }
        }
    }

    private void SendNoteOffs(int channel, int key, int count)
    {
        for (int sent = 0; sent < count; sent++)
        {
            output.Send(SoundEvent.Of(0, 0, SoundEvent.NoteOffKind, channel, key, 0).Packed);
        }
    }

    /// <summary>Ends every note, also one the engine does not know of (all notes off on every channel where a person holds nothing).</summary>
    private void SilenceAll()
    {
        SilenceNotes();
        // An output that is not open has no sound to end and no channel to reset, and opening it costs about 400 ms (at the app's close too).
        if (!output.IsOpen)
        {
            return;
        }

        for (int channel = 0; channel < ChannelCount; channel++)
        {
            if (!IsAnythingHeld(channel))
            {
                SendController(channel, AllNotesOff, 0);
            }
        }
    }

    private void ResetControllers()
    {
        if (!output.IsOpen)
        {
            return;
        }

        for (int channel = 0; channel < ChannelCount; channel++)
        {
            if (IsAnythingHeld(channel))
            {
                ResetWhatTheSongLeft(channel);
            }
            else
            {
                SendController(channel, ResetAllControllers, 0);
            }
        }
    }

    // A reset of all controllers would lift the person's pedal: only what the song may have left behind is set back.
    private void ResetWhatTheSongLeft(int channel)
    {
        output.Send(SoundEvent.Of(0, 0, SoundEvent.PitchBendKind, channel, BendMiddleLow, BendMiddleHigh).Packed);
        SendController(channel, ModulationController, 0);
        SendController(channel, ExpressionController, FullControllerValue);
        SendController(channel, SustainController, IsPedalDown(channel) ? FullControllerValue : 0);
    }

    private void SendController(int channel, int controller, int value) =>
        output.Send(SoundEvent.Of(0, 0, SoundEvent.ControllerKind, channel, controller, value).Packed);
}
