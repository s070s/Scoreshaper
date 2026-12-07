using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Midi;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Tracks;
using Melanchall.DryWetMidi.Common;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;

namespace GuitarProWizard.Core.Playback;

/// <summary>What to practise: a speed (70, 85 or 100 percent), an optional count-in bar and an optional loop of bars (both bar numbers or neither).</summary>
public sealed record PracticeRequest(int SpeedPercent = PracticeSpeeds.FullSpeed, bool CountIn = false, int? FirstBar = null, int? LastBar = null);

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
    private const int AccentVelocity = 120;
    private const int ClickVelocity = 90;
    private const int ClickLengthShare = 4;
    private const double MicrosecondsPerMinute = 60_000_000;
    private const double DefaultBeatsPerMinute = 120;

    private static readonly int[] AllowedSpeeds = [70, 85, 100];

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
            problem = $"This part cannot be practised: {error.Message}";
            return false;
        }
    }

    /// <summary>
    /// Makes the practice MIDI of the file Play would play and writes it to a temporary file for the player (which
    /// deletes it when it stops). Nothing is written when the request is refused.
    /// </summary>
    public static bool TryPrepare(
        IReadOnlyList<string> outputs, PracticeRequest request, out PlayableMidi? playable, out PracticeResult? result, out string problem, string? tempRoot = null)
    {
        playable = null;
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
            problem = $"This part cannot be practised: {error.Message}";
            return false;
        }

        if (!TryMake(source, request, out result, out problem))
        {
            return false;
        }

        string root = tempRoot ?? Path.Combine(Path.GetTempPath(), PartPlayback.TempFolderName);
        string fileName = Path.GetFileNameWithoutExtension(chosen!) + Export.MidiWriter.Extension;
        return TryWrite(result!.Midi, root, fileName, out playable, out problem);
    }

    private static string CheckSpeedAndBars(PracticeRequest request)
    {
        if (!AllowedSpeeds.Contains(request.SpeedPercent))
        {
            return $"Practice speed can be {string.Join(", ", AllowedSpeeds)} percent, not {request.SpeedPercent}.";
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

        long shift = request.CountIn ? clock.FirstBeatTicks * clock.FirstBarBeats : 0;
        byte[] practiceBytes = MakeBytes(midi, request.SpeedPercent, shift, clock);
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

    private static byte[] MakeBytes(byte[] midi, int speedPercent, long shift, TempoClock clock)
    {
        MidiFile file;
        using (var input = new MemoryStream(midi))
        {
            file = MidiFile.Read(input, MidiFileReader.TolerantReading);
        }

        var chunks = file.GetTrackChunks().ToList();
        ScaleTempos(chunks, speedPercent);
        if (shift > 0)
        {
            ShiftNotesAndLaterEvents(chunks, shift);
            AddClicks(chunks[0], clock.FirstBeatTicks, clock.FirstBarBeats);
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

    /// <summary>One click per beat on the drum channel, the first one louder and higher.</summary>
    private static void AddClicks(TrackChunk chunk, long beatTicks, int beats)
    {
        long clickLength = Math.Max(1, beatTicks / ClickLengthShare);
        var channel = (FourBitNumber)DrumChannel;
        using var manager = chunk.ManageTimedEvents();
        for (int beat = 0; beat < beats; beat++)
        {
            bool isAccent = beat == 0;
            var key = (SevenBitNumber)(isAccent ? DrumSounds.CountInAccent : DrumSounds.CountInClick);
            var velocity = (SevenBitNumber)(isAccent ? AccentVelocity : ClickVelocity);
            long start = beat * beatTicks;
            manager.Objects.Add(new TimedEvent(new NoteOnEvent(key, velocity) { Channel = channel }, start));
            manager.Objects.Add(new TimedEvent(new NoteOffEvent(key, (SevenBitNumber)0) { Channel = channel }, start + clickLength));
        }
    }

    private static bool TryWrite(byte[] midi, string tempRoot, string fileName, out PlayableMidi? playable, out string problem)
    {
        playable = null;
        problem = "";
        string folder = Path.Combine(tempRoot, Guid.NewGuid().ToString("N"));
        PartPlayback.DeleteStaleFolders(tempRoot);
        try
        {
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, fileName);
            File.WriteAllBytes(path, midi);
            playable = new PlayableMidi(path, folder);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            new PlayableMidi("", folder).Dispose();
            problem = $"This part cannot be practised: {error.Message}";
            return false;
        }
    }
}
