using System.IO.Compression;
using System.Text.Json;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The exact MIDI values of a song (<see cref="NotePerformances"/>) kept as one extra entry inside a backup copy (a .gp is a zip), so a song
/// restored after a crash still has the velocities, offsets and lengths the roll gave it (BR-GG11). Guitar Pro and <c>ScoreReader</c> ignore the
/// entry; a saved .gp never gets it (a save rounds the values and warns, BR-GG2). The values are listed by the note's number in song order, with the
/// note count beside them, so a song that reads back with other notes gets no values rather than wrong ones.
/// </summary>
public static class NotePerformanceEntry
{
    /// <summary>The entry's name inside the zip.</summary>
    public const string EntryName = "ScoreShaper/midi-values.json";

    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private sealed record NoteValues(int Index, int? Velocity, int OffsetTicks, int? LengthTicks, int? Keyswitch, List<PitchWheelPoint> Wheel, int SwingTicks);

    private sealed record SongValues(int NoteCount, List<NoteValues> Notes);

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

        if (valued.Count == 0)
        {
            return guitarProBytes;
        }

        using var stream = new MemoryStream();
        stream.Write(guitarProBytes);
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            zip.GetEntry(EntryName)?.Delete();
            using var entryStream = zip.CreateEntry(EntryName, CompressionLevel.Optimal).Open();
            JsonSerializer.Serialize(entryStream, new SongValues(notes.Count, valued), JsonOptions);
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

        return given;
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
