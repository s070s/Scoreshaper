using System.Diagnostics;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Help;
using GuitarProWizard.Core.Midi;
using GuitarProWizard.Core.Playback;
using GuitarProWizard.Core.Settings;
using Melanchall.DryWetMidi.Common;
using Melanchall.DryWetMidi.Core;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;
using DryWetFile = Melanchall.DryWetMidi.Core.MidiFile;

namespace GuitarProWizard.Core.Editing;

/// <summary>A beat of the edited song: the bar index and the beat's index in a voice of a staff of the track.</summary>
public sealed record PlayPosition(int Bar, int Beat, int Voice = 0, int Staff = 0);

/// <summary>
/// The edited song as a timeline of sound, and the map between cursor positions and song time, so the cursor can follow
/// playback and playback can start at the cursor. The MIDI is made in memory with the same writer as every export, and
/// made again only after <see cref="MarkChanged"/>. A bar that repeats is played more than once, so a position has one
/// start tick per time it is played. Only the sound output stays in the app's player.
/// </summary>
public sealed class EditorPlayback(Score score, SongReadGate? readGate = null)
{
    private const int PercussionChannel = 9;
    private const int MaxKey = 127;
    private const double MillisecondsPerSecond = 1000;
    private const double SecondsPerMinute = 60;
    private const double WholeNoteTicks = Sheets.MeterGrid.QuarterTicks * 4;
    private const int PreviewTicksPerQuarter = 480;
    private const int PreviewVelocity = 90;
    private const int VolumeController = 7;
    private const int PanController = 10;
    private const string PrepareKind = "prepare";

    private SoundTimeline? timeline;
    private bool playsRepeats = true;
    private SoundTimeline? withClicks;
    private int withClicksVolume;
    private ClickSound withClicksSound;
    private TempoClock? clock;
    private IReadOnlyList<PlayedMasterBar> playedBars = [];
    private double tickShift;
    private bool hasEarlyNotes;
    private readonly SongReadGate gate = readGate ?? new SongReadGate();
    private PreparationInFlight? inFlight;

    /// <summary>What the MIDI bytes were made into: the sound and the clock, or why they could not be.</summary>
    private sealed record Made(SoundTimeline? Sound, TempoClock? Clock, IReadOnlyList<PlayedMasterBar> PlayedBars, string Problem, double TickShift = 0, SoundTimeline? WithClicks = null, int ClicksVolume = 0, ClickSound ClicksSound = ClickSound.Click, bool HasEarlyNotes = false, int TouchesAfterReading = 0);

    /// <summary>A preparation that runs on a pool thread: it reads the score while the gate holds it still, and a change of the score throws its result away.</summary>
    private sealed record PreparationInFlight(Task<Made> Work, CancellationTokenSource Cancel, int TouchesAtStart);

    /// <summary>
    /// The song is played as written, with its repeats and jumps (the default), or straight through: each bar once, in the order it is written
    /// (the More menu's Play repeats). A change makes the sound again at the next <see cref="TryPrepare"/>.
    /// </summary>
    public bool PlaysRepeats
    {
        get => playsRepeats;
        set
        {
            if (playsRepeats != value)
            {
                playsRepeats = value;
                MarkChanged();
            }
        }
    }

    /// <summary>
    /// True when the song's sound and time map are made (the times of the bars can be asked without waiting). A preparation that has finished in the background
    /// is taken over here.
    /// </summary>
    public bool IsPrepared
    {
        get
        {
            TryAdoptPrepared();
            return clock is not null;
        }
    }

    /// <summary>
    /// Takes a finished background result over without waiting, when the song was not touched while it was read. A touch after the reading (a drawing) does not
    /// spoil it. Anything else is left for <see cref="TryPrepare"/>.
    /// </summary>
    private void TryAdoptPrepared()
    {
        if (inFlight is not { Work.IsCompletedSuccessfully: true } finished)
        {
            return;
        }

        var made = finished.Work.Result;
        if (made.Sound is not null && made.Clock is not null && made.TouchesAfterReading == finished.TouchesAtStart)
        {
            inFlight = null;
            Adopt(made);
        }
    }

    private void Adopt(Made made)
    {
        clock = made.Clock;
        playedBars = made.PlayedBars;
        tickShift = made.TickShift;
        hasEarlyNotes = made.HasEarlyNotes;
        timeline = made.Sound;
        withClicks = made.WithClicks;
        withClicksVolume = made.ClicksVolume;
        withClicksSound = made.ClicksSound;
    }

    /// <summary>Forget the made sound and the time map: the next <see cref="TryPrepare"/> writes the song again. A preparation still running is cancelled and never used.</summary>
    public void MarkChanged()
    {
        MarkSoundChanged();
        clock = null;
        playedBars = [];
    }

    /// <summary>
    /// Forget the made sound only, after a change that moves no time (volume, pan): the time map and the played bars stay until the next
    /// <see cref="TryPrepare"/> takes new ones over, so the play line and a recording go on.
    /// </summary>
    public void MarkSoundChanged()
    {
        inFlight?.Cancel.Cancel();
        inFlight = null;
        timeline = null;
        withClicks = null;
    }

    private static string CannotPlay(Exception error) => ErrorText.Describe(error, "This song cannot be played", ErrorText.TryAgainOrSupport);

    /// <summary>Makes the song's sound unless it is still there from before. Problem is a short plain sentence when it cannot be played.</summary>
    public bool TryPrepare(out SoundTimeline? sound, out string problem)
    {
        sound = timeline;
        problem = "";
        if (timeline != null)
        {
            return true;
        }

        try
        {
            if (inFlight is null && !StartPrepare(out problem))
            {
                return false;
            }

            // A preparation that was started ahead is waited for (it is nearly always finished); nothing else is needed from the score.
            var running = inFlight!;
            var made = running.Work.Result;
            inFlight = null;
            // Only a change during the reading spoils the sound: a drawing after it cannot have been seen. A failed reading is tried again when anything touched the song.
            int touchesSeen = made.Sound is null ? gate.Touches : made.TouchesAfterReading;
            if (running.TouchesAtStart != touchesSeen)
            {
                // The song was changed beside the reading (a timed-out edit, a drawing or a save), so the sound may be spoiled: it is made again, now that nothing reads.
                return StartPrepare(out problem) && TryPrepare(out sound, out problem);
            }

            if (made.Sound is null || made.Clock is null)
            {
                problem = made.Problem;
                return false;
            }

            Adopt(made);
            sound = timeline;
            return true;
        }
        catch (Exception error)
        {
            // Any reader or writer failure means this song cannot be played now; the editor shows the sentence, never a crash.
            inFlight = null;
            problem = CannotPlay(error);
            return false;
        }
    }

    /// <summary>
    /// Starts making the song's sound without waiting for it: the MIDI is written from the score and read on a pool thread. While it reads the
    /// score an edit waits (<see cref="SongReadGate"/>); only the tidying of the song, which can change it, runs here on the caller's thread.
    /// Does nothing when the sound is there or on its way. With <paramref name="clickVolumePercent"/> (the metronome is on) the sound with the clicks is made
    /// beside it, so the first play after an edit does not merge them on the window's thread.
    /// A failure is not reported here: <see cref="TryPrepare"/> tries again and reports it.
    /// </summary>
    public void PrepareInBackground(int? clickVolumePercent = null, ClickSound clickSound = ClickSound.Click)
    {
        if (timeline == null && inFlight is null)
        {
            StartPrepare(out _, clickVolumePercent, clickSound);
        }
    }

    private bool StartPrepare(out string problem, int? clickVolumePercent = null, ClickSound clickSound = ClickSound.Click)
    {
        problem = "";
        try
        {
            // The tidying may change the song without an edit: a backup copy being read beside it is thrown away and made again.
            gate.MarkTouched();
            int touchesAtStart = gate.Touches;
            MidiWriter.TidyForWriting(score);
            var cancel = new CancellationTokenSource();
            bool withRepeats = playsRepeats;
            var work = Task.Run(() => MakeFromScore(clickVolumePercent, clickSound, withRepeats, cancel.Token), cancel.Token);
            inFlight = new PreparationInFlight(work, cancel, touchesAtStart);
            return true;
        }
        catch (Exception error)
        {
            problem = CannotPlay(error);
            return false;
        }
    }

    /// <summary>Writes the MIDI bytes while the score is held still, then finishes them, reads them once and makes the clock and the sound from that one reading.</summary>
    private Made MakeFromScore(int? clickVolumePercent, ClickSound clickSound, bool withRepeats, CancellationToken cancelled)
    {
        try
        {
            long started = Stopwatch.GetTimestamp();
            var (draft, early, touches) = gate.Read(() =>
            {
                // A change that came before this thread got the score makes the writing pointless.
                cancelled.ThrowIfCancellationRequested();
                // Looked up once here, so that a Play of a song without early notes does not walk its notes.
                return (MidiWriter.ToBytesInTwoSteps(score, withRepeats), ScoreFacts.AllNotes(score).Any(StretchNotes.IsEarly), gate.Touches);
            });
            PerfLog.Write(PrepareKind, "Song sound: MIDI written on a pool thread", Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            return MakeFrom(draft, clickVolumePercent, clickSound, cancelled) with { HasEarlyNotes = early, TouchesAfterReading = touches };
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception error)
        {
            return new Made(null, null, [], CannotPlay(error));
        }
    }

    private static Made MakeFrom(MidiWriter.MidiDraft draft, int? clickVolumePercent, ClickSound clickSound, CancellationToken cancelled)
    {
        long started = Stopwatch.GetTimestamp();
        var file = MidiFileReader.ReadFile(MidiWriter.Finish(draft.Bytes, draft.TrackNames));
        cancelled.ThrowIfCancellationRequested();
        var clock = new TempoClock(MidiFileReader.TimingOf(file));
        cancelled.ThrowIfCancellationRequested();
        var sound = SoundTimeline.From(file);
        PerfLog.Write(PrepareKind, "Song sound: MIDI read on a pool thread", Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        if (clickVolumePercent is not { } volume)
        {
            return new Made(sound, clock, draft.PlayedBars, "", draft.TickShift);
        }

        cancelled.ThrowIfCancellationRequested();
        var clicked = ClickTrack.WithClicks(sound, PlayedBarsOn(clock, draft.PlayedBars), volume, clickSound);
        return new Made(sound, clock, draft.PlayedBars, "", draft.TickShift, clicked, volume, clickSound);
    }

    /// <summary>Every start of the beat in the MIDI, in milliseconds (one per time its bar is played); empty before <see cref="TryPrepare"/> or when the beat is not there.</summary>
    public IReadOnlyList<double> StartsInMilliseconds(int track, PlayPosition position) =>
        StartTicks(track, position).Select(tick => clock!.SecondsAt((long)Math.Round(tick)) * MillisecondsPerSecond).ToList();

    /// <summary>The sound with the notes at the edges of the stretch put right (<see cref="StretchNotes"/>); the same sound when there are none.</summary>
    internal SoundTimeline Fit(SoundTimeline sound, SoundStretch? stretch)
    {
        // Without an early note, only a stretch that strikes held notes again has anything to put right.
        if (stretch is null || clock is null || (stretch.HeldAt is null && !hasEarlyNotes))
        {
            return sound;
        }

        return new StretchNotes(score, playedBars, tickShift, clock, sound).Fit(stretch);
    }

    /// <summary>The song's sound with the metronome's clicks (after <see cref="TryPrepare"/>).</summary>
    public SoundTimeline WithClicks(int volumePercent = ClickTrack.LoudestVolumePercent, ClickSound sound = ClickSound.Click)
    {
        if (withClicks is null || withClicksVolume != volumePercent || withClicksSound != sound)
        {
            withClicks = ClickTrack.WithClicks(timeline!, PlayedBars(), volumePercent, sound);
            withClicksVolume = volumePercent;
            withClicksSound = sound;
        }

        return withClicks;
    }

    /// <summary>
    /// The earliest beat with a note of the track (any voice of any staff, FR-M21), or null when it has none.
    /// </summary>
    public PlayPosition? FirstNote(int track)
    {
        for (int bar = 0; BarOf(track, bar) is not null; bar++)
        {
            var beats = score.Tracks[track].Staves.SelectMany(staff => staff.Bars[bar].Voices).SelectMany(voice => voice.Beats);
            var first = beats.Where(beat => beat.Notes.Count > 0).MinBy(beat => beat.PlaybackStart);
            if (first is not null)
            {
                return PlaceOf(first);
            }
        }

        return null;
    }

    /// <summary>Whether the first of the two beats of the track starts before the second one: bar first, then the time inside the bar.</summary>
    public bool StartsBefore(int track, PlayPosition place, PlayPosition other)
    {
        double placeStart = FindBeat(track, place)?.PlaybackStart ?? 0;
        double otherStart = FindBeat(track, other)?.PlaybackStart ?? 0;
        return (place.Bar, placeStart).CompareTo((other.Bar, otherStart)) < 0;
    }

    /// <summary>The bars in play order, in milliseconds, with their time signatures: what the metronome and the count-in click.</summary>
    public IReadOnlyList<PlayedBar> PlayedBars() => clock is null ? [] : PlayedBarsOn(clock, playedBars);

    private static IReadOnlyList<PlayedBar> PlayedBarsOn(TempoClock tempoClock, IReadOnlyList<PlayedMasterBar> bars) => [.. bars.Select(played => PlayedBarOf(played, tempoClock))];

    private static PlayedBar PlayedBarOf(PlayedMasterBar played, TempoClock tempoClock)
    {
        int denominator = (int)played.Bar.TimeSignatureDenominator;
        double beatTicks = WholeNoteTicks / Math.Max(1, denominator);
        double start = MillisecondsOn(tempoClock, played.StartTick);
        var written = SpanOf(played);
        // The written tempo, without the hold of a fermata: a count-in is even.
        double? countBeat = played.BeatsPerMinute > 0
            ? SecondsPerMinute * MillisecondsPerSecond / played.BeatsPerMinute * beatTicks / Sheets.MeterGrid.QuarterTicks
            : null;
        double leadTicks = countBeat is null ? 0 : PickupLeadTicks(played.Bar);
        // A pickup can be shorter than a beat, so its beat is not measured in the sound.
        double beat = leadTicks > 0 ? countBeat!.Value : MillisecondsOn(tempoClock, played.StartTick + beatTicks) - start;
        return new PlayedBar(
            start, MillisecondsOn(tempoClock, played.EndTick), (int)played.Bar.TimeSignatureNumerator, denominator, beat,
            (long)written.WrittenStart, (long)(written.WrittenStart + written.WrittenLength), UnevenBeatsOf(played, tempoClock, beatTicks, leadTicks),
            leadTicks / beatTicks * (countBeat ?? 0), countBeat, Music.BarInfoReader.IsShortFirstBar(played.Bar.Score, played.Bar));
    }

    /// <summary>How long before a pickup bar its real first beat lies; 0 for any other bar.</summary>
    private static double PickupLeadTicks(MasterBar bar) =>
        bar.IsAnacrusis ? Math.Max(0, bar.CalculateDuration(respectAnacrusis: false) - bar.CalculateDuration()) : 0;

    /// <summary>
    /// Where each beat of the bar starts, in milliseconds from the bar's start, when the tempo changes inside the bar (the metronome follows it);
    /// null when the beats are all evenly apart. A pickup holds the last beats of its bar only.
    /// </summary>
    private static List<double>? UnevenBeatsOf(PlayedMasterBar played, TempoClock tempoClock, double beatTicks, double leadTicks)
    {
        double start = MillisecondsOn(tempoClock, played.StartTick);
        int beatsBefore = (int)Math.Ceiling(Math.Max(0, leadTicks - BarRules.TickTolerance) / beatTicks);
        double firstTick = played.StartTick - leadTicks + (beatsBefore * beatTicks);
        int mostBeats = (int)played.Bar.TimeSignatureNumerator - beatsBefore;
        var offsets = new List<double>();
        for (double tick = firstTick; tick < played.EndTick - BarRules.TickTolerance && offsets.Count < mostBeats; tick += beatTicks)
        {
            offsets.Add(MillisecondsOn(tempoClock, tick) - start);
        }

        bool isEven = offsets.Count < 2
            || offsets.Select((offset, beat) => Math.Abs(offset - offsets[0] - (beat * (offsets[1] - offsets[0])))).All(gap => gap < ClickTrack.EdgeMilliseconds);
        return isEven ? null : offsets;
    }

    /// <summary>
    /// From the start of the first beat to the end of the last one, played once (milliseconds): where the song plays their bars one after the other
    /// (<see cref="PlayedStretch"/>), else the first time each bar is played. Null when none of the beats is played.
    /// As a loop, one round lasts as long as the written notes, also with grace notes at its ends (<see cref="HeardSpanOf"/>).
    /// </summary>
    public (double Start, double End)? RangeOf(IEnumerable<BeatPosition> positions, bool isLoop = false)
    {
        var beats = positions.Select(position => Selection.Find(score, position)).OfType<Beat>().ToList();
        if (beats.Count == 0 || clock is null)
        {
            return null;
        }

        var (start, end) = StretchTicks(beats, isLoop) ?? FirstPassTicks(beats, isLoop);
        return end > start ? (MillisecondsAt(start), MillisecondsAt(end)) : null;
    }

    /// <summary>The ticks of the beats in the stretch that plays their bars one after the other; null when there is none.</summary>
    private (double Start, double End)? StretchTicks(List<Beat> beats, bool isLoop)
    {
        int firstBar = beats.Min(beat => (int)beat.Voice.Bar.Index);
        int lastBar = beats.Max(beat => (int)beat.Voice.Bar.Index);
        if (PlayedStretch.Unbroken(PlayedOrder(), firstBar, lastBar, isPlayedOnce: true) is not { } stretch)
        {
            return null;
        }

        var first = playedBars[stretch.First];
        var last = playedBars[stretch.Last];
        var firstSpans = beats.Where(beat => beat.Voice.Bar.Index == firstBar).Select(beat => HeardSpanOf(first, beat, isLoop));
        var lastSpans = beats.Where(beat => beat.Voice.Bar.Index == lastBar).Select(beat => HeardSpanOf(last, beat, isLoop));
        return Joined(firstSpans, lastSpans);
    }

    /// <summary>The ticks of the beats the first time each one's bar is played; an empty range when none is played.</summary>
    private (double Start, double End) FirstPassTicks(List<Beat> beats, bool isLoop)
    {
        var spans = beats
            .Select(beat => (Beat: beat, Played: playedBars.FirstOrDefault(played => played.Bar.Index == beat.Voice.Bar.Index)))
            .Where(found => found.Played is not null)
            .Select(found => HeardSpanOf(found.Played!, found.Beat, isLoop))
            .ToList();
        return spans.Count == 0 ? (0, 0) : Joined(spans, spans);
    }

    /// <summary>One selected beat in the sound, and by how many ticks a loop that starts with it starts before its written place.</summary>
    private sealed record HeardSpan(double Start, double End, double Early);

    /// <summary>From the start of the first to the end of the last; a loop that starts early ends as early.</summary>
    private static (double Start, double End) Joined(IEnumerable<HeardSpan> firstBeats, IEnumerable<HeardSpan> lastBeats)
    {
        var first = firstBeats.OrderBy(span => span.Start).ThenByDescending(span => span.Early).First();
        return (first.Start, lastBeats.Max(span => span.End) - first.Early);
    }

    // A grace note moves where a note is heard, not where it is written: a loop keeps the written length, so its rounds stay in time.
    private static HeardSpan HeardSpanOf(PlayedMasterBar played, Beat beat, bool isLoop)
    {
        double start = SoundStartTickOf(played, beat);
        if (!isLoop)
        {
            return new HeardSpan(start, EndTickOf(played, beat), 0);
        }

        // The next note's grace note before the beat takes its time from this one, which the loop needs back.
        bool isCutShort = !FillsItsBar(beat) && beat.NextBeat is { GraceType: GraceType.BeforeBeat };
        double end = isCutShort ? played.StartTick + beat.DisplayStart + beat.DisplayDuration : EndTickOf(played, beat);
        if (beat.GraceGroup is null)
        {
            return new HeardSpan(start, end, 0);
        }

        double written = played.StartTick + beat.DisplayStart;
        double loopStart = Math.Min(start, written);
        return new HeardSpan(loopStart, end, written - loopStart);
    }

    /// <summary>
    /// True for a beat that sounds to the end of its bar, whatever its own length says: the stand-in of an empty bar or voice, and any beat of a bar
    /// that repeats the bar before.
    /// </summary>
    internal static bool FillsItsBar(Beat beat) =>
        (beat.IsEmpty && beat.Voice.Beats.Count == 1) || BarRebuild.IsUnused(beat.Voice) || beat.Voice.Bar.SimileMark != SimileMark.None;

    // Where the beat's notes start and end in the sound: TickOf knows the swung place of pairs with grace notes only, the pairs alphaTab swings are added.
    private static double SoundStartTickOf(PlayedMasterBar played, Beat beat) => TickOf(played, beat) + GraceSwing.WholePairShift(beat).Start;

    private static double EndTickOf(PlayedMasterBar played, Beat beat) =>
        FillsItsBar(beat) ? played.EndTick : TickOf(played, beat) + GraceSwing.HeardLength(beat) + GraceSwing.WholePairShift(beat).End;

    /// <summary>
    /// The written position (alphaTab ticks, a quarter note is 960, in written bar order) of the time heard (milliseconds from the start of the MIDI).
    /// A repeat pass maps back to its written bar; the MIDI ticks of the played bar are scaled to the written bar's length. Null before
    /// <see cref="TryPrepare"/>, before the start or past the end.
    /// </summary>
    public long? WrittenTickAt(double milliseconds) => WrittenTickIn(clock, playedBars.Select(SpanOf), milliseconds);

    /// <summary>The end (milliseconds) of the bar that is played last, without working out the other bars; null before <see cref="TryPrepare"/>.</summary>
    public double? LastPlayedBarEnd => clock is null || playedBars.Count == 0 ? null : MillisecondsOn(clock, playedBars[^1].EndTick);

    /// <summary><see cref="WrittenTickAt"/> as the song is now, for a recording: a fixed copy, which no later change of the song alters.</summary>
    public Func<double, long?> FixedWrittenTickMap()
    {
        var tempoClock = clock;
        var spans = playedBars.Select(SpanOf).ToList();
        return milliseconds => WrittenTickIn(tempoClock, spans, milliseconds);
    }

    /// <summary>One played bar: its MIDI ticks, and the written ticks of the bar that is played.</summary>
    private sealed record PlayedSpan(double StartTick, double EndTick, double WrittenStart, double WrittenLength);

    private static PlayedSpan SpanOf(PlayedMasterBar played) => new(played.StartTick, played.EndTick, played.Bar.Start, played.Bar.CalculateDuration());

    private static long? WrittenTickIn(TempoClock? tempoClock, IEnumerable<PlayedSpan> spans, double milliseconds)
    {
        if (tempoClock is null || milliseconds < 0)
        {
            return null;
        }

        long midiTick = tempoClock.TickAt(milliseconds / MillisecondsPerSecond);
        var span = spans.FirstOrDefault(candidate => midiTick >= candidate.StartTick && midiTick < candidate.EndTick);
        if (span is null)
        {
            return null;
        }

        double fraction = (midiTick - span.StartTick) / (span.EndTick - span.StartTick);
        return (long)Math.Round(span.WrittenStart + (fraction * span.WrittenLength));
    }

    /// <summary>
    /// The time (milliseconds) at which the written tick is played; <paramref name="pass"/> 0 is its first time, 1 its second (a repeat), and so on.
    /// Null before <see cref="TryPrepare"/>, for a tick outside the song or a pass the bar is not played.
    /// </summary>
    public double? MillisecondsAt(long writtenTick, int pass = 0) => MillisecondsOfWrittenTick(writtenTick, pass, false);

    /// <summary>
    /// The time range (milliseconds) of the written ticks from <paramref name="fromTick"/> up to <paramref name="toTick"/> for one play (a range across
    /// a repeat does not play the repeat): where the song plays the bars one after the other (<see cref="PlayedStretch"/>), else on the first pass of the
    /// two ends. Null when the range is empty, outside the song or before <see cref="TryPrepare"/>.
    /// </summary>
    public (double From, double Until)? RangeOfTicks(long fromTick, long toTick)
    {
        if (toTick <= fromTick || clock is null)
        {
            return null;
        }

        double? from = MillisecondsOfWrittenTick(fromTick, 0, false);
        double? until = MillisecondsOfWrittenTick(toTick, 0, true);
        if (WrittenBarAt(fromTick, false) is { } firstBar && WrittenBarAt(toTick, true) is { } lastBar
            && PlayedStretch.Unbroken(PlayedOrder(), firstBar, lastBar, isPlayedOnce: true) is { } stretch)
        {
            from = MillisecondsInPass(playedBars[stretch.First], fromTick);
            until = MillisecondsInPass(playedBars[stretch.Last], toTick);
        }

        return from is { } start && until is { } end && end > start ? (start, end) : null;
    }

    /// <summary>
    /// The time of a written tick on the pass of its bar. A tick that ends a range (<paramref name="endsRange"/>) on a bar line belongs to the bar
    /// before the line, so a range up to the end of a bar ends where that bar's sound ends.
    /// </summary>
    private double? MillisecondsOfWrittenTick(long writtenTick, int pass, bool endsRange)
    {
        if (clock is null || pass < 0)
        {
            return null;
        }

        var passes = playedBars.Where(played => IsInBar(played.Bar, writtenTick, endsRange)).ToList();
        if (pass >= passes.Count)
        {
            return null;
        }

        return MillisecondsInPass(passes[pass], writtenTick);
    }

    /// <summary>The time of a written tick of the bar in one pass of it.</summary>
    private double MillisecondsInPass(PlayedMasterBar played, long writtenTick)
    {
        double fraction = (writtenTick - played.Bar.Start) / played.Bar.CalculateDuration();
        return MillisecondsAt(played.StartTick + (fraction * (played.EndTick - played.StartTick)));
    }

    /// <summary>
    /// The time range (milliseconds) of a loop or an export over the written ticks from <paramref name="fromTick"/> up to <paramref name="toTick"/>, with
    /// the repeats played as written (SS-ED4-LOOP-CORE). Only the chosen bars play where the song plays them one after the other
    /// (<see cref="PlayedStretch"/>); the whole song plays with all its jumps. Null when the range is empty, outside the song, never played or before
    /// <see cref="TryPrepare"/>.
    /// </summary>
    public (double From, double Until)? RangeOfLoopTicks(long fromTick, long toTick)
    {
        if (clock is null || toTick <= fromTick || WrittenBarAt(fromTick, false) is not { } firstBar || WrittenBarAt(toTick, true) is not { } lastBar)
        {
            return null;
        }

        if (IsWholeSong(fromTick, toTick))
        {
            return (MillisecondsAt(playedBars[0].StartTick), MillisecondsAt(playedBars[^1].EndTick));
        }

        if (PlayedStretch.ForLoop(PlayedOrder(), firstBar, lastBar) is not { } stretch)
        {
            return null;
        }

        var last = playedBars[stretch.Last];
        double start = MillisecondsInPass(playedBars[stretch.First], fromTick);
        // A stretch that runs on to the end of the music ends there, also in a bar behind the jump.
        double end = last.Bar.Index == lastBar ? MillisecondsInPass(last, toTick) : MillisecondsAt(last.EndTick);
        return end > start ? (start, end) : null;
    }

    private bool IsWholeSong(long fromTick, long toTick)
    {
        var lastWritten = score.MasterBars[^1];
        return playedBars.Count > 0 && fromTick == score.MasterBars[0].Start && toTick >= lastWritten.Start + lastWritten.CalculateDuration();
    }

    private static bool IsInBar(MasterBar bar, long tick, bool endsRange) =>
        endsRange ? tick > bar.Start && tick <= bar.Start + bar.CalculateDuration() : tick >= bar.Start && tick < bar.Start + bar.CalculateDuration();

    /// <summary>The MIDI tick at which the beat of a played bar is heard.</summary>
    private static double TickOf(PlayedMasterBar played, Beat beat) => played.StartTick + OpeningGraces.HeardStart(beat, played.StartTick);

    /// <summary>The written numbers of the bars in the order they are played.</summary>
    private int[] PlayedOrder() => [.. playedBars.Select(played => (int)played.Bar.Index)];

    private int? WrittenBarAt(long tick, bool endsRange) =>
        score.MasterBars.FirstOrDefault(bar => IsInBar(bar, tick, endsRange)) is { } bar ? (int)bar.Index : null;

    private double MillisecondsAt(double tick) => MillisecondsOn(clock!, tick);

    private static double MillisecondsOn(TempoClock tempoClock, double tick) => tempoClock.SecondsAt((long)Math.Round(tick)) * MillisecondsPerSecond;

    /// <summary>Every start of the beat in MIDI ticks (one per time its bar is played), in play order.</summary>
    public IReadOnlyList<double> StartTicks(int track, PlayPosition position)
    {
        var beat = FindBeat(track, position);
        if (beat is null)
        {
            return [];
        }

        return playedBars.Where(played => (int)played.Bar.Index == position.Bar).Select(played => SoundStartTickOf(played, beat)).ToList();
    }

    /// <summary>The beats of all voices that sound at the time in a staff of the track.</summary>
    public IReadOnlyList<PlayPosition> PositionsAt(int track, double milliseconds, int staffIndex = 0) =>
        [.. Enumerable.Range(0, AddVoiceCommand.MostVoices).Select(voice => PositionAt(track, milliseconds, voice, staffIndex)).OfType<PlayPosition>().Distinct()];

    /// <summary>
    /// The beat that sounds at the time (milliseconds from the start of the MIDI) in the voice of the track's staff (voice 1 in a bar without it), or null before
    /// the start or after the end.
    /// </summary>
    public PlayPosition? PositionAt(int track, double milliseconds, int voiceIndex = 0, int staffIndex = 0)
    {
        if (clock is null || milliseconds < 0)
        {
            return null;
        }

        long tick = clock.TickAt(milliseconds / MillisecondsPerSecond);
        int index = Enumerable.Range(0, playedBars.Count).FirstOrDefault(bar => tick >= playedBars[bar].StartTick && tick < playedBars[bar].EndTick, -1);
        if (index < 0)
        {
            return null;
        }

        // Grace notes before the beat sound while the bar before still runs, but they belong to their own bar.
        if (index + 1 < playedBars.Count
            && VoiceOf(BarOf(track, (int)playedBars[index + 1].Bar.Index, staffIndex), voiceIndex) is { } following
            && following.Beats.LastOrDefault(candidate => SoundStartTickOf(playedBars[index + 1], candidate) <= tick) is { } early)
        {
            return PlaceOf(early);
        }

        var played = playedBars[index];
        var voice = VoiceOf(BarOf(track, (int)played.Bar.Index, staffIndex), voiceIndex);
        var beat = voice?.Beats.LastOrDefault(candidate => SoundStartTickOf(played, candidate) <= tick);
        return beat is null ? null : PlaceOf(beat);
    }

    /// <summary>
    /// The start (milliseconds) of the played bar whose grace note before the beat in the track sounds at the time; null when the time is not that of such a note.
    /// </summary>
    public double? BarStartBehindGrace(int track, double milliseconds)
    {
        if (clock is null)
        {
            return null;
        }

        long tick = clock.TickAt(milliseconds / MillisecondsPerSecond);
        var bar = playedBars.FirstOrDefault(played => played.StartTick > tick && HasEarlyBeatAt(track, played, tick));
        return bar is null ? null : MillisecondsAt(bar.StartTick);
    }

    private bool HasEarlyBeatAt(int track, PlayedMasterBar played, long tick) => score.Tracks[track].Staves
        .SelectMany(staff => staff.Bars[(int)played.Bar.Index].Voices)
        .SelectMany(voice => voice.Beats)
        .Any(beat => SoundStartTickOf(played, beat) < played.StartTick && Math.Abs(SoundStartTickOf(played, beat) - tick) <= 1);

    /// <summary>
    /// A short MIDI (one quarter note) that plays the notes of the beat together on the track's own instrument, for
    /// hearing them while entering. Null for a rest or a beat without a sound.
    /// </summary>
    public static byte[]? PreviewMidi(Beat beat)
    {
        var track = beat.Voice.Bar.Staff.Track;
        var keys = beat.Notes.Select(note => KeyOf(track, note)).Where(key => key is >= 0 and <= MaxKey).Select(key => (byte)key!.Value).Distinct().ToList();
        if (keys.Count == 0)
        {
            return null;
        }

        var sound = SoundInForce.At(track, beat.Voice.Bar.MasterBar.Start + beat.PlaybackStart);
        return PreviewOf(track, sound.Levels, beat.Voice.Bar.Staff.IsPercussion, keys, program: sound.Program);
    }

    /// <summary>The same short MIDI for one sounding pitch on the track's instrument: the tuning window's "hear this string". Null when the pitch is not a MIDI key.</summary>
    public static byte[]? PreviewPitchMidi(Track track, int pitch) => PreviewPitchesMidi(track, [pitch], isDrums: false);

    /// <summary>
    /// The same short MIDI for several pitches played together (a chord) on the track's instrument; with <paramref name="isDrums"/> the pitches are drum
    /// sounds on the drum channel (MIDI channel 10). <paramref name="velocity"/> is how hard they sound (null: the usual preview loudness). Pitches
    /// that are no MIDI key are left out; null when none is left. <paramref name="program"/> is the sound to play them with (null: the track's own sound).
    /// <paramref name="tick"/> is the place in the song (written ticks) whose sound, volume and pan they take; null for a sound without a place.
    /// </summary>
    public static byte[]? PreviewPitchesMidi(Track track, IEnumerable<int> pitches, bool isDrums = false, int? velocity = null, int? program = null, double? tick = null)
    {
        var keys = pitches.Where(pitch => pitch is >= 0 and <= MaxKey).Select(pitch => (byte)pitch).Distinct().ToList();
        if (keys.Count == 0)
        {
            return null;
        }

        var sound = SoundAt(track, tick);
        return PreviewOf(track, sound.Levels, isDrums, keys, velocity, program ?? sound.Program);
    }

    private static HeardSound SoundAt(Track track, double? tick) =>
        tick is { } place ? SoundInForce.At(track, place) : new HeardSound(SetInstrumentCommand.StartingSound(track), TrackLevels.Of(track));

    /// <summary>
    /// The short MIDI of pitches played one after the other on the track's own instrument: note n starts <paramref name="stepTicks"/> after note n-1 and lasts
    /// <paramref name="noteTicks"/> (480 ticks are a quarter note). A scale is heard with a step as long as the notes, a chord strummed with a short step.
    /// Null when there are no pitches or one of them is no MIDI key: a pitch is never moved to play it. <paramref name="levels"/> are the volume and pan
    /// they are heard with; with <paramref name="placeTick"/> (a place in the song) the sound, volume and pan in force there are taken instead.
    /// </summary>
    public static byte[]? PreviewRunMidi(Track track, IReadOnlyList<int> pitches, int stepTicks, int noteTicks, TrackLevels levels, double? placeTick = null)
    {
        if (pitches.Count == 0 || pitches.Any(pitch => pitch is < 0 or > MaxKey))
        {
            return null;
        }

        var channel = (FourBitNumber)(int)track.PlaybackInfo.PrimaryChannel;
        var chunk = new TrackChunk();
        var sound = placeTick is { } place ? SoundInForce.At(track, place) : new HeardSound(SetInstrumentCommand.StartingSound(track), levels);
        chunk.Events.Add(new Melanchall.DryWetMidi.Core.ProgramChangeEvent((SevenBitNumber)sound.Program) { Channel = channel });
        AddLevels(chunk, channel, HeardVolume(sound.Levels), sound.Levels.ChannelPan);
        var moments = new List<(long Tick, bool IsOn, int Pitch)>();
        for (int index = 0; index < pitches.Count; index++)
        {
            moments.Add((index * (long)stepTicks, true, pitches[index]));
            moments.Add(((index * (long)stepTicks) + noteTicks, false, pitches[index]));
        }

        long previousTick = 0;
        foreach (var (tick, isOn, pitch) in moments.OrderBy(moment => moment.Tick).ThenBy(moment => moment.IsOn))
        {
            MidiEvent midiEvent = isOn
                ? new Melanchall.DryWetMidi.Core.NoteOnEvent((SevenBitNumber)pitch, (SevenBitNumber)PreviewVelocity) { Channel = channel, DeltaTime = tick - previousTick }
                : new Melanchall.DryWetMidi.Core.NoteOffEvent((SevenBitNumber)pitch, (SevenBitNumber)0) { Channel = channel, DeltaTime = tick - previousTick };
            chunk.Events.Add(midiEvent);
            previousTick = tick;
        }

        using var stream = new MemoryStream();
        new DryWetFile(chunk) { TimeDivision = new TicksPerQuarterNoteTimeDivision(PreviewTicksPerQuarter) }.Write(stream);
        return stream.ToArray();
    }

    /// <summary>
    /// The short MIDI of one pad of a drum track as playback sounds it: the drum on the drum channel at the beat's velocity (null: the usual preview loudness),
    /// with the track's volume in it. Null for a sound that is no MIDI key and for a track whose volume is 0; whether the track is muted, the mixer says before.
    /// </summary>
    public static byte[]? PadMidi(Track track, int sound, int? velocity)
    {
        var levels = TrackLevels.Of(track);
        bool isSilent = sound is < 0 or > MaxKey || levels.ChannelVolume == 0;
        return isSilent ? null : PreviewOf(track, levels, isDrums: true, [(byte)sound], velocity);
    }

    /// <summary>Notes that are entered or tried are heard also on a track that is turned down to nothing.</summary>
    private static int HeardVolume(TrackLevels levels) => levels.ChannelVolume > 0 ? levels.ChannelVolume : TrackLevels.StandardChannelVolume;

    // A preview sets both, as the song does: else the channel keeps what the song played last left behind.
    private static void AddLevels(TrackChunk chunk, FourBitNumber channel, int volume, int pan)
    {
        chunk.Events.Add(new Melanchall.DryWetMidi.Core.ControlChangeEvent((SevenBitNumber)VolumeController, (SevenBitNumber)volume) { Channel = channel });
        chunk.Events.Add(new Melanchall.DryWetMidi.Core.ControlChangeEvent((SevenBitNumber)PanController, (SevenBitNumber)pan) { Channel = channel });
    }

    private static byte[] PreviewOf(Track track, TrackLevels levels, bool isDrums, List<byte> keys, int? velocity = null, int? program = null)
    {
        var channel = (FourBitNumber)(isDrums ? PercussionChannel : (int)track.PlaybackInfo.PrimaryChannel);
        int loudness = Math.Clamp(velocity ?? PreviewVelocity, 1, MaxKey);
        var chunk = new TrackChunk();
        chunk.Events.Add(new Melanchall.DryWetMidi.Core.ProgramChangeEvent((SevenBitNumber)(program ?? SetInstrumentCommand.StartingSound(track))) { Channel = channel });
        int volume = HeardVolume(levels);
        if (isDrums)
        {
            // The drum channel is shared and stays at full, so the track's volume goes into the velocity.
            loudness = DrumMix.VelocityAt(loudness, volume);
            volume = MaxKey;
        }

        AddLevels(chunk, channel, volume, levels.ChannelPan);

        chunk.Events.AddRange(keys.Select(key => new Melanchall.DryWetMidi.Core.NoteOnEvent((SevenBitNumber)key, (SevenBitNumber)loudness) { Channel = channel }));
        chunk.Events.AddRange(keys.Select((key, index) =>
            new Melanchall.DryWetMidi.Core.NoteOffEvent((SevenBitNumber)key, (SevenBitNumber)0) { Channel = channel, DeltaTime = index == 0 ? PreviewTicksPerQuarter : 0 }));
        using var stream = new MemoryStream();
        new DryWetFile(chunk) { TimeDivision = new TicksPerQuarterNoteTimeDivision(PreviewTicksPerQuarter) }.Write(stream);
        return stream.ToArray();
    }


    private static int? KeyOf(Track track, Note note)
    {
        if (!note.IsPercussion)
        {
            return (int)note.RealValue;
        }

        int articulation = (int)note.PercussionArticulation;
        return articulation >= 0 && articulation < track.PercussionArticulations.Count ? (int)track.PercussionArticulations[articulation].OutputMidiNumber : null;
    }

    private Beat? FindBeat(int track, PlayPosition position)
    {
        var voice = VoiceOf(BarOf(track, position.Bar, position.Staff), position.Voice);
        return voice is not null && position.Beat >= 0 && position.Beat < voice.Beats.Count ? voice.Beats[position.Beat] : null;
    }

    private static PlayPosition PlaceOf(Beat beat) =>
        new((int)beat.Voice.Bar.Index, (int)beat.Index, (int)beat.Voice.Index, (int)beat.Voice.Bar.Staff.Index);

    /// <summary>The voice of the bar, or voice 1 when the bar does not have it (as the cursor counts its beats).</summary>
    private static Voice? VoiceOf(Bar? bar, int index)
    {
        if (bar is null)
        {
            return null;
        }

        return index < bar.Voices.Count && !bar.Voices[index].IsEmpty ? bar.Voices[index] : bar.Voices[0];
    }

    private Bar? BarOf(int track, int bar, int staff = 0)
    {
        if (track < 0 || track >= score.Tracks.Count)
        {
            return null;
        }

        var bars = score.Tracks[track].Staves[staff].Bars;
        return bar >= 0 && bar < bars.Count ? bars[bar] : null;
    }
}
