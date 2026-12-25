using System.IO.Compression;
using System.Text.Json;
using GuitarProWizard.Core.Export;

namespace GuitarProWizard.Core.Audio;

/// <summary>What the check entry of a song file says: the notes still to check, and whether the checking is finished.</summary>
/// <param name="Checked">True when every unsure note was checked; the song is then normal input.</param>
/// <param name="UnsureNotes">The notes still unchecked (empty once <paramref name="Checked"/>).</param>
public sealed record AudioCheck(bool Checked, IReadOnlyList<NoteMark> UnsureNotes);

/// <summary>
/// The list of unsure notes of a song made from audio, kept as one extra entry inside the .gp file (a .gp is a zip). Guitar Pro
/// and <c>ScoreReader</c> ignore the entry. A run reads only this entry, never the score, to decide whether the song may be used.
/// </summary>
public static class AudioCheckFile
{
    /// <summary>The entry's name inside the zip; it carries no mark of where the song came from.</summary>
    public const string EntryName = "ScoreShaper/audio-check.json";

    public const string NeedsCheckingStart = "needs checking: ";

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    /// <summary>The .gp bytes with the check entry added (or replaced); the song itself is unchanged.</summary>
    public static byte[] AddTo(byte[] guitarProBytes, AudioCheck check)
    {
        using var stream = new MemoryStream();
        stream.Write(guitarProBytes);
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            zip.GetEntry(EntryName)?.Delete();
            using var entryStream = zip.CreateEntry(EntryName, CompressionLevel.Optimal).Open();
            JsonSerializer.Serialize(entryStream, check, JsonOptions);
        }

        return stream.ToArray();
    }

    /// <summary>Writes the song with the entry; the file is complete or not there at all (the safe-write helper).</summary>
    public static void Write(string path, byte[] guitarProBytes, AudioCheck check) =>
        SafeFile.WriteAllBytes(path, AddTo(guitarProBytes, check));

    /// <summary>The entry of a song file; null when the file has none (or is no zip). Throws <see cref="InvalidDataException"/> for a damaged entry.</summary>
    public static AudioCheck? Read(string path)
    {
        if (!path.EndsWith(GuitarProWriter.Extension, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        ZipArchive zip;
        try
        {
            zip = ZipFile.OpenRead(path);
        }
        catch (InvalidDataException)
        {
            // Not a zip at all: an ordinary read of the song reports that in its own words.
            return null;
        }

        using (zip)
        {
            var entry = zip.GetEntry(EntryName);
            return entry == null ? null : ParseEntry(entry);
        }
    }

    private static AudioCheck ParseEntry(ZipArchiveEntry entry)
    {
        try
        {
            using var entryStream = entry.Open();
            var check = JsonSerializer.Deserialize<AudioCheck>(entryStream, JsonOptions) ?? throw new InvalidDataException("The check list is empty.");
            if (check.UnsureNotes is null || check.UnsureNotes.Any(note => note is null))
            {
                throw new InvalidDataException("The check list in the file has no list of notes, or an empty note in it.");
            }

            return check;
        }
        catch (JsonException error)
        {
            throw new InvalidDataException("The check list in the file is damaged.", error);
        }
    }

    /// <summary>How many notes of the song file are still to check; 0 for a song without an entry, a checked one or an entry that cannot be read.</summary>
    public static int CountToCheck(string path)
    {
        try
        {
            var check = Read(path);
            return check is null || check.Checked ? 0 : check.UnsureNotes.Count;
        }
        catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    /// <summary>
    /// "" when the song may enter a run; otherwise the skip reason ("needs checking: 12 notes"). A file without an entry is normal input.
    /// A damaged entry skips the song: the file says it came from audio, so its unsure notes cannot be ruled out.
    /// A file that cannot be opened throws, so the run reports it like every other file it cannot read.
    /// </summary>
    public static string SkipReason(string path)
    {
        try
        {
            var check = Read(path);
            if (check == null || check.Checked || check.UnsureNotes.Count == 0)
            {
                return "";
            }

            int count = check.UnsureNotes.Count;
            return $"{NeedsCheckingStart}{count} {(count == 1 ? "note" : "notes")}";
        }
        catch (InvalidDataException)
        {
            return $"{NeedsCheckingStart}the check list in this file cannot be read.";
        }
    }
}
