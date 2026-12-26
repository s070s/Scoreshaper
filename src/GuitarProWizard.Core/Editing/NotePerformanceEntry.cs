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
/// without them is one of an earlier version.
/// </summary>
public static class NotePerformanceEntry
{
    /// <summary>The entry's name inside the zip.</summary>
    public const string EntryName = "ScoreShaper/midi-values.json";

    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private sealed record NoteValues(int Index, int? Velocity, int OffsetTicks, int? LengthTicks, int? Keyswitch, List<PitchWheelPoint> Wheel, int SwingTicks);

    private sealed record TrillValues(int Index, int Speed);

    private sealed record MapValues(int Track, string Map, int LeadTicks);

    private sealed record SongValues(int NoteCount, List<NoteValues> Notes, List<TrillValues>? Trills = null, List<MapValues>? Maps = null,
        List<LevelChange>? Levels = null);

    /// <summary>The .gp bytes with the values entry added (or replaced); the bytes stay as they are when no note has values.</summary>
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
        if (valued.Count == 0 && trills.Count == 0 && maps.Count == 0 && levels.Count == 0)
        {
            return guitarProBytes;
        }

        using var stream = new MemoryStream();
        stream.Write(guitarProBytes);
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            zip.GetEntry(EntryName)?.Delete();
            using var entryStream = zip.CreateEntry(EntryName, CompressionLevel.Optimal).Open();
            JsonSerializer.Serialize(entryStream, new SongValues(notes.Count, valued, trills, maps, levels), JsonOptions);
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
