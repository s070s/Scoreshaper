using System.Globalization;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.Core.Editing;

/// <summary>How the play line is drawn: a thin line at the sounding beat, or the whole sounding bar highlighted.</summary>
public enum PlayLineStyle
{
    Line,
    Bar,
}

/// <summary>A move of the cursor from the transport buttons: to the first or last bar, the bar before or after, or one beat.</summary>
public enum PlayStep
{
    FirstBar,
    PreviousBar,
    PreviousBeat,
    NextBeat,
    NextBar,
    LastBar,
}

/// <summary>
/// Where the sound starts: the song's sound (with the metronome's clicks when it is on), the time of the cursor's beat in
/// it, where it stops (the end of the selection; null: the end of the song), the loop (null: no loop), the count-in, and
/// the MIDI tracks that are silent (muted, not soloed, or hidden). <paramref name="EndOfMusic"/> is the end of the last bar, so a play goes through the closing rests.
/// </summary>
public sealed record PlayStart(
    SoundTimeline Sound, double Milliseconds, IReadOnlyList<int> SilentChunks, double? Until = null, (double Start, double End)? Loop = null, CountIn? CountIn = null, double EndOfMusic = 0);

/// <summary>What a play that starts again while the music runs plays: see <see cref="EditorTransport.PlayAfter"/>.</summary>
public sealed record PlayChoice(bool SelectionOnly, RollTimeRange? TimeSelection, bool AtCursor);

/// <summary>The counter text right of the play row ("Bar 12 beat 3  1:42") and the tempo text next to it ("120 BPM").</summary>
public sealed record PlayCounter(string Text, string Tempo);

/// <summary>What the overlay draws while playing: the beats that sound in the shown tracks, the bar of the cursor's track, and the beat the play line stands on.</summary>
public sealed record PlayHighlight(PlayLineStyle Style, int Bar, BeatPosition? LineBeat, IReadOnlyList<BeatPosition> Beats);

/// <summary>What plays again after an edit: the written stretch, and whether it starts at its start or at the cursor inside it.</summary>
public sealed record PlayReplay(RollTimeRange Stretch, bool FromRangeStart);

/// <summary>
/// The Editor's play controls for one open song: where playing starts (always the cursor), which beats sound at a time of
/// the sound, whether the window follows the play line, when an entered note is heard, and which tracks are muted. The
/// cursor moves with the sound, so pause and play again go on from where it stopped; Stop puts it back where playing began.
/// The sound itself stays with the app's player.
/// </summary>
public sealed class EditorTransport : IDisposable
{
    private const double MillisecondsPerSecond = 1000;
    private const double PercentPerWhole = 100;
    private const int SecondsPerMinute = 60;
    private const string NotPlayedInOneStretch =
        "These bars are not played one after the other because of the endings or jumps. Choose other bars, or switch Play repeats off.";

    /// <summary>The line for a play in which no track with notes is heard.</summary>
    public const string EveryTrackMutedSentence =
        "Every track with notes is muted, so you hear no notes. Press M or S in the track strip to hear them again.";

    /// <summary>The same, when hidden tracks are part of the reason.</summary>
    public const string MutedOrHiddenSentence = "Every track with notes is muted or hidden, and Mute hidden tracks is on.";

    private readonly EditorScreen screen;
    private readonly EditorPlayback playback;
    private KeptStart? origin;
    private PausedPlace? pausedAt;
    // The song time heard last, and the one the music paused at: a bar that is played twice is taken up again in the same round.
    private double? heardAt;
    private double? resumeAt;
    private RollTimeMap? timeMap;

    /// <summary>Where playing began, for Stop: the track and its beat; no beat means the end of the song.</summary>
    private sealed record KeptStart(int Track, BeatPosition? Beat);

    /// <summary>Where the cursor stood when the music paused; the string, the line and the staff are not part of the place.</summary>
    private sealed record PausedPlace(int Track, int Voice, int Bar, int Beat);

    public EditorTransport(EditorScreen screen)
    {
        this.screen = screen;
        playback = new EditorPlayback(screen.Score, screen.History.ReadGate);
        screen.History.Changed += OnSongChanged;
        screen.BarsChanged += KeepPlayedStretches;
    }

    /// <summary>Raised when an edit, undo or redo stopped the playing, because the sound no longer matches the song.</summary>
    public event Action? SongChanged;

    public PlayLineStyle LineStyle { get; set; } = PlayLineStyle.Line;

    /// <summary>A note entered or changed with the keyboard is heard (NOT-020).</summary>
    public bool HearsEntries { get; set; } = true;

    /// <summary>Tracks that are hidden in the Editor are silent when playing (LAY-046).</summary>
    public bool MutesHiddenTracks { get; set; }

    public bool IsPlaying
    {
        get;
        private set
        {
            field = value;
            screen.KeepsRestsClosed = value;
        }
    }

    /// <summary>Playing goes round: the selection when playing it, else the whole song.</summary>
    public bool Loops { get; set; }

    /// <summary>True when the play that started last plays only the selected beats; a restart (a changed setting) then plays the selection again.</summary>
    public bool PlaysSelection { get; private set; }

    /// <summary>The stretch of the piano roll's ruler the play that started last plays, or null when it plays something else.</summary>
    public RollTimeRange? PlayedTimeSelection { get; private set; }

    // The written time of the selected beats that played, kept because an edit replaces or empties the selection.
    private RollTimeRange? playedBeats;

    /// <summary>
    /// The same kind of play again after an edit: the stretch of the ruler, or that of the selected beats, from the cursor when it is inside
    /// and else from its start. Null when a plain play ran (it starts at the cursor as usual).
    /// </summary>
    public PlayReplay? Replay()
    {
        if ((PlayedTimeSelection ?? playedBeats) is not { } stretch)
        {
            return null;
        }

        var cursor = screen.Cursor;
        if (cursor.IsAtEnd || cursor.CurrentBeat is not { } beat)
        {
            return new PlayReplay(stretch, FromRangeStart: true);
        }

        long tick = (long)Math.Round(screen.Score.MasterBars[cursor.Bar].Start + beat.PlaybackStart);
        var written = stretch.Normalized();
        bool isInside = tick >= written.Start && tick < written.End;
        return new PlayReplay(stretch, FromRangeStart: !isInside);
    }

    /// <summary>
    /// What to play when the running play starts again. After a move of the cursor (<paramref name="hasMoved"/>) it is a plain play from the new place,
    /// so the selection or the stretch is left; a changed setting keeps what was playing.
    /// </summary>
    public PlayChoice PlayAfter(bool hasMoved) =>
        hasMoved
            ? new PlayChoice(SelectionOnly: false, TimeSelection: null, AtCursor: true)
            : new PlayChoice(PlaysSelection, PlayedTimeSelection, AtCursor: false);

    /// <summary>Bars were put in or taken out: the stretches that play again stay on the same music, as the loop does.</summary>
    private void KeepPlayedStretches(RollBarChange change)
    {
        PlayedTimeSelection = RollSync.KeepTimeRange(PlayedTimeSelection, change);
        playedBeats = RollSync.KeepTimeRange(playedBeats, change);
    }

    /// <summary>From the first selected beat's start to the last selected beat's end, in written ticks.</summary>
    private RollTimeRange? WrittenRangeOfSelection()
    {
        var beats = screen.Selection.Items.Select(item => Selection.Find(screen.Score, item.Position)).OfType<Beat>().ToList();
        if (beats.Count == 0)
        {
            return null;
        }

        double start = beats.Min(beat => beat.Voice.Bar.MasterBar.Start + beat.PlaybackStart);
        double end = beats.Max(beat => beat.Voice.Bar.MasterBar.Start
            + (EditorPlayback.FillsItsBar(beat) ? beat.Voice.Bar.MasterBar.CalculateDuration() : beat.PlaybackStart + beat.PlaybackDuration));
        return new RollTimeRange((long)Math.Round(start), (long)Math.Round(end));
    }

    /// <summary>
    /// The stretch the speed trainer goes round: the set loop, else the time selection of the roll (null: none, or the roll is not shown), else the selected
    /// music when it covers more than one beat, else the whole song. A loop over the whole song (F9 in the roll stores one) gives way to a selection.
    /// Nothing is stored as the song's loop.
    /// </summary>
    public RollTimeRange? TrainerRange(RollTimeRange? timeSelection)
    {
        var wholeSong = RollLoopRules.WholeSong(TimeMap);
        var selected = timeSelection is { IsEmpty: false } ? timeSelection.Normalized() : SelectedMusicOfMoreThanOneBeat();
        var loop = LoopToPlay();
        bool isLoopUsed = loop is not null && (selected is null || loop != wholeSong);
        return isLoopUsed ? loop : selected ?? wholeSong;
    }

    /// <summary>The time of the selected beats as they are written (a grace note shortens what is played, not this); null for one beat or none.</summary>
    private RollTimeRange? SelectedMusicOfMoreThanOneBeat()
    {
        var beats = screen.Selection.Items.Select(item => Selection.Find(screen.Score, item.Position)).OfType<Beat>()
            .Where(beat => beat.GraceType == GraceType.None).ToList();
        double StartOf(Beat beat) => beat.Voice.Bar.MasterBar.Start + beat.DisplayStart;
        if (beats.Select(StartOf).Distinct().Count() < 2)
        {
            return null;
        }

        return new RollTimeRange((long)Math.Round(beats.Min(StartOf)), (long)Math.Round(beats.Max(beat => StartOf(beat) + beat.DisplayDuration)));
    }

    /// <summary>
    /// The loop set with "Loop these bars" (or on the roll's ruler), kept inside the song, or null when none is set. While <see cref="Loops"/> is on, F9 plays
    /// this loop; without one it loops the selection, else the whole song.
    /// </summary>
    public RollTimeRange? LoopToPlay() => RollLoopRules.KeptInside(screen.Loop, TimeMap);

    /// <summary>The first and last bar (counted from 0) of the loop the band above the music shows; null when no loop is set.</summary>
    public (int First, int Last)? LoopBars() => LoopToPlay() is { } loop ? RollLoopRules.BarsOf(loop, TimeMap) : null;

    /// <summary>The song plays with its repeats and jumps as written (the default); off, it plays straight through, each bar once.</summary>
    public bool PlaysRepeats
    {
        get => playback.PlaysRepeats;
        set => playback.PlaysRepeats = value;
    }

    /// <summary>The metronome clicks every beat while playing.</summary>
    public bool HasMetronome { get; set; }

    /// <summary>A bar of clicks comes before the music.</summary>
    public bool HasCountIn { get; set; }

    /// <summary>How loud the metronome's clicks and the count-in are, in percent of the usual click (FR-M12).</summary>
    public int MetronomeVolumePercent { get; set; } = ClickTrack.LoudestVolumePercent;

    /// <summary>The sound of the metronome's clicks and the count-in (Click or Claves).</summary>
    public ClickSound MetronomeSound { get; set; } = ClickSound.Click;

    /// <summary>How many bars the count-in clicks: 1 or 2.</summary>
    public int CountInBars { get; set; } = ClickSounds.OneBar;

    private double playFrom;
    // Where the play that started last ends (null: the end of the last played bar), and whether it goes round.
    private double? playsUntil;
    private (double Start, double End)? playedLoop;
    // A selection or a stretch of the ruler plays: without Loop it stops at its own end.
    private bool endsWithStretch;
    private SoundStretch? playingStretch;
    private (SoundTimeline Plain, SoundStretch? Stretch, SoundTimeline Fitted)? lastFit;
    private IReadOnlyList<PlayedBar> playedBars = [];
    private CountIn? countInAtFullVolume;

    private int openHolds;

    /// <summary>True while a menu, a box or a window works on the cursor's place: the player leaves the cursor alone then.</summary>
    private bool IsCursorHeld => openHolds > 0;

    /// <summary>
    /// Keeps the playing song from moving the cursor until the result is disposed (a click or a menu may still move it). Holds are counted,
    /// so the cursor follows again only when the last one is given back; while the song is stopped a hold changes nothing.
    /// </summary>
    public IDisposable HoldCursor()
    {
        openHolds++;
        return new CursorHold(this);
    }

    private sealed class CursorHold(EditorTransport transport) : IDisposable
    {
        private EditorTransport? held = transport;

        public void Dispose()
        {
            if (held is { openHolds: > 0 })
            {
                held.openHolds--;
            }

            held = null;
        }
    }

    /// <summary>The user scrolled, so the window stays where it is until <see cref="ResumeFollowing"/>.</summary>
    public bool IsFollowPaused { get; private set; }

    public PlayHighlight? Highlight { get; private set; }

    /// <summary>
    /// Keys that move the cursor while playing: the sound starts again from the new place. Another track is no other place, so the music goes on;
    /// only a take being recorded (<paramref name="isTakeRunning"/>) ends with it, because its notes belong to the track it began in.
    /// </summary>
    public static bool RestartsPlay(EditorAction action, bool isTakeRunning = false) => action is EditorAction.PreviousBeat or EditorAction.NextBeat
        or EditorAction.PreviousBar or EditorAction.NextBar or EditorAction.BarStart or EditorAction.BarEnd
        or EditorAction.SongStart or EditorAction.SongEnd or EditorAction.PreviousSection or EditorAction.NextSection
        || (isTakeRunning && action is EditorAction.PreviousTrack or EditorAction.NextTrack);

    public void Dispose()
    {
        screen.History.Changed -= OnSongChanged;
        screen.BarsChanged -= KeepPlayedStretches;
        openHolds = 0; // the song is closed: a hold given back later does nothing
    }

    /// <summary>Makes the song's sound now, while nothing happens (a short wait after the last edit), so Play starts at once. False with no change when it cannot be made.</summary>
    public bool PrepareAhead() => playback.TryPrepare(out _, out _);

    /// <summary>
    /// The same, but only the writing of the MIDI bytes waits (it reads the live song); reading them runs on a pool thread, so the window is not held
    /// for more than that. Play uses the result when it is there, else waits for it.
    /// </summary>
    public void PrepareAheadInBackground() => playback.PrepareInBackground(HasMetronome ? MetronomeVolumePercent : null, MetronomeSound);

    /// <summary>The MIDI tracks that are silent now: muted or not soloed in the mixer, and hidden tracks when those are muted.</summary>
    public IReadOnlyList<int> SilentChunks()
    {
        return [.. PlaybackMix.SilentChunks(SilentTrackNumbers())];
    }

    private List<int> SilentTrackNumbers()
    {
        var hidden = Enumerable.Range(0, screen.Score.Tracks.Count).Where(IsHiddenAndMuted);
        return [.. hidden.Union(screen.Mixer.SilentTracks()).Order()];
    }

    /// <summary>
    /// Why a play of this song has no notes to hear: every track with notes is muted, not soloed or hidden. "" when one of them is heard, and for a
    /// song without any note, where silence is no surprise.
    /// </summary>
    public string NothingHeardSentence()
    {
        var withNotes = Enumerable.Range(0, screen.Score.Tracks.Count).Where(track => RollLoopRules.HasNotes(screen.Score.Tracks[track])).ToList();
        var muted = screen.Mixer.SilentTracks();
        bool isHeard = withNotes.Any(track => !muted.Contains(track) && !IsHiddenAndMuted(track));
        if (withNotes.Count == 0 || isHeard)
        {
            return "";
        }

        return withNotes.Any(IsHiddenAndMuted) ? MutedOrHiddenSentence : EveryTrackMutedSentence;
    }

    private bool IsHiddenAndMuted(int track) => MutesHiddenTracks && !screen.ShownTracks.Contains(track);

    /// <summary>
    /// Plays from the cursor's beat (the first time its bar is played; from the start of the last bar when the cursor is at the end of the song), or only the selected beats when
    /// <paramref name="selectionOnly"/>. With <paramref name="fromFirstNote"/> a cursor before the first note that is heard starts at that note (FR-M21).
    /// Start is null, with a plain sentence, when there is nothing to play there. <paramref name="continues"/> is the same play started again after an edit:
    /// it goes on from the cursor, and Stop still goes back to where it began.
    /// </summary>
    public (PlayStart? Start, string Problem) Begin(bool selectionOnly = false, bool fromFirstNote = false, bool continues = false)
    {
        var cursor = screen.Cursor;
        if (selectionOnly && screen.Selection.IsEmpty)
        {
            return (null, "Select the notes to play first.");
        }

        if (!playback.TryPrepare(out var sound, out string problem))
        {
            return (null, problem);
        }

        bool loops = Loops;
        var positions = screen.Selection.Items.Select(item => item.Position);
        var range = selectionOnly ? playback.RangeOf(positions, isLoop: loops) : null;
        // A selection too short to go round plays once, to the end it has without Loop.
        if (selectionOnly && loops && !IsLongEnoughToLoop(range))
        {
            loops = false;
            range = playback.RangeOf(positions, isLoop: false);
        }

        var (track, place) = StartPlace(fromFirstNote && !continues);
        var starts = selectionOnly ? [] : playback.StartsInMilliseconds(track, place);
        if (range is null && starts.Count == 0)
        {
            return (null, selectionOnly ? NotPlayedInOneStretch : "This place cannot be played.");
        }

        double from = range?.Start ?? StartAfterPause(starts);
        var loop = loops ? range ?? (0, SongEndMilliseconds(sound!)) : ((double, double)?)null;
        KeepStart(continues);
        IsPlaying = true;
        // A play that only goes on after an edit or a changed setting leaves the view where the person scrolled it.
        IsFollowPaused = continues && IsFollowPaused;
        PlaysSelection = selectionOnly;
        PlayedTimeSelection = null;
        playedBeats = selectionOnly ? WrittenRangeOfSelection() : null;
        playingStretch = StretchOf(from, loop, range?.End);
        int countedTrack = selectionOnly ? screen.Selection.Items[0].Position.Track : track;
        // The same play going on (a setting or an edit) gets no count-in.
        var countIn = HasCountIn && !continues ? CountInAt(from, countedTrack, MetronomeVolumePercent) : null;
        var start = new PlayStart(SoundNow(), from, SilentChunks(), loops ? null : range?.End, loop, countIn, SongEndMilliseconds(sound!));
        endsWithStretch = selectionOnly;
        RememberStart(start, countedTrack);
        return (start, "");
    }

    // The engine throws a shorter loop away and would then play on to the end of the song.
    private static bool IsLongEnoughToLoop((double Start, double End)? span) =>
        span is { } found && found.End - found.Start >= PlaybackEngine.ShortestLoopMilliseconds;

    /// <summary>True when bars are selected, so Export as audio can offer them.</summary>
    public bool HasBarSelection => !screen.Selection.IsEmpty;

    /// <summary>
    /// What Export as audio renders: the song as it plays now (repeats as written, the metronome's clicks when it is on, muted and unsoloed tracks silent), the whole song at
    /// 100 percent or only the selected bars from the first to the last, with the count-in when it is on. Nothing starts and the cursor stays. Start is null, with a plain sentence, when nothing can be exported.
    /// </summary>
    public (PlayStart? Start, string Problem) ExportStart(bool selectedBarsOnly)
    {
        if (!playback.TryPrepare(out _, out string problem))
        {
            return (null, problem);
        }

        double from = 0;
        double? until = null;
        if (selectedBarsOnly)
        {
            if (SelectedBarsMilliseconds() is not { } span)
            {
                return (null, screen.Selection.IsEmpty ? "Select the bars to export first." : NotPlayedInOneStretch);
            }

            (from, until) = (span.From, span.Until);
        }

        var sound = until is { } end ? playback.Fit(PlainSoundNow(), new SoundStretch([from], end, HeldAt: from)) : PlainSoundNow();
        var countIn = HasCountIn ? CountInAt(from, screen.Cursor.Track, MetronomeVolumePercent) : null;
        return (new PlayStart(sound, from, SilentChunks(), until, null, countIn), "");
    }

    /// <summary>The time of the selected bars (the first selected bar to the end of the last one), with the repeats inside them played as written; null when nothing is selected.</summary>
    private (double From, double Until)? SelectedBarsMilliseconds()
    {
        var bars = screen.Score.MasterBars;
        if (screen.Selection.IsEmpty || bars.Count == 0)
        {
            return null;
        }

        int first = Math.Clamp(screen.Selection.Items.Min(item => item.Position.Bar), 0, bars.Count - 1);
        int last = Math.Clamp(screen.Selection.Items.Max(item => item.Position.Bar), 0, bars.Count - 1);
        return playback.RangeOfLoopTicks((long)bars[first].Start, (long)(bars[last].Start + bars[last].CalculateDuration()));
    }

    /// <summary>The end of the last bar, so the rests after the last note count; the sound alone ends at its last note.</summary>
    private double SongEndMilliseconds(SoundTimeline sound)
    {
        var bars = playback.PlayedBars();
        return bars.Count == 0 ? sound.LengthMilliseconds : Math.Max(sound.LengthMilliseconds, bars[^1].EndMilliseconds);
    }

    /// <summary>
    /// The cursor's beat, or the first note that is heard (of any track) when asked and the cursor is before it (FR-M21), with the track the place
    /// is in; without such a note it is the cursor. A cursor at the end of the song starts at the start of the last bar.
    /// </summary>
    private (int Track, PlayPosition Place) StartPlace(bool fromFirstNote)
    {
        var cursor = screen.Cursor;
        if (cursor.IsAtEnd)
        {
            return (cursor.Track, new PlayPosition(Math.Max(0, cursor.Bar - 1), 0));
        }

        var place = CursorPlayPosition();
        if (!fromFirstNote || FirstHeardNote() is not { } first)
        {
            return (cursor.Track, place);
        }

        // Compared by time, as the two places can be in two tracks.
        return TickOf(cursor.Track, place) < TickOf(first.Track, first.Place) ? first : (cursor.Track, place);
    }

    /// <summary>The earliest note of the tracks that are heard, or null when they have none.</summary>
    private (int Track, PlayPosition Place)? FirstHeardNote()
    {
        var silent = SilentTrackNumbers();
        (int Track, PlayPosition Place)? earliest = null;
        foreach (int track in Enumerable.Range(0, screen.Score.Tracks.Count).Where(track => !silent.Contains(track)))
        {
            if (playback.FirstNote(track) is { } place && (earliest is not { } found || TickOf(track, place) < TickOf(found.Track, found.Place)))
            {
                earliest = (track, place);
            }
        }

        return earliest;
    }

    /// <summary>The written tick where the beat of the place starts; the start of its bar when the voice does not have that beat.</summary>
    private double TickOf(int track, PlayPosition place)
    {
        var bar = screen.Score.Tracks[track].Staves[place.Staff].Bars[place.Bar];
        double barStart = screen.Score.MasterBars[place.Bar].Start;
        if (place.Voice >= bar.Voices.Count || place.Beat >= bar.Voices[place.Voice].Beats.Count)
        {
            return barStart;
        }

        return barStart + bar.Voices[place.Voice].Beats[place.Beat].PlaybackStart;
    }

    /// <summary>The cursor's beat, counted in the voice the cursor is in.</summary>
    private PlayPosition CursorPlayPosition() => new(screen.Cursor.Bar, screen.Cursor.Beat, screen.Cursor.VoiceIndex, screen.Cursor.StaffIndex);

    /// <summary>
    /// Plays a stretch of written time from the piano roll's ruler (FR-M02, FR-M05, FR-M29): from its start (<paramref name="fromRangeStart"/>) or from the cursor's beat,
    /// once up to its end, or round and round between its two ends when <paramref name="loops"/>. A loop whose end lies at or before the cursor's time starts at the
    /// loop's start, or with <paramref name="playsFromCursor"/> (Play from bar) the song plays from the cursor to its end without the loop.
    /// Start is null, with a plain sentence, when it cannot be played.
    /// </summary>
    public (PlayStart? Start, string Problem) BeginTicks(RollTimeRange range, bool loops, bool fromRangeStart, bool isTimeSelection = false, bool playsFromCursor = false, bool continues = false)
    {
        if (!playback.TryPrepare(out var sound, out string problem))
        {
            return (null, problem);
        }

        // A loop plays the repeats inside it as written (SS-ED4-LOOP-CORE); a range played once stops before a repeat.
        var ticks = range.Normalized();
        // A stretch too short to go round plays once.
        if (loops && playback.RangeOfLoopTicks(ticks.Start, ticks.End) is { } round && !IsLongEnoughToLoop(round))
        {
            loops = false;
        }

        var found = loops ? playback.RangeOfLoopTicks(ticks.Start, ticks.End) : playback.RangeOfTicks(ticks.Start, ticks.End);
        if (found is not { } span)
        {
            return (null, loops ? NotPlayedInOneStretch : "This stretch of time cannot be played.");
        }

        var cursor = screen.Cursor;
        double from = span.From;
        bool goesRound = loops;
        if (!fromRangeStart)
        {
            var (track, place) = StartPlace(fromFirstNote: false);
            var starts = playback.StartsInMilliseconds(track, place);
            if (starts.Count == 0)
            {
                return (null, "This place cannot be played.");
            }

            from = StartAfterPause(starts);
            if (loops && from >= span.Until - PlaybackEngine.EdgeToleranceMilliseconds)
            {
                goesRound = !playsFromCursor;
                from = playsFromCursor ? from : span.From;
            }
        }

        KeepStart(continues);
        IsPlaying = true;
        IsFollowPaused = continues && IsFollowPaused;
        PlaysSelection = false;
        PlayedTimeSelection = isTimeSelection ? range : null;
        playedBeats = null;
        var loop = goesRound ? span : ((double, double)?)null;
        // A range played once stops at its end; a loop that was left out leaves the song to play to its own end.
        double? until = loops ? null : span.Until;
        playingStretch = StretchOf(from, loop, until);
        var countIn = HasCountIn && !continues ? CountInAt(from, cursor.Track, MetronomeVolumePercent) : null;
        var start = new PlayStart(SoundNow(), from, SilentChunks(), until, loop, countIn, SongEndMilliseconds(sound!));
        // The speed trainer goes round the set loop as a stretch; that one goes on without Loop.
        endsWithStretch = isTimeSelection && ticks != LoopToPlay();
        RememberStart(start, cursor.Track);
        return (start, "");
    }

    /// <summary>
    /// The counter right of the play row (SS-ED4-COUNTERS) while playing: the bar and beat that sound at the time heard (song milliseconds) and the time that has gone in real
    /// seconds at the chosen speed ("Bar 12 beat 3  1:42"), and the tempo of that bar next to it ("120 BPM"). Before the start (a count-in) it reads the first beat.
    /// </summary>
    public PlayCounter CounterAt(double heardMilliseconds, int speedPercent)
    {
        double songMilliseconds = Math.Max(0, heardMilliseconds);
        double shown = ShownTime(songMilliseconds);
        long tick = playback.WrittenTickAt(shown) ?? 0;
        // A grace note before the beat belongs to the bar it stands in, though the bar before still runs.
        var place = playback.PositionAt(screen.Cursor.Track, shown, screen.Cursor.ActiveVoice, screen.Cursor.StaffIndex);
        if (place is not null && !IsInBar(screen.Score.MasterBars[place.Bar], tick))
        {
            string firstBeat = string.Create(CultureInfo.InvariantCulture, $"Bar {place.Bar + 1} beat 1");
            return CounterFor(firstBeat, screen.Score, tick, songMilliseconds, speedPercent);
        }

        return CounterOf(TimeMap, screen.Score, tick, songMilliseconds, speedPercent);
    }

    private static bool IsInBar(MasterBar bar, long tick) => tick >= bar.Start && tick < bar.Start + bar.CalculateDuration();

    /// <summary>
    /// The time whose beat is shown: the time heard, but once a play that does not go round has reached its end, the last moment before it, so the last
    /// played beat stays shown while the sound dies away.
    /// </summary>
    private double ShownTime(double heardMilliseconds) =>
        EndOfPlay() is { } end && heardMilliseconds >= end ? end - 1 : heardMilliseconds;

    private double? EndOfPlay() => playedLoop is not null ? null : playsUntil ?? playback.LastPlayedBarEnd;

    /// <summary>The same counter while nothing plays: the bar and beat of the cursor, and its time when the song's sound is made (a fresh edit leaves it out: 0:00).</summary>
    public PlayCounter CounterAtCursor(int speedPercent)
    {
        var cursor = screen.Cursor;
        int lastBar = screen.Score.MasterBars.Count - 1;
        if (lastBar < 0 || cursor.IsAtEnd || cursor.CurrentBeat is not { } beat)
        {
            long barStart = TimeMap.BarCount == 0 ? 0 : TimeMap.BarStart(Math.Clamp(cursor.Bar, 0, Math.Max(0, lastBar)));
            // Past the last beat Play starts at the last bar, so that is the time shown.
            var lastBarStarts = lastBar >= 0 && cursor.IsAtEnd ? playback.StartsInMilliseconds(cursor.Track, StartPlace(fromFirstNote: false).Place) : [];
            return CounterOf(TimeMap, screen.Score, barStart, lastBarStarts.Count == 0 ? 0 : lastBarStarts[0], speedPercent);
        }

        long tick = (long)Math.Round(screen.Score.MasterBars[cursor.Bar].Start + beat.PlaybackStart);
        var starts = playback.StartsInMilliseconds(cursor.Track, CursorPlayPosition());
        // The cursor knows its bar: in a bar that is too long the time of its last notes is already that of the next bar.
        string place = string.Create(CultureInfo.InvariantCulture, $"Bar {cursor.Bar + 1} beat {EditorToolbar.BeatNumber(beat)}");
        long tempoTick = Math.Min(tick, TimeMap.BarEnd(cursor.Bar) - 1);
        return CounterFor(place, screen.Score, tempoTick, starts.Count == 0 ? 0 : starts[0], speedPercent);
    }

    /// <summary>The words of the counter for a written tick and the song time of it: bar and beat counted from 1, the real time at the speed as minutes:seconds, and the tempo at the tick.</summary>
    public static PlayCounter CounterOf(RollTimeMap time, Score score, long tick, double songMilliseconds, int speedPercent)
    {
        string[] barAndBeat = time.BarBeatText(tick).Split('.');
        return CounterFor($"Bar {barAndBeat[0]} beat {barAndBeat[1]}", score, tick, songMilliseconds, speedPercent);
    }

    private static PlayCounter CounterFor(string place, Score score, long tempoTick, double songMilliseconds, int speedPercent)
    {
        double realSeconds = songMilliseconds / MillisecondsPerSecond * (PercentPerWhole / Math.Max(1, speedPercent));
        int wholeSeconds = (int)realSeconds;
        string clock = string.Create(CultureInfo.InvariantCulture, $"{wholeSeconds / SecondsPerMinute}:{wholeSeconds % SecondsPerMinute:00}");
        string text = $"{place}  {clock}";
        return new PlayCounter(text, score.MasterBars.Count == 0 ? "" : RollPlayLine.TempoText(score, tempoTick));
    }

    /// <summary>The bars as ticks for the counter and the loop; made again after a change of the song.</summary>
    private RollTimeMap TimeMap => timeMap ??= RollTimeMap.From(screen.Score);

    /// <summary>The written tick (alphaTab ticks) that sounds at the time, in milliseconds into the song; null when none does (FR-M03).</summary>
    public long? WrittenTickAt(double milliseconds) => playback.WrittenTickAt(milliseconds);

    /// <summary>How the song plays its bars now, for a take: a fixed copy, so a later change of the song cannot empty it.</summary>
    public RollPlayOrder PlayOrderForTake() => new(playback.FixedWrittenTickMap(), playback.PlayedBars(), TimeMap.SongEnd);

    /// <summary>The bars in the order they play, in milliseconds (a repeated bar is there once per time it plays); empty before the song is prepared.</summary>
    public IReadOnlyList<PlayedBar> PlayedBars() => playback.PlayedBars();

    /// <summary>
    /// For each written bar the time in seconds at which it starts and ends the first time it is played, for the waveform strip under the overview.
    /// A bar that is never played (a jump skips it) has none. Null while the song's sound is not made (it never waits for it).
    /// </summary>
    public IReadOnlyList<(double Start, double End)?>? BarTimes()
    {
        var bars = screen.Score.MasterBars;
        if (!playback.IsPrepared || bars.Count == 0)
        {
            return null;
        }

        return [.. bars.Select(BarTime)];
    }

    private (double Start, double End)? BarTime(MasterBar bar)
    {
        if (playback.RangeOfTicks((long)bar.Start, (long)(bar.Start + bar.CalculateDuration())) is not { } range)
        {
            return null;
        }

        return (range.From / MillisecondsPerSecond, range.Until / MillisecondsPerSecond);
    }

    /// <summary>
    /// What the beat dot of the play row shows at the time heard (song milliseconds, before the start during a count-in): it follows the count-in's clicks while the
    /// count-in plays and the metronome's after that, whatever the click volume. None when the metronome is off, nothing plays, or between beats.
    /// </summary>
    public ClickBeat BeatDotAt(double heardMilliseconds)
    {
        if (!IsPlaying || heardMilliseconds >= EndOfPlay())
        {
            return ClickBeat.None;
        }

        // Once the start is reached the count-in is over: a loop comes by the same song times again without it.
        if (heardMilliseconds >= playFrom)
        {
            countInAtFullVolume = null;
        }

        if (countInAtFullVolume is { } countIn && heardMilliseconds < playFrom && heardMilliseconds >= playFrom - countIn.LengthMilliseconds)
        {
            return ClickTrack.CountInBeatAt(countIn, playFrom, heardMilliseconds);
        }

        // A loop that started in its middle goes back to a place before the start: the metronome is there too.
        bool isMetronomeShown = HasMetronome && (heardMilliseconds >= playFrom || Loops);
        return isMetronomeShown ? ClickTrack.BeatAt(playedBars, heardMilliseconds) : ClickBeat.None;
    }

    /// <summary>
    /// Keeps what <see cref="BeatDotAt"/> needs of the play that started last, so a tick does not make it again: where it begins, the bars, and its count-in made again at full volume
    /// (the dot follows the beats even when the click volume is Off, which leaves the real count-in without clicks).
    /// </summary>
    private void RememberStart(PlayStart start, int countedTrack)
    {
        playFrom = start.Milliseconds;
        playsUntil = start.Until;
        playedLoop = start.Loop;
        playedBars = playback.PlayedBars();
        countInAtFullVolume = start.CountIn is null ? null : CountInAt(playFrom, countedTrack, ClickTrack.LoudestVolumePercent);
    }

    /// <summary>
    /// Loop was switched off while the music plays: the round that runs is the last one, and it goes on without a break. WasLooped is false when
    /// nothing goes round (then nothing changes); Until is where the play ends now (null: the end of the song). Ask <see cref="SoundNow"/> again after it.
    /// </summary>
    public (bool WasLooped, double? Until) EndLoop()
    {
        Loops = false;
        if (!IsPlaying || playedLoop is not { } loop)
        {
            return (false, null);
        }

        double? until = endsWithStretch ? loop.End : null;
        // After the count-in the beat dot counts from where the rounds began, which may lie before where the play began.
        if (countInAtFullVolume is null)
        {
            playFrom = Math.Min(playFrom, loop.Start);
        }

        playsUntil = until;
        playedLoop = null;
        playingStretch = StretchOf(playFrom, null, until);
        return (true, until);
    }

    /// <summary>The song's sound as it plays now: with the metronome's clicks when it is on, and the edges of what is played put right (call after Begin).</summary>
    public SoundTimeline SoundNow()
    {
        var plain = PlainSoundNow();
        // Asked again while the same stretch plays: the fitted sound is kept until the sound or the stretch changes.
        if (lastFit is not { } kept || !ReferenceEquals(kept.Plain, plain) || !ReferenceEquals(kept.Stretch, playingStretch))
        {
            lastFit = (plain, playingStretch, playback.Fit(plain, playingStretch));
        }

        return lastFit.Value.Fitted;
    }

    private SoundTimeline PlainSoundNow() => playback.TryPrepare(out var sound, out _) && HasMetronome ? playback.WithClicks(MetronomeVolumePercent, MetronomeSound) : sound!;

    /// <summary>The stretch of a play: a loop also starts again at its own start, and strikes there what is held into it.</summary>
    private static SoundStretch StretchOf(double from, (double Start, double End)? loop, double? until) => loop is { } range
        ? new SoundStretch([from, range.Start], range.End, range.Start)
        : new SoundStretch([from], until ?? double.PositiveInfinity, HeldAt: null);

    /// <summary>
    /// One or two bars of clicks before the start, on the song's own beats (the same ones the metronome clicks). A start at a grace note before the beat
    /// counts for the bar of that note, and the music comes in the grace note's time early.
    /// </summary>
    private CountIn? CountInAt(double milliseconds, int track, int volumePercent)
    {
        double counted = playback.BarStartBehindGrace(track, milliseconds) ?? milliseconds;
        var countIn = ClickTrack.CountInBefore(playback.PlayedBars(), counted, volumePercent, MetronomeSound, CountInBars);
        return countIn is null ? null : countIn with { LengthMilliseconds = countIn.LengthMilliseconds - (counted - milliseconds) };
    }

    /// <summary>The sound stopped: the cursor stays where it is, so the next play goes on from there.</summary>
    public void Pause()
    {
        // The window pauses also when nothing plays (before a Stop, say): only the end of the music is remembered.
        if (IsPlaying)
        {
            pausedAt = PlaceOfCursor();
            resumeAt = heardAt;
        }

        IsPlaying = false;
        Highlight = null;
    }

    /// <summary>
    /// The sound stopped for good: the cursor goes back to where playing began, unless it is held, or the person moved it to another place after the
    /// music paused.
    /// </summary>
    public void Stop()
    {
        Pause();
        bool hasMovedOn = pausedAt is not null && pausedAt != PlaceOfCursor();
        var kept = origin;
        origin = null;
        pausedAt = null;
        resumeAt = null;
        if (kept is not null && !hasMovedOn && !IsCursorHeld)
        {
            GoBackTo(kept);
        }
    }

    /// <summary>A beat that is gone leaves the cursor alone; the end of the song is the end as it is now, with the string and the staff as they are.</summary>
    private void GoBackTo(KeptStart kept)
    {
        if (kept.Beat is null)
        {
            screen.Cursor.Restore(screen.Cursor.Place with { Track = kept.Track, IsAtEnd = true });
            return;
        }

        if (Selection.Find(screen.Score, kept.Beat) is { } beat)
        {
            screen.Cursor.MoveTo(beat, null, null, null);
        }
    }

    /// <summary>The time of the cursor's place to play from: the one nearest to where the music paused when the cursor still stands there, else the first.</summary>
    private double StartAfterPause(IReadOnlyList<double> starts) =>
        resumeAt is { } time && pausedAt == PlaceOfCursor() ? starts.MinBy(start => Math.Abs(start - time)) : starts[0];

    private PausedPlace PlaceOfCursor() => new(screen.Cursor.Track, screen.Cursor.VoiceIndex, screen.Cursor.Bar, screen.Cursor.Beat);

    /// <summary>A play that goes on, or starts again after an edit, keeps the place where the person pressed Play.</summary>
    private void KeepStart(bool continues)
    {
        pausedAt = null;
        resumeAt = null;
        heardAt = null;
        if ((IsPlaying || continues) && origin is not null)
        {
            return;
        }

        origin = new KeptStart(screen.Cursor.Track, screen.Cursor.Position);
    }

    /// <summary>
    /// Moves the cursor (unless it is held) and the highlight to the beats that sound at the time (milliseconds into the sound). True when
    /// they changed since the last call, so the overlay is drawn again only then.
    /// </summary>
    public bool Tick(double heardMilliseconds)
    {
        double milliseconds = ShownTime(heardMilliseconds);
        if (IsPlaying)
        {
            heardAt = milliseconds;
        }

        var cursorPlace = playback.PositionAt(screen.Cursor.Track, milliseconds, screen.Cursor.ActiveVoice, screen.Cursor.StaffIndex);
        var cursorBeat = cursorPlace is null ? null : BeatPositionOf(screen.Cursor.Track, cursorPlace);
        var beats = screen.ShownTracks
            .SelectMany(track => playback.PositionsAt(track, milliseconds, StaffHeardIn(track)).Select(place => BeatPositionOf(track, place))).ToList();
        var lead = cursorBeat is not null && beats.Contains(cursorBeat) ? cursorBeat : beats.FirstOrDefault();
        var current = cursorBeat is null || IsCursorHeld ? null : Selection.Find(screen.Score, cursorBeat);
        if (current is not null)
        {
            screen.Cursor.MoveTo(current, null, null, null);
        }

        var next = lead is null ? null : new PlayHighlight(LineStyle, lead.Bar, lead, beats);
        var previous = Highlight;
        Highlight = next;
        if (next is null || previous is null)
        {
            return next != previous;
        }

        return !next.Beats.SequenceEqual(previous.Beats) || next.Style != previous.Style;
    }

    /// <summary>The highlight follows the cursor's staff in its track; another track shows its upper staff.</summary>
    private int StaffHeardIn(int track) => track == screen.Cursor.Track ? screen.Cursor.StaffIndex : 0;

    private static BeatPosition BeatPositionOf(int track, PlayPosition place) => new(track, place.Staff, place.Bar, place.Voice, place.Beat);

    /// <summary>
    /// Scrolls to the cursor when following is on, or to the bar of the play line while the cursor is held; true when the window moved
    /// (it must be drawn again). Nothing scrolls while something is held with the mouse (<see cref="FollowsNow"/>).
    /// </summary>
    public bool Follow(bool isHolding = false)
    {
        if (!FollowsNow(isHolding))
        {
            return false;
        }

        if (!IsCursorHeld)
        {
            return screen.ShowCursor();
        }

        return Highlight is not null && screen.ShowBar(Highlight.Bar);
    }

    /// <summary>
    /// True while the window scrolls with the play line: not when the user scrolled away, and not while a drag or the button holds something
    /// (<paramref name="isHolding"/>), because a page turned under the mouse would carry it along.
    /// </summary>
    public bool FollowsNow(bool isHolding) => IsPlaying && !IsFollowPaused && !isHolding;

    /// <summary>The user scrolled the music: following stops while playing.</summary>
    public void UserScrolled() => IsFollowPaused = IsPlaying;

    public void ResumeFollowing() => IsFollowPaused = false;

    /// <summary>Moves the cursor by one transport step; the selection ends.</summary>
    public void Step(PlayStep step)
    {
        var cursor = screen.Cursor;
        screen.Selection.Clear();
        switch (step)
        {
            case PlayStep.FirstBar:
                cursor.GoToBar(0);
                break;
            case PlayStep.PreviousBar:
                cursor.PreviousBar();
                break;
            case PlayStep.PreviousBeat:
                cursor.PreviousBeat();
                break;
            case PlayStep.NextBeat:
                cursor.NextBeat();
                break;
            case PlayStep.NextBar:
                cursor.NextBar();
                break;
            default:
                cursor.LastItem();
                break;
        }
    }

    /// <summary>
    /// The short MIDI to hear after a key entered or changed a note, or null (switched off, playing, another key, or a rest).
    /// <paramref name="before"/> is where the cursor was before the key (null at the end of the song): the entered beat, see <see cref="SpokenCursor.EnteredBeat"/>.
    /// </summary>
    public byte[]? EntrySound(EditorAction action, BeatPosition? before)
    {
        if (!HearsEntries || IsPlaying || action is not (EditorAction.Fret or EditorAction.Letter or EditorAction.EnterNote))
        {
            return null;
        }

        var beat = SpokenCursor.EnteredBeat(screen.Score, screen.Cursor, before);
        return beat is null ? null : EditorPlayback.PreviewMidi(beat);
    }

    /// <summary>
    /// The short MIDI to hear a bend once after it was applied to the note of <paramref name="position"/>: the note with its bend as pitch-wheel events, or null
    /// (the setting "hear entered notes" is off, the song is playing, or the beat has no bend).
    /// </summary>
    public byte[]? BendSound(BeatPosition position)
    {
        if (!HearsEntries || IsPlaying)
        {
            return null;
        }

        return Selection.Find(screen.Score, position) is { } beat ? BendPreview.Midi(screen.Score, beat) : null;
    }

    /// <summary>
    /// The short MIDI to hear a click on a drum pad: the drum at the loudness of the cursor beat's hits (the usual loudness on a beat without hits) and the
    /// track's volume, as playback sounds it. Null when "hear entered notes" is off, the song is playing, the cursor track is no drum track, or the track is muted.
    /// </summary>
    public byte[]? PadSound(int sound)
    {
        var staff = screen.Score.Tracks[screen.Cursor.Track].Staves[0];
        if (!HearsEntries || IsPlaying || !staff.IsPercussion || screen.Mixer.IsMuted(screen.Cursor.Track))
        {
            return null;
        }

        var hits = screen.Cursor.CurrentBeat?.Notes.Where(note => note.IsPercussion).ToList() ?? [];
        int? velocity = hits.Count == 0 ? null : hits.Max(VelocityNotes.Of);
        return EditorPlayback.PadMidi(staff.Track, sound, velocity);
    }

    private void OnSongChanged()
    {
        // A save, or a change of the undo list alone, leaves the song and its sound as they are.
        if (screen.History.ChangeIsOfTheList)
        {
            return;
        }

        // A volume or pan change moves no time, so only the sound is made again.
        if (screen.History.ChangeKeepsPlaying)
        {
            playback.MarkSoundChanged();
        }
        else
        {
            playback.MarkChanged();
        }

        timeMap = null;
        // A volume or pan change is sounded at once by the player (it sends the controllers); the song's sound is made again for the next play.
        if (IsPlaying && !screen.History.ChangeKeepsPlaying)
        {
            Pause();
            SongChanged?.Invoke();
        }

        // The song is another one now, so the time it paused at says nothing.
        resumeAt = null;
    }
}
