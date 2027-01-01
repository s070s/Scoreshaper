using System.IO.Compression;
using System.Text.Json;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The exact MIDI values of a song (<see cref="NotePerformances"/>) kept as one extra entry inside a backup copy (a .gp is a zip), so a song
/// restored after a crash still has the velocities, offsets and lengths the roll gave it (BR-GG11). Guitar Pro and <c>ScoreReader</c> ignore the
/// entry; a saved .gp never gets it (a save rounds the values and warns, BR-GG2). The values are listed by the note's number in song order, with the
/// note count beside them, so a song that reads back with other notes gets no values rather than wrong ones. The trill speeds (by note number) and the
/// keyswitch maps (by track number) and the volume and pan changes (by place), which the file cannot hold either, are in the same entry; an entry
/// without them is one of an earlier version. So are the track colours, pitch ranges and parts, which ScoreShaper keeps beside the song file by track number:
/// the copy holds them with its own track numbers.
/// </summary>
public static class NotePerformanceEntry
{
    /// <summary>The entry's name inside the zip.</summary>
    public const string EntryName = "ScoreShaper/midi-values.json";

    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private sealed record NoteValues(int Index, int? Velocity, int OffsetTicks, int? LengthTicks, int? Keyswitch, List<PitchWheelPoint> Wheel, int SwingTicks);

    private sealed record TrillValues(int Index, int Speed);

    private sealed record MapValues(int Track, string Map, int LeadTicks);

    private sealed record ColourValues(int Track, int Colour);

    private sealed record RangeValues(int Track, int Low, int High);

    private sealed record PartValues(string Name, List<int> Tracks);

    private sealed record MarkValues(List<ColourValues> Colours, List<RangeValues> Ranges, List<PartValues> Parts);

    private sealed record SongValues(int NoteCount, List<NoteValues> Notes, List<TrillValues>? Trills = null, List<MapValues>? Maps = null,
        List<LevelChange>? Levels = null, MarkValues? Marks = null);

    /// <summary>
    /// The .gp bytes with the values entry added (or replaced). Every copy gets it, empty lists included: a song whose last colour or marked track went
    /// must not take the lists beside the song file again.
    /// </summary>
    public static byte[] AddTo(byte[] guitarProBytes, Score score)
    {
        var notes = ScoreFacts.AllNotes(score).ToList();
        var valued = new List<NoteValues>();
        for (int index = 0; index < notes.Count; index++)
        {
            var values = NotePerformances.Get(notes[index]);
            if (values is not null)
            {
                valued.Add(new NoteValues(index, values.Velocity, values.OffsetTicks, values.LengthTicks, values.Keyswitch, [.. values.Wheel], values.SwingTicks));
            }
        }

        var trills = TrillSpeedsOf(notes);
        var maps = KeyswitchMapsOf(score);
        var levels = SongLevelChanges.Of(score);
        var marks = MarksOf(score);
        using var stream = new MemoryStream();
        stream.Write(guitarProBytes);
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            zip.GetEntry(EntryName)?.Delete();
            using var entryStream = zip.CreateEntry(EntryName, CompressionLevel.Optimal).Open();
            JsonSerializer.Serialize(entryStream, new SongValues(notes.Count, valued, trills, maps, levels, marks), JsonOptions);
        }

        return stream.ToArray();
    }

    /// <summary>
    /// Gives the notes of the song the values the file's entry holds. Returns how many notes got values: 0 for a file without the entry, an entry
    /// that cannot be read, or a song whose note count differs from the one the entry was made for.
    /// </summary>
    public static int ApplyTo(string guitarProPath, Score score)
    {
        var stored = Read(guitarProPath);
        var notes = ScoreFacts.AllNotes(score).ToList();
        if (stored is null || stored.NoteCount != notes.Count)
        {
            return 0;
        }

        int given = 0;
        foreach (var note in stored.Notes.Where(note => note.Index >= 0 && note.Index < notes.Count))
        {
            var values = new NotePerformance(note.Velocity, note.OffsetTicks, note.LengthTicks, note.Wheel, note.Keyswitch, note.SwingTicks);
            if (values.Problem().Length == 0)
            {
                NotePerformances.Set(notes[note.Index], values);
                given++;
            }
        }

        ApplyTrillSpeeds(stored.Trills ?? [], notes);
        ApplyKeyswitchMaps(stored.Maps ?? [], score);
        if (stored.Levels is not null)
        {
            SongLevelChanges.Replace(score, stored.Levels);
        }

        return given;
    }

    /// <summary>
    /// Gives the tracks of the song the colours, ranges and parts the file's entry holds. False for a file without them (a copy of an earlier version):
    /// the caller then takes them from the lists beside the song file.
    /// </summary>
    public static bool ApplyMarksTo(string guitarProPath, Score score)
    {
        if (Read(guitarProPath)?.Marks is not { } marks)
        {
            return false;
        }

        ApplyColours(marks.Colours, score);
        ApplyRanges(marks.Ranges, score);
        ApplyParts(marks.Parts, score);
        return true;
    }

    private static MarkValues MarksOf(Score score) => new(
        TrackColours.WithColour(score).Select(track => new ColourValues((int)track.Index, TrackColours.Of(track)!.Value)).ToList(),
        TrackRanges.WithCustomRange(score).Select(track => new RangeValues((int)track.Index, TrackRanges.Custom(track)!.Low, TrackRanges.Custom(track)!.High)).ToList(),
        SongParts.Of(score).Select(part => new PartValues(part.Name, [.. SongParts.IndexesOf(score, part)])).ToList());

    private static void ApplyColours(List<ColourValues> colours, Score score)
    {
        foreach (var stored in colours.Where(stored => stored.Colour >= 0 && stored.Colour < TrackColours.Names.Count))
        {
            if (score.Tracks.ElementAtOrDefault(stored.Track) is { } track)
            {
                TrackColours.Set(track, stored.Colour);
            }
        }
    }

    private static void ApplyRanges(List<RangeValues> ranges, Score score)
    {
        foreach (var stored in ranges)
        {
            var range = new PitchRange(stored.Low, stored.High);
            if (range.Problem().Length == 0 && score.Tracks.ElementAtOrDefault(stored.Track) is { } track)
            {
                TrackRanges.Set(track, range);
            }
        }
    }

    private static void ApplyParts(List<PartValues> parts, Score score)
    {
        foreach (var stored in parts)
        {
            var tracks = stored.Tracks.Select(index => score.Tracks.ElementAtOrDefault(index)).OfType<Track>().ToList();
            if (tracks.Count > 0 && SongParts.Add(score, stored.Name, out var part).Length == 0)
            {
                part!.Tracks.Clear();
                part.Tracks.AddRange(tracks);
            }
        }
    }

    /// <summary>The trill speeds a Guitar Pro file loses: it reads every trill back in sixteenth notes.</summary>
    private static List<TrillValues> TrillSpeedsOf(List<Note> notes) => notes.Select((note, index) => (note, index))
        .Where(entry => entry.note.IsTrill && entry.note.TrillSpeed != Duration.Sixteenth)
        .Select(entry => new TrillValues(entry.index, (int)entry.note.TrillSpeed))
        .ToList();

    private static List<MapValues> KeyswitchMapsOf(Score score) => score.Tracks
        .Select(track => (track, map: KeyswitchMaps.Of(track)))
        .Where(entry => entry.map is not null)
        .Select(entry => new MapValues((int)entry.track.Index, entry.map!.Text, entry.map.LeadTicks))
        .ToList();

    private static void ApplyTrillSpeeds(List<TrillValues> trills, List<Note> notes)
    {
        foreach (var trill in trills.Where(trill => trill.Index >= 0 && trill.Index < notes.Count && Enum.IsDefined((Duration)trill.Speed)))
        {
            notes[trill.Index].TrillSpeed = (Duration)trill.Speed;
        }
    }

    private static void ApplyKeyswitchMaps(List<MapValues> maps, Score score)
    {
        foreach (var stored in maps.Where(stored => stored.Track >= 0 && stored.Track < score.Tracks.Count))
        {
            if (KeyswitchMap.TryParse(stored.Map, stored.LeadTicks, out var map, out _))
            {
                KeyswitchMaps.Set(score.Tracks[stored.Track], map);
            }
        }
    }

    private static SongValues? Read(string path)
    {
        try
        {
            using var zip = ZipFile.OpenRead(path);
            var entry = zip.GetEntry(EntryName);
            if (entry is null)
            {
                return null;
            }

            using var entryStream = entry.Open();
            return JsonSerializer.Deserialize<SongValues>(entryStream, JsonOptions);
        }
        catch (Exception error) when (error is InvalidDataException or IOException or JsonException)
        {
            // A copy whose values cannot be read still opens as the written song; only the exact values are lost.
            return null;
        }
    }
}
