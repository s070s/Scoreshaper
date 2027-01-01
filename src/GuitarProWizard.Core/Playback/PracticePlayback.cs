using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Help;
using GuitarProWizard.Core.Midi;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Tracks;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;

namespace GuitarProWizard.Core.Playback;

/// <summary>
/// What to practise: a speed (one of <see cref="PlaybackSpeeds.Choices"/>), an optional count-in of one or two bars (its clicks as loud as the Editor's metronome volume says, in the Editor's click sound)
/// and an optional loop of bars (both bar numbers or neither).
/// </summary>
public sealed record PracticeRequest(
    int SpeedPercent = PracticeSpeeds.FullSpeed, bool CountIn = false, int? FirstBar = null, int? LastBar = null, int ClickVolumePercent = ClickTrack.LoudestVolumePercent,
    ClickSound Sound = ClickSound.Click, int CountInBars = ClickSounds.OneBar);

/// <summary>The loop as places in the practice MIDI: the player starts there and goes back to Start when it reaches End.</summary>
public sealed record PracticeLoop(TimeSpan Start, TimeSpan End);

/// <summary>
/// The practice MIDI and where things are in it. <paramref name="Bars"/> are its bars as the count-in clicks them;
/// <paramref name="FirstBarCounted"/> is the first one with the meter a count-in has there (a short first bar is counted in as a bar of the second).
/// </summary>
public sealed record PracticeResult(byte[] Midi, PracticeLoop? Loop, IReadOnlyList<PlayedBar> Bars, PlayedBar FirstBarCounted)
{
    /// <summary>
    /// The end of the part's last bar at the practice speed, so silent bars at the end are played (and go round in a loop); 0 when the file's end marks
    /// say nothing usable, and the play then ends with the last note.
    /// </summary>
    public double EndOfMusicMilliseconds { get; init; }
}

/// <summary>
/// Practice playback of one part, made from its MIDI only (a Guitar Pro part is converted to MIDI first, as Play does):
/// tempo events are scaled. The count-in's clicks are not in the file: they are made for the place where playing starts
/// (<see cref="CountInAt"/>). No note is added, moved or reordered, so
/// the pitches are those of the part. The loop is returned as start and end times, not as a cut-out MIDI: the player
/// already seeks to a place, the instruments and controllers set at the start of the file stay valid, and a note held
/// across a bar line is not cut.
/// </summary>
public static class PracticePlayback
{
    private const int QuartersPerWholeNote = 4;
    private const double MillisecondsPerSecond = 1000;
    private const double MicrosecondsPerMinute = 60_000_000;
    private const double DefaultBeatsPerMinute = 120;

    private static readonly IReadOnlyList<int> AllowedSpeeds = PlaybackSpeeds.Choices;

    private const string NoNotesText = "This part has no notes to practise.";

    /// <summary>Makes the practice MIDI in memory. Problem is a plain sentence when the request cannot be done; then nothing is made.</summary>
    public static bool TryMake(byte[] midi, PracticeRequest request, out PracticeResult? result, out string problem)
    {
        result = null;
        problem = CheckSpeedAndBars(request);
        if (problem.Length > 0)
        {
            return false;
        }

        try
        {
            return Make(midi, request, out result, out problem);
        }
        catch (Exception error)
        {
            // Any reader or writer failure means this one part cannot be practised; the window shows the sentence, never a crash.
            problem = ErrorText.Describe(error, "This part cannot be practised", ErrorText.TryAgainOrSupport);
            return false;
        }
    }

    /// <summary>Makes the practice MIDI of the file Play would play, in memory (<see cref="PracticeResult.Midi"/>); nothing is written anywhere.</summary>
    public static bool TryPrepare(IReadOnlyList<string> outputs, PracticeRequest request, out PracticeResult? result, out string problem)
    {
        result = null;
        if (!PartPlayback.TryChoose(outputs, out string? chosen, out problem))
        {
            return false;
        }

        byte[] source;
        try
        {
            source = PartPlayback.MidiBytesOf(chosen!);
        }
        catch (Exception error)
        {
            problem = ErrorText.Describe(error, "This part cannot be practised", ErrorText.TryAgainOrSupport);
            return false;
        }

        return TryMake(source, request, out result, out problem);
    }

    /// <summary>
    /// The clicks before playing starts at <paramref name="start"/>, with the time signature and tempo of that bar, on its beats, as the Editor makes them.
    /// Null without a count-in. At volume 0 the count-in keeps its length and has no clicks.
    /// </summary>
    public static CountIn? CountInAt(PracticeResult result, PracticeRequest request, TimeSpan start)
    {
        if (!request.CountIn)
        {
            return null;
        }

        var bars = result.Bars;
        if (start.TotalMilliseconds < bars[0].EndMilliseconds)
        {
            bars = [result.FirstBarCounted, .. bars.Skip(1)];
        }

        var countIn = ClickTrack.CountInBefore(bars, start.TotalMilliseconds, request.ClickVolumePercent, request.Sound, request.CountInBars);
        bool isSilent = request.ClickVolumePercent <= ClickTrack.SilentVolumePercent;
        return countIn is not null && isSilent ? countIn with { Clicks = [] } : countIn;
    }

    private static string CheckSpeedAndBars(PracticeRequest request)
    {
        if (!AllowedSpeeds.Contains(request.SpeedPercent))
        {
            return $"Practice speed can be {string.Join(", ", AllowedSpeeds)}%, not {request.SpeedPercent}.";
        }

        if (request.FirstBar.HasValue != request.LastBar.HasValue)
        {
            return "Give both the first and the last bar of the loop.";
        }

        if (request.FirstBar < 1 || request.LastBar < request.FirstBar)
        {
            return "The loop needs a first bar of 1 or more and a last bar that is not before it.";
        }

        return "";
    }

    private static bool Make(byte[] midi, PracticeRequest request, out PracticeResult? result, out string problem)
    {
        result = null;
        problem = "";
        var song = MidiFileReader.Read(midi);
        long lastTick = song.Parts.SelectMany(part => part.Notes).Select(note => Math.Max(note.StartTick, note.EndTick)).DefaultIfEmpty(0).Max();
        if (lastTick == 0)
        {
            problem = NoNotesText;
            return false;
        }

        var clock = new TempoClock(song);
        long? partEnd = PartEnd.Of(song);
        int barCount = clock.BarBeatAtTick((partEnd ?? lastTick) - 1).Bar;
        if (request.LastBar > barCount)
        {
            problem = $"This part has {barCount} bars, so a loop up to bar {request.LastBar} is not possible.";
            return false;
        }

        byte[] practiceBytes = MakeBytes(midi, request);
        var practiceSong = MidiFileReader.Read(practiceBytes);
        var practiceClock = new TempoClock(practiceSong);
        PracticeLoop? loop = null;
        if (request.FirstBar.HasValue)
        {
            // The bars are counted on the original part; the same ticks are looked up at the practice tempo.
            loop = new PracticeLoop(
                TimeAt(practiceClock, clock.TickAtBar(request.FirstBar.Value)),
                TimeAt(practiceClock, clock.TickAtBar(request.LastBar!.Value + 1)));
        }

        int ticksPerQuarter = practiceSong.TicksPerQuarter;
        var bars = Enumerable.Range(1, barCount)
            .Select(bar => PlayedBarOf(practiceClock, bar, practiceClock.MeterAt(practiceClock.TickAtBar(bar)), ticksPerQuarter))
            .ToList();
        var firstBarCounted = PlayedBarOf(practiceClock, 1, (practiceClock.FirstBeatTicks, practiceClock.FirstBarBeats), ticksPerQuarter);
        double endOfMusic = partEnd is { } end ? practiceClock.SecondsAt(end) * MillisecondsPerSecond : 0;
        result = new PracticeResult(practiceBytes, loop, bars, firstBarCounted) { EndOfMusicMilliseconds = endOfMusic };
        return true;
    }

    private static TimeSpan TimeAt(TempoClock clock, long tick) => TimeSpan.FromSeconds(clock.SecondsAt(tick));

    private static PlayedBar PlayedBarOf(TempoClock clock, int bar, (long BeatTicks, int Beats) meter, int ticksPerQuarter)
    {
        long start = clock.TickAtBar(bar);
        double startMilliseconds = clock.SecondsAt(start) * MillisecondsPerSecond;
        // The beat at the tempo the bar starts with: a count-in is even.
        double beatMilliseconds = (clock.SecondsAt(start + meter.BeatTicks) * MillisecondsPerSecond) - startMilliseconds;
        int denominator = (int)(QuartersPerWholeNote * ticksPerQuarter / Math.Max(1, meter.BeatTicks));
        double endMilliseconds = clock.SecondsAt(clock.TickAtBar(bar + 1)) * MillisecondsPerSecond;
        return new PlayedBar(startMilliseconds, endMilliseconds, meter.Beats, denominator, beatMilliseconds);
    }

    private static byte[] MakeBytes(byte[] midi, PracticeRequest request)
    {
        MidiFile file;
        using (var input = new MemoryStream(midi))
        {
            file = MidiFile.Read(input, MidiFileReader.TolerantReading);
        }

        var chunks = file.GetTrackChunks().ToList();
        ScaleTempos(chunks, request.SpeedPercent);

        using var output = new MemoryStream();
        file.Write(output);
        return output.ToArray();
    }

    private static void ScaleTempos(List<TrackChunk> chunks, int speedPercent)
    {
        if (speedPercent == PracticeSpeeds.FullSpeed)
        {
            return;
        }

        bool hasStartTempo = false;
        foreach (var chunk in chunks)
        {
            using var manager = chunk.ManageTimedEvents();
            foreach (var timed in manager.Objects.Where(timed => timed.Event is SetTempoEvent))
            {
                var tempo = (SetTempoEvent)timed.Event;
                tempo.MicrosecondsPerQuarterNote = ScaledMicroseconds(tempo.MicrosecondsPerQuarterNote, speedPercent);
                hasStartTempo |= timed.Time == 0;
            }
        }

        if (!hasStartTempo)
        {
            // Without a tempo at the start MIDI plays at 120 beats per minute; the slower speed needs its own mark there.
            chunks[0].Events.Insert(0, new SetTempoEvent(ScaledMicroseconds((long)(MicrosecondsPerMinute / DefaultBeatsPerMinute), speedPercent)));
        }
    }

    private static long ScaledMicroseconds(long microsecondsPerQuarter, int speedPercent)
    {
        double beatsPerMinute = MicrosecondsPerMinute / microsecondsPerQuarter;
        return (long)Math.Round(MicrosecondsPerMinute / TempoScaler.Scaled(beatsPerMinute, speedPercent));
    }
}
