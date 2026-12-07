using AlphaTab.Model;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Midi;
using GuitarProWizard.Core.Playback;
using Melanchall.DryWetMidi.Common;
using Melanchall.DryWetMidi.Core;
using AlphaMidi = AlphaTab.Midi;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;
using DryWetFile = Melanchall.DryWetMidi.Core.MidiFile;

namespace GuitarProWizard.Core.Editing;

/// <summary>A beat of the edited song: the bar index and the beat's index in the first voice of the track's first staff.</summary>
public sealed record PlayPosition(int Bar, int Beat);

/// <summary>
/// The edited song as playable MIDI, and the map between cursor positions and MIDI time, so the cursor can follow
/// playback and playback can start at the cursor. The MIDI is made with the same writer as every export, in the play
/// temp folder, and made again only after <see cref="MarkChanged"/>. A bar that repeats is played more than once, so a
/// position has one start tick per time it is played. Only the sound output stays in the app's player.
/// </summary>
public sealed class EditorPlayback(Score score, string? tempRoot = null) : IDisposable
{
    private const int PercussionChannel = 9;
    private const int MaxKey = 127;
    private const double MillisecondsPerSecond = 1000;
    private const int PreviewTicksPerQuarter = 480;
    private const int PreviewVelocity = 90;

    private PlayableMidi? playable;
    private IReadOnlyList<int> mutedTracks = [];
    private TempoClock? clock;
    private List<(double Start, double End, MasterBar Bar)> playedBars = [];

    /// <summary>Forget the made MIDI: the next <see cref="TryPrepare"/> writes the song again.</summary>
    public void MarkChanged()
    {
        Dispose();
        playedBars = [];
    }

    /// <summary>The tracks (by index) that are silent in the MIDI made next; a change drops the made MIDI. Times stay the same: the notes are only made silent.</summary>
    public void SetMutedTracks(IReadOnlyList<int> tracks)
    {
        if (tracks.Order().SequenceEqual(mutedTracks.Order()))
        {
            return;
        }

        mutedTracks = tracks;
        Dispose();
    }

    public void Dispose()
    {
        playable?.Dispose();
        playable = null;
        clock = null;
    }

    /// <summary>Writes the song to a temporary MIDI unless it is still there from before. Problem is a short plain sentence when it cannot be played.</summary>
    public bool TryPrepare(out PlayableMidi? midi, out string problem)
    {
        midi = playable;
        problem = "";
        if (playable != null)
        {
            return true;
        }

        string folder = Path.Combine(tempRoot ?? Path.Combine(Path.GetTempPath(), PartPlayback.TempFolderName), Guid.NewGuid().ToString("N"));
        try
        {
            byte[] bytes = Silenced(MidiWriter.ToBytes(score));
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, "edited" + MidiWriter.Extension);
            File.WriteAllBytes(path, bytes);
            clock = new TempoClock(MidiFileReader.Read(bytes));
            playedBars = ReadPlayedBars();
            playable = new PlayableMidi(path, folder);
            midi = playable;
            return true;
        }
        catch (Exception error)
        {
            // Any reader or writer failure means this song cannot be played now; the editor shows the sentence, never a crash.
            new PlayableMidi("", folder).Dispose();
            problem = $"This song cannot be played: {error.Message}";
            return false;
        }
    }

    /// <summary>Every start of the beat in the MIDI, in milliseconds (one per time its bar is played); empty before <see cref="TryPrepare"/> or when the beat is not there.</summary>
    public IReadOnlyList<double> StartsInMilliseconds(int track, PlayPosition position) =>
        StartTicks(track, position).Select(tick => clock!.SecondsAt((long)Math.Round(tick)) * MillisecondsPerSecond).ToList();

    /// <summary>Every start of the beat in MIDI ticks (one per time its bar is played), in play order.</summary>
    public IReadOnlyList<double> StartTicks(int track, PlayPosition position)
    {
        var beat = FindBeat(track, position);
        if (beat is null)
        {
            return [];
        }

        return playedBars.Where(played => (int)played.Bar.Index == position.Bar).Select(played => played.Start + beat.PlaybackStart).ToList();
    }

    /// <summary>The beat that sounds at the time (milliseconds from the start of the MIDI) in the track, or null before the start or after the end.</summary>
    public PlayPosition? PositionAt(int track, double milliseconds)
    {
        if (clock is null || milliseconds < 0)
        {
            return null;
        }

        long tick = clock.TickAt(milliseconds / MillisecondsPerSecond);
        var played = playedBars.FirstOrDefault(candidate => tick >= candidate.Start && tick < candidate.End);
        if (played.Bar is null)
        {
            return null;
        }

        var voice = BarOf(track, (int)played.Bar.Index)?.Voices[0];
        var beat = voice?.Beats.LastOrDefault(candidate => played.Start + candidate.PlaybackStart <= tick);
        return beat is null ? null : new PlayPosition((int)played.Bar.Index, (int)beat.Index);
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
    public static byte[]? PreviewPitchMidi(Track track, int pitch) =>
        pitch is >= 0 and <= MaxKey ? PreviewOf(track, false, [(byte)pitch]) : null;

    private static byte[] PreviewOf(Track track, bool isDrums, List<byte> keys)
    {
        var channel = (FourBitNumber)(isDrums ? PercussionChannel : (int)track.PlaybackInfo.PrimaryChannel);
        var chunk = new TrackChunk();
        chunk.Events.Add(new Melanchall.DryWetMidi.Core.ProgramChangeEvent((SevenBitNumber)(int)track.PlaybackInfo.Program) { Channel = channel });
        chunk.Events.AddRange(keys.Select(key => new Melanchall.DryWetMidi.Core.NoteOnEvent((SevenBitNumber)key, (SevenBitNumber)PreviewVelocity) { Channel = channel }));
        chunk.Events.AddRange(keys.Select((key, index) =>
            new Melanchall.DryWetMidi.Core.NoteOffEvent((SevenBitNumber)key, (SevenBitNumber)0) { Channel = channel, DeltaTime = index == 0 ? PreviewTicksPerQuarter : 0 }));
        using var stream = new MemoryStream();
        new DryWetFile(chunk) { TimeDivision = new TicksPerQuarterNoteTimeDivision(PreviewTicksPerQuarter) }.Write(stream);
        return stream.ToArray();
    }

    /// <summary>Writes a preview MIDI to its own temporary folder; the player that plays it deletes it when it stops. Can throw IOException or UnauthorizedAccessException.</summary>
    public static PlayableMidi WritePreview(byte[] bytes)
    {
        string folder = Path.Combine(Path.GetTempPath(), PartPlayback.TempFolderName, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, "preview" + MidiWriter.Extension);
        File.WriteAllBytes(path, bytes);
        return new PlayableMidi(path, folder);
    }

    // A note that starts with velocity 0 makes no sound, and no time in the file changes.
    private byte[] Silenced(byte[] bytes)
    {
        if (mutedTracks.Count == 0)
        {
            return bytes;
        }

        var channels = mutedTracks.Where(index => index >= 0 && index < score.Tracks.Count).SelectMany(ChannelsOf).ToHashSet();
        using var input = new MemoryStream(bytes);
        var file = DryWetFile.Read(input);
        var starts = file.GetTrackChunks().SelectMany(chunk => chunk.Events).OfType<Melanchall.DryWetMidi.Core.NoteOnEvent>();
        foreach (var start in starts.Where(note => channels.Contains(note.Channel)))
        {
            start.Velocity = (SevenBitNumber)0;
        }

        using var output = new MemoryStream();
        file.Write(output);
        return output.ToArray();
    }

    private IEnumerable<int> ChannelsOf(int trackIndex)
    {
        var track = score.Tracks[trackIndex];
        yield return (int)track.PlaybackInfo.PrimaryChannel;
        yield return (int)track.PlaybackInfo.SecondaryChannel;
        if (track.Staves[0].IsPercussion)
        {
            yield return PercussionChannel;
        }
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
        var voice = BarOf(track, position.Bar)?.Voices[0];
        return voice is not null && position.Beat >= 0 && position.Beat < voice.Beats.Count ? voice.Beats[position.Beat] : null;
    }

    private Bar? BarOf(int track, int bar)
    {
        if (track < 0 || track >= score.Tracks.Count)
        {
            return null;
        }

        var bars = score.Tracks[track].Staves[0].Bars;
        return bar >= 0 && bar < bars.Count ? bars[bar] : null;
    }

    // The bars in the order they are played (a repeat plays its bars again) with their start and end tick, from alphaTab's own generator.
    private List<(double Start, double End, MasterBar Bar)> ReadPlayedBars()
    {
        var handler = new AlphaMidi.AlphaSynthMidiFileHandler(new AlphaMidi.MidiFile { Format = AlphaMidi.MidiFileFormat.MultiTrack }, true);
        var generator = new AlphaMidi.MidiFileGenerator(score, ScoreReader.CreateAlphaTabSettings(), handler);
        generator.Generate();
        return generator.TickLookup.MasterBars.Select(played => (played.Start, played.End, played.MasterBar)).ToList();
    }
}
