using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Help;
using GuitarProWizard.Core.Midi;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Tracks;
using Melanchall.DryWetMidi.Common;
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

/// <summary>The practice MIDI and where things are in it: the count-in ends at CountInLength (zero without a count-in).</summary>
public sealed record PracticeResult(byte[] Midi, TimeSpan CountInLength, PracticeLoop? Loop);

/// <summary>
/// Practice playback of one part, made from its MIDI only (a Guitar Pro part is converted to MIDI first, as Play does):
/// tempo events are scaled and one bar of clicks is put in front. No note is added, moved in pitch or reordered, so
/// the pitches are those of the part. The loop is returned as start and end times, not as a cut-out MIDI: the player
/// already seeks to a place, the instruments and controllers set at the start of the file stay valid, and a note held
/// across a bar line is not cut.
/// </summary>
public static class PracticePlayback
{
    private const int DrumChannel = 9;
    private const int VolumeController = 7;
    private const int ClickLengthShare = 4;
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
        int barCount = clock.BarBeatAtTick(lastTick - 1).Bar;
        if (request.LastBar > barCount)
        {
            problem = $"This part has {barCount} bars, so a loop up to bar {request.LastBar} is not possible.";
            return false;
        }

        var meter = CountInMeterOf(clock, request);
        long shift = request.CountIn ? meter.BeatTicks * meter.Beats * ClickSounds.CountInBarsOf(request.CountInBars) : 0;
        byte[] practiceBytes = MakeBytes(midi, request, shift, meter);
        var practiceClock = new TempoClock(MidiFileReader.Read(practiceBytes));
        PracticeLoop? loop = null;
        if (request.FirstBar.HasValue)
        {
            // The bars are counted on the original part; the same ticks, moved by the count-in, are looked up at the practice tempo.
            loop = new PracticeLoop(
                TimeAt(practiceClock, shift + clock.TickAtBar(request.FirstBar.Value)),
                TimeAt(practiceClock, shift + clock.TickAtBar(request.LastBar!.Value + 1)));
        }

        result = new PracticeResult(practiceBytes, TimeAt(practiceClock, shift), loop);
        return true;
    }

    private static TimeSpan TimeAt(TempoClock clock, long tick) => TimeSpan.FromSeconds(clock.SecondsAt(tick));

    /// <summary>What the count-in clicks: its beat and beats, its tempo, and the tempo the file starts with (both at full speed).</summary>
    private sealed record CountInMeter(long BeatTicks, int Beats, long Tempo, long StartTempo);

    // A count-in before a loop that starts later is heard with that bar's time signature and tempo.
    private static CountInMeter CountInMeterOf(TempoClock clock, PracticeRequest request)
    {
        long startTempo = clock.MicrosecondsPerQuarterAt(0);
        if (request.FirstBar is not { } firstBar || firstBar == 1)
        {
            return new CountInMeter(clock.FirstBeatTicks, clock.FirstBarBeats, startTempo, startTempo);
        }

        long loopStart = clock.TickAtBar(firstBar);
        var (beatTicks, beats) = clock.MeterAt(loopStart);
        return new CountInMeter(beatTicks, beats, clock.MicrosecondsPerQuarterAt(loopStart), startTempo);
    }

    private static byte[] MakeBytes(byte[] midi, PracticeRequest request, long shift, CountInMeter meter)
    {
        MidiFile file;
        using (var input = new MemoryStream(midi))
        {
            file = MidiFile.Read(input, MidiFileReader.TolerantReading);
        }

        var chunks = file.GetTrackChunks().ToList();
        ScaleTempos(chunks, request.SpeedPercent);
        if (shift > 0)
        {
            ShiftNotesAndLaterEvents(chunks, shift);
            if (meter.Tempo != meter.StartTempo)
            {
                SetCountInTempo(chunks, ScaledMicroseconds(meter.Tempo, request.SpeedPercent), ScaledMicroseconds(meter.StartTempo, request.SpeedPercent), shift);
            }

            AddClicks(chunks[0], meter.BeatTicks, meter.Beats, ClickSounds.CountInBarsOf(request.CountInBars), request.ClickVolumePercent, request.Sound, DrumChannelVolume(chunks));
        }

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

    /// <summary>Moves every note and every event after the start by the count-in; settings at the very start (tempo, signature, instrument) stay there.</summary>
    private static void ShiftNotesAndLaterEvents(List<TrackChunk> chunks, long shift)
    {
        foreach (var chunk in chunks)
        {
            using var manager = chunk.ManageTimedEvents();
            foreach (var timed in manager.Objects.Where(timed => timed.Time > 0 || timed.Event is NoteEvent))
            {
                timed.Time += shift;
            }
        }
    }

    /// <summary>The count-in's tempo at the start of the file, and the file's own start tempo again where the clicks end.</summary>
    private static void SetCountInTempo(List<TrackChunk> chunks, long countInTempo, long startTempo, long shift)
    {
        foreach (var chunk in chunks)
        {
            using var manager = chunk.ManageTimedEvents();
            var atStart = manager.Objects.Where(timed => timed.Time == 0 && timed.Event is SetTempoEvent).ToList();
            foreach (var timed in atStart)
            {
                manager.Objects.Remove(timed);
            }
        }

        using var first = chunks[0].ManageTimedEvents();
        first.Objects.Add(new TimedEvent(new SetTempoEvent(countInTempo), 0));
        first.Objects.Add(new TimedEvent(new SetTempoEvent(startTempo), shift));
    }

    /// <summary>The drum channel's volume at the start of the part (its last controller 7 there), or the General MIDI default when the part sets none.</summary>
    private static int DrumChannelVolume(List<TrackChunk> chunks)
    {
        int volume = ClickTrack.DefaultChannelVolume;
        foreach (var chunk in chunks)
        {
            using var manager = chunk.ManageTimedEvents();
            foreach (var timed in manager.Objects.Where(timed => timed.Time == 0))
            {
                if (timed.Event is ControlChangeEvent control && (int)control.Channel == DrumChannel && (int)control.ControlNumber == VolumeController)
                {
                    volume = control.ControlValue;
                }
            }
        }

        return volume;
    }

    /// <summary>
    /// One click per beat on the drum channel for each bar of the count-in, the first beat of each bar louder (and higher for the Click sound): the metronome's keys and loudness (<see cref="ClickTrack"/>)
    /// at the chosen volume, with the velocity raised by what the drum channel's own volume takes off, so the clicks keep their loudness. No clicks at volume 0.
    /// </summary>
    private static void AddClicks(TrackChunk chunk, long beatTicks, int beatsPerBar, int bars, int volumePercent, ClickSound sound, int channelVolume)
    {
        if (volumePercent <= ClickTrack.SilentVolumePercent)
        {
            return;
        }

        long clickLength = Math.Max(1, beatTicks / ClickLengthShare);
        var channel = (FourBitNumber)DrumChannel;
        using var manager = chunk.ManageTimedEvents();
        for (int beat = 0; beat < beatsPerBar * bars; beat++)
        {
            bool isAccent = beat % beatsPerBar == 0;
            var key = (SevenBitNumber)(isAccent ? ClickSounds.FirstBeatKeyOf(sound) : ClickSounds.BeatKeyOf(sound));
            int wanted = ClickTrack.VelocityAt(isAccent ? ClickTrack.FirstBeatVelocity : ClickTrack.BeatVelocity, volumePercent);
            var velocity = (SevenBitNumber)ClickTrack.VelocityOnChannel(wanted, channelVolume);
            long start = beat * beatTicks;
            manager.Objects.Add(new TimedEvent(new NoteOnEvent(key, velocity) { Channel = channel }, start));
            manager.Objects.Add(new TimedEvent(new NoteOffEvent(key, (SevenBitNumber)0) { Channel = channel }, start + clickLength));
        }
    }
}
