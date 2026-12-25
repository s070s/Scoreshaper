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
    private const double WholeNoteTicks = Sheets.MeterGrid.QuarterTicks * 4;
    private const int PreviewTicksPerQuarter = 480;
    private const int PreviewVelocity = 90;
    private const int VolumeController = 7;
    private const int VolumeStep = 8;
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
    private sealed record Made(SoundTimeline? Sound, TempoClock? Clock, IReadOnlyList<PlayedMasterBar> PlayedBars, string Problem, double TickShift = 0, SoundTimeline? WithClicks = null, int ClicksVolume = 0, ClickSound ClicksSound = ClickSound.Click, bool HasEarlyNotes = false);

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

    /// <summary>True when the song's sound and time map are made (the times of the bars can be asked without waiting).</summary>
    public bool IsPrepared => clock is not null;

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
            if (running.TouchesAtStart != gate.Touches)
            {
                // The song was changed beside the reading (a timed-out edit, a drawing or a save), so the sound may be spoiled: it is made again, now that nothing reads.
                return StartPrepare(out problem) && TryPrepare(out sound, out problem);
            }

            if (made.Sound is null || made.Clock is null)
            {
                problem = made.Problem;
                return false;
            }

            clock = made.Clock;
            playedBars = made.PlayedBars;
            tickShift = made.TickShift;
            hasEarlyNotes = made.HasEarlyNotes;
            timeline = made.Sound;
            withClicks = made.WithClicks;
            withClicksVolume = made.ClicksVolume;
            withClicksSound = made.ClicksSound;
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
            var (draft, early) = gate.Read(() =>
            {
                // A change that came before this thread got the score makes the writing pointless.
                cancelled.ThrowIfCancellationRequested();
                // Looked up once here, so that a Play of a song without early notes does not walk its notes.
                return (MidiWriter.ToBytesInTwoSteps(score, withRepeats), ScoreFacts.AllNotes(score).Any(StretchNotes.IsEarly));
            });
            PerfLog.Write(PrepareKind, "Song sound: MIDI written on a pool thread", Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            return MakeFrom(draft, clickVolumePercent, clickSound, cancelled) with { HasEarlyNotes = early };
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
        return new PlayedBar(
            start, MillisecondsOn(tempoClock, played.EndTick), (int)played.Bar.TimeSignatureNumerator, denominator, MillisecondsOn(tempoClock, played.StartTick + beatTicks) - start,
            (long)written.WrittenStart, (long)(written.WrittenStart + written.WrittenLength));
    }

    /// <summary>
    /// From the start of the first beat to the end of the last one, the first time their bars are played (milliseconds);
    /// null when none of the beats is in the song.
    /// </summary>
    public (double Start, double End)? RangeOf(IEnumerable<BeatPosition> positions)
    {
        var spans = positions.Select(position => Selection.Find(score, position)).OfType<Beat>()
            .Select(beat => (Beat: beat, Start: FirstStartTick(beat))).Where(found => found.Start is not null).ToList();
        if (spans.Count == 0 || clock is null)
        {
            return null;
        }

        double start = spans.Min(found => found.Start!.Value);
        double end = spans.Max(found => found.Start!.Value + found.Beat.PlaybackDuration);
        return (MillisecondsAt(start), MillisecondsAt(end));
    }

    /// <summary>
    /// The written position (alphaTab ticks, a quarter note is 960, in written bar order) of the time heard (milliseconds from the start of the MIDI).
    /// A repeat pass maps back to its written bar; the MIDI ticks of the played bar are scaled to the written bar's length. Null before
    /// <see cref="TryPrepare"/>, before the start or past the end.
    /// </summary>
    public long? WrittenTickAt(double milliseconds) => WrittenTickIn(clock, playedBars.Select(SpanOf), milliseconds);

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
    /// The time range (milliseconds) of the written ticks from <paramref name="fromTick"/> up to <paramref name="toTick"/>, on the first pass of
    /// their bars (a range across a repeat does not play the repeat). Null when the range is empty, outside the song or before <see cref="TryPrepare"/>.
    /// </summary>
    public (double From, double Until)? RangeOfTicks(long fromTick, long toTick)
    {
        if (toTick <= fromTick)
        {
            return null;
        }

        double? from = MillisecondsOfWrittenTick(fromTick, 0, false);
        double? until = MillisecondsOfWrittenTick(toTick, 0, true);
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
    /// The time range (milliseconds) of a loop over the written ticks from <paramref name="fromTick"/> up to <paramref name="toTick"/>, with the repeats played as written (SS-ED4-LOOP-CORE):
    /// it starts at the first time the first bar is played and ends where the last bar is played for the last time inside the loop. A repeat that goes back to a bar of the loop is played
    /// inside it; one that goes back to a bar before the loop is not. Null when the range is empty, outside the song or before <see cref="TryPrepare"/>.
    /// </summary>
    public (double From, double Until)? RangeOfLoopTicks(long fromTick, long toTick)
    {
        if (clock is null || toTick <= fromTick)
        {
            return null;
        }

        int firstPass = playedBars.ToList().FindIndex(played => IsInBar(played.Bar, fromTick, false));
        var lastBar = playedBars.Select(played => played.Bar).FirstOrDefault(bar => IsInBar(bar, toTick, true));
        if (firstPass < 0 || lastBar is null)
        {
            return null;
        }

        int firstBar = (int)playedBars[firstPass].Bar.Index;
        for (int pass = firstPass; pass < playedBars.Count; pass++)
        {
            bool isLastBar = playedBars[pass].Bar.Index == lastBar.Index;
            bool goesBackInside = pass + 1 < playedBars.Count && playedBars[pass + 1].Bar.Index >= firstBar && playedBars[pass + 1].Bar.Index <= lastBar.Index;
            if (isLastBar && !goesBackInside)
            {
                double start = MillisecondsInPass(playedBars[firstPass], fromTick);
                double end = MillisecondsInPass(playedBars[pass], toTick);
                return end > start ? (start, end) : null;
            }
        }

        return null;
    }

    private static bool IsInBar(MasterBar bar, long tick, bool endsRange) =>
        endsRange ? tick > bar.Start && tick <= bar.Start + bar.CalculateDuration() : tick >= bar.Start && tick < bar.Start + bar.CalculateDuration();

    private double? FirstStartTick(Beat beat) =>
        playedBars.FirstOrDefault(played => played.Bar.Index == beat.Voice.Bar.Index) is { } played ? played.StartTick + beat.PlaybackStart : null;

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

        return playedBars.Where(played => (int)played.Bar.Index == position.Bar).Select(played => played.StartTick + beat.PlaybackStart).ToList();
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
        var played = playedBars.FirstOrDefault(candidate => tick >= candidate.StartTick && tick < candidate.EndTick);
        if (played is null)
        {
            return null;
        }

        var voice = VoiceOf(BarOf(track, (int)played.Bar.Index, staffIndex), voiceIndex);
        var beat = voice?.Beats.LastOrDefault(candidate => played.StartTick + candidate.PlaybackStart <= tick);
        return beat is null ? null : PlaceOf(beat);
    }

    /// <summary>
    /// A short MIDI (one quarter note) that plays the notes of the beat together on the track's own instrument, for
    /// hearing them while entering. Null for a rest or a beat without a sound.
    /// </summary>
    public static byte[]? PreviewMidi(Beat beat)
    {
        var track = beat.Voice.Bar.Staff.Track;
        var keys = beat.Notes.Select(note => KeyOf(track, note)).Where(key => key is >= 0 and <= MaxKey).Select(key => (byte)key!.Value).Distinct().ToList();
        return keys.Count == 0 ? null : PreviewOf(track, beat.Voice.Bar.Staff.IsPercussion, keys);
    }

    /// <summary>The same short MIDI for one sounding pitch on the track's instrument: the tuning window's "hear this string". Null when the pitch is not a MIDI key.</summary>
    public static byte[]? PreviewPitchMidi(Track track, int pitch) => PreviewPitchesMidi(track, [pitch], isDrums: false);

    /// <summary>
    /// The same short MIDI for several pitches played together (a chord) on the track's instrument; with <paramref name="isDrums"/> the pitches are drum
    /// sounds on the drum channel (MIDI channel 10). <paramref name="velocity"/> is how hard they sound (null: the usual preview loudness). Pitches
    /// that are no MIDI key are left out; null when none is left. <paramref name="program"/> is the sound to play them with (null: the track's own sound).
    /// </summary>
    public static byte[]? PreviewPitchesMidi(Track track, IEnumerable<int> pitches, bool isDrums = false, int? velocity = null, int? program = null)
    {
        var keys = pitches.Where(pitch => pitch is >= 0 and <= MaxKey).Select(pitch => (byte)pitch).Distinct().ToList();
        return keys.Count == 0 ? null : PreviewOf(track, isDrums, keys, velocity, program: program);
    }

    /// <summary>
    /// The short MIDI of pitches played one after the other on the track's own instrument: note n starts <paramref name="stepTicks"/> after note n-1 and lasts
    /// <paramref name="noteTicks"/> (480 ticks are a quarter note). A scale is heard with a step as long as the notes, a chord strummed with a short step.
    /// Null when there are no pitches or one of them is no MIDI key: a pitch is never moved to play it.
    /// </summary>
    public static byte[]? PreviewRunMidi(Track track, IReadOnlyList<int> pitches, int stepTicks, int noteTicks)
    {
        if (pitches.Count == 0 || pitches.Any(pitch => pitch is < 0 or > MaxKey))
        {
            return null;
        }

        var channel = (FourBitNumber)(int)track.PlaybackInfo.PrimaryChannel;
        var chunk = new TrackChunk();
        chunk.Events.Add(new Melanchall.DryWetMidi.Core.ProgramChangeEvent((SevenBitNumber)(int)track.PlaybackInfo.Program) { Channel = channel });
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
    /// with the track's volume as the channel volume. Null for a muted track and for a sound that is no MIDI key.
    /// </summary>
    public static byte[]? PadMidi(Track track, int sound, int? velocity)
    {
        bool isSilent = track.PlaybackInfo.IsMute || sound is < 0 or > MaxKey;
        return isSilent ? null : PreviewOf(track, isDrums: true, [(byte)sound], velocity, withTrackVolume: true);
    }

    /// <summary>The channel volume (controller 7) the song's MIDI gives the track: its Guitar Pro volume (0 to 16) on the 0 to 127 scale of the writer.</summary>
    private static int ChannelVolumeOf(Track track) => Math.Clamp((int)track.PlaybackInfo.Volume * VolumeStep, 0, MaxKey);

    private static byte[] PreviewOf(Track track, bool isDrums, List<byte> keys, int? velocity = null, bool withTrackVolume = false, int? program = null)
    {
        var channel = (FourBitNumber)(isDrums ? PercussionChannel : (int)track.PlaybackInfo.PrimaryChannel);
        int loudness = Math.Clamp(velocity ?? PreviewVelocity, 1, MaxKey);
        var chunk = new TrackChunk();
        chunk.Events.Add(new Melanchall.DryWetMidi.Core.ProgramChangeEvent((SevenBitNumber)(program ?? (int)track.PlaybackInfo.Program)) { Channel = channel });
        if (withTrackVolume)
        {
            chunk.Events.Add(new Melanchall.DryWetMidi.Core.ControlChangeEvent((SevenBitNumber)VolumeController, (SevenBitNumber)ChannelVolumeOf(track)) { Channel = channel });
        }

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
