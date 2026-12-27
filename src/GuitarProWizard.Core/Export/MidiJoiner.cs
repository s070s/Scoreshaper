using Melanchall.DryWetMidi.Core;

namespace GuitarProWizard.Core.Export;

/// <summary>
/// Puts the MIDI files of several parts one after another on one timeline (horizontal, never stacked). Each part keeps its
/// notes, tempo changes and time signatures; a track is one instrument (name and program), so an instrument a part does
/// not play is silent there. Between two parts come whole empty bars that take the time signature (and so the tempo, which
/// simply goes on) of the bar before.
/// </summary>
public static class MidiJoiner
{
    private const int NoProgram = -1;
    private const int DefaultNumerator = 4;
    private const int DefaultDenominator = 4;
    private const int QuartersPerWhole = 4;
    // The key of the track in front that holds only the tempos; a key made of a name and a program always has a bar in it.
    private const string ConductorKey = "";

    // Latin-1 turns every byte into one character and back, so the names of the parts stay the bytes they are.
    private static readonly System.Text.Encoding ByteForByte = System.Text.Encoding.Latin1;

    /// <summary>One track of one part, with its events at their time in the part.</summary>
    private sealed record PartTrack(string Key, bool HasNotes, long EndTime, List<(long Time, MidiEvent Event)> Events, string SongTitle);

    /// <summary>The joined file as bytes. Throws InvalidDataException with a plain sentence when a part cannot be joined.</summary>
    public static byte[] Join(IReadOnlyList<byte[]> partFiles, int gapBars)
    {
        long ticksPerQuarter = 0;
        long offset = 0;
        var joined = new Dictionary<string, List<(long Time, MidiEvent Event)>>();
        var songTitles = new HashSet<string>(StringComparer.Ordinal);
        foreach (byte[] partFile in partFiles)
        {
            var file = Read(partFile);
            long partTicks = (file.TimeDivision as TicksPerQuarterNoteTimeDivision)?.TicksPerQuarterNote
                ?? throw new InvalidDataException("A part's MIDI file does not count its time in beats.");
            if (ticksPerQuarter != 0 && partTicks != ticksPerQuarter)
            {
                throw new InvalidDataException("The parts' MIDI files count their time differently, so they cannot be joined.");
            }

            ticksPerQuarter = partTicks;
            var tracks = ReadTracks(file);
            var signatures = SignaturesOf(tracks);
            long length = LengthOf(tracks, signatures, ticksPerQuarter);
            if (length == 0)
            {
                throw new InvalidDataException("A part's MIDI file has no music in it.");
            }

            foreach (var track in tracks)
            {
                if (!joined.TryGetValue(track.Key, out var events))
                {
                    events = joined[track.Key] = [];
                }

                // A note that rings past the last bar ends where the next part begins, so it can never cut a note of the next part.
                events.AddRange(track.Events.Select(item => (offset + Math.Min(item.Time, length), item.Event)));
            }

            offset += length + gapBars * BarTicks(signatures, length - 1, ticksPerQuarter);
            songTitles.Add(tracks[0].SongTitle);
        }

        GiveSharedTitle(joined, songTitles);
        return ToBytes(joined, (short)ticksPerQuarter);
    }

    /// <summary>Parts of one song keep its title, once at the start; parts of several songs get none.</summary>
    private static void GiveSharedTitle(Dictionary<string, List<(long Time, MidiEvent Event)>> joined, HashSet<string> songTitles)
    {
        if (songTitles.Count != 1 || !joined.TryGetValue(ConductorKey, out var conductor))
        {
            return;
        }

        string title = songTitles.Single();
        if (title.Length > 0)
        {
            conductor.Insert(0, (0, new SequenceTrackNameEvent(title)));
        }
    }

    private static MidiFile Read(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        return MidiFile.Read(stream, new ReadingSettings { EndOfTrackStoringPolicy = EndOfTrackStoringPolicy.Store, TextEncoding = ByteForByte });
    }

    private static List<PartTrack> ReadTracks(MidiFile file)
    {
        var tracks = new List<PartTrack>();
        var seenKeys = new Dictionary<string, int>();
        foreach (var chunk in file.GetTrackChunks())
        {
            string name = chunk.Events.OfType<SequenceTrackNameEvent>().FirstOrDefault()?.Text ?? "";
            int program = chunk.Events.OfType<ProgramChangeEvent>().Select(change => (int)change.ProgramNumber).DefaultIfEmpty(NoProgram).First();
            string instrument = $"{name}|{program}";
            // Two tracks of one part with the same name and program stay two tracks.
            seenKeys[instrument] = seenKeys.GetValueOrDefault(instrument) + 1;
            var events = new List<(long Time, MidiEvent Event)>();
            long time = 0;
            long endTime = 0;
            foreach (var midiEvent in chunk.Events)
            {
                time += midiEvent.DeltaTime;
                if (midiEvent is EndOfTrackEvent)
                {
                    endTime = time;
                    continue;
                }

                events.Add((time, midiEvent));
            }

            bool hasNotes = events.Any(item => item.Event is NoteOnEvent);
            string key = $"{instrument}|{seenKeys[instrument]}";
            string songTitle = "";
            // The tracks of the tempos of all parts are one, whatever their titles are.
            if (tracks.Count == 0 && !hasNotes)
            {
                key = ConductorKey;
                songTitle = name;
                events.RemoveAll(item => item.Event is SequenceTrackNameEvent);
            }

            tracks.Add(new PartTrack(key, hasNotes, Math.Max(endTime, time), events, songTitle));
        }

        return tracks;
    }

    private static List<(long Time, int Numerator, int Denominator)> SignaturesOf(List<PartTrack> tracks) => tracks
        .SelectMany(track => track.Events)
        .Where(item => item.Event is TimeSignatureEvent)
        .Select(item => (item.Time, (int)((TimeSignatureEvent)item.Event).Numerator, (int)((TimeSignatureEvent)item.Event).Denominator))
        .OrderBy(signature => signature.Time)
        .ToList();

    /// <summary>
    /// The part's length in whole bars. alphaTab ends each track at the end of the part's last bar, but a track whose notes ring on
    /// ends later, so the shortest end of a track with notes is taken and cut back to the bar before it.
    /// </summary>
    private static long LengthOf(List<PartTrack> tracks, List<(long Time, int Numerator, int Denominator)> signatures, long ticksPerQuarter)
    {
        var noteTracks = tracks.Where(track => track.HasNotes).ToList();
        long end = noteTracks.Count > 0 ? noteTracks.Min(track => track.EndTime) : tracks.Select(track => track.EndTime).DefaultIfEmpty(0).Max();
        var signature = signatures.LastOrDefault(candidate => candidate.Time <= end);
        long barTicks = BarTicks(signatures, end, ticksPerQuarter);
        long barsStart = signature == default ? 0 : signature.Time;
        return barsStart + (end - barsStart) / barTicks * barTicks;
    }

    /// <summary>The length of the bar that holds the given time.</summary>
    private static long BarTicks(List<(long Time, int Numerator, int Denominator)> signatures, long time, long ticksPerQuarter)
    {
        var signature = signatures.LastOrDefault(candidate => candidate.Time <= time);
        int numerator = signature == default ? DefaultNumerator : signature.Numerator;
        int denominator = signature == default ? DefaultDenominator : signature.Denominator;
        return ticksPerQuarter * QuartersPerWhole * numerator / denominator;
    }

    private static byte[] ToBytes(Dictionary<string, List<(long Time, MidiEvent Event)>> joined, short ticksPerQuarter)
    {
        var file = new MidiFile { TimeDivision = new TicksPerQuarterNoteTimeDivision(ticksPerQuarter) };
        foreach (var events in joined.Values)
        {
            long previous = 0;
            var chunk = new TrackChunk();
            foreach (var (time, midiEvent) in events)
            {
                midiEvent.DeltaTime = time - previous;
                previous = time;
                chunk.Events.Add(midiEvent);
            }

            file.Chunks.Add(chunk);
        }

        using var stream = new MemoryStream();
        file.Write(stream, settings: new WritingSettings { TextEncoding = ByteForByte });
        return stream.ToArray();
    }
}
