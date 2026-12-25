using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;
using AlphaTab.Model;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// The song keeps its concert key in every bar and a written-pitch track only shows it moved (<see cref="Editing.WrittenKeySignature"/>). A Guitar Pro 7/8 file that names a part's
/// nominal key (Guitar Pro 8 does for a B flat clarinet) makes alphaTab's reader move the key itself, so the bars come back already written and would be moved twice. After such a
/// file is read, the bars of those tracks get the concert key of the file's bars back. The Guitar Pro files this app writes name no nominal key and are left as they are.
/// MusicXML files state written keys and are repaired from their own XML (<see cref="MusicXmlConcertKeys"/>).
/// </summary>
public static class ConcertKeyFixer
{
    private const string ScoreEntryName = "Content/score.gpif";
    private const string NominalKeyTag = "<NominalKey>";

    /// <summary><paramref name="musicXml"/> is the XML of a MusicXML file, null for any other file.</summary>
    public static void Fix(Score score, byte[] fileBytes, XDocument? musicXml)
    {
        if (musicXml is not null)
        {
            // Not FixMovedKeys: the key of the first part may be the written key of a clarinet.
            MusicXmlConcertKeys.Fix(score, musicXml);
            return;
        }

        FixNominalKeys(score, fileBytes);
        FixMovedKeys(score);
    }

    /// <summary>
    /// A written-pitch staff whose bars carry another key than the song's own was moved by alphaTab's reader (it does so for a Transpose element on a track after the first): the bars
    /// get the song's key of their master bar back. A staff the reader left alone, or one an octave or none away from the sound, is not touched.
    /// </summary>
    private static void FixMovedKeys(Score score)
    {
        foreach (var track in score.Tracks)
        {
            foreach (var staff in track.Staves.Where(staff => !staff.IsPercussion && (int)staff.DisplayTranspositionPitch % MusicLimits.SemitonesPerOctave != 0))
            {
                for (int barIndex = 0; barIndex < staff.Bars.Count && barIndex < score.MasterBars.Count; barIndex++)
                {
                    staff.Bars[barIndex].KeySignature = score.MasterBars[barIndex].KeySignature;
                }
            }
        }
    }

    private static void FixNominalKeys(Score score, byte[] fileBytes)
    {
        if (!FileSignatures.IsZip(fileBytes))
        {
            return;
        }

        XElement? root = ReadScoreRoot(fileBytes);
        if (root is null)
        {
            return;
        }

        var concertKeys = ConcertKeysOfBars(root);
        var trackIds = (root.Element("MasterTrack")?.Element("Tracks")?.Value ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var tracksById = root.Element("Tracks")?.Elements("Track").Where(track => track.Attribute("id") != null).ToDictionary(track => track.Attribute("id")!.Value) ?? [];
        for (int index = 0; index < trackIds.Length && index < score.Tracks.Count; index++)
        {
            if (tracksById.TryGetValue(trackIds[index], out var trackElement) && KeyMovedByNominalKey(trackElement))
            {
                GiveConcertKeys(score.Tracks[index], concertKeys);
            }
        }
    }

    /// <summary>The file's score text as XML, or null when the file has no nominal key (the usual case, found without parsing) or cannot be read as XML.</summary>
    private static XElement? ReadScoreRoot(byte[] fileBytes)
    {
        try
        {
            using var zip = new ZipArchive(new MemoryStream(fileBytes), ZipArchiveMode.Read);
            var entry = zip.GetEntry(ScoreEntryName);
            if (entry is null)
            {
                return null;
            }

            using var reader = new StreamReader(entry.Open());
            string text = reader.ReadToEnd();
            return text.Contains(NominalKeyTag, StringComparison.Ordinal) ? XDocument.Parse(text).Root : null;
        }
        catch (Exception problem) when (problem is InvalidDataException or XmlException)
        {
            // alphaTab read the file, so it is a song; only the key repair is skipped.
            return null;
        }
    }

    /// <summary>The key of each master bar the file gives, as the bars carry it: a bar without a key of its own keeps the one before (the song starts in C).</summary>
    private static List<int> ConcertKeysOfBars(XElement root)
    {
        var keys = new List<int>();
        int current = 0;
        foreach (var masterBar in root.Element("MasterBars")?.Elements("MasterBar") ?? [])
        {
            if (int.TryParse(masterBar.Element("Key")?.Element("AccidentalCount")?.Value, out int accidentals))
            {
                current = accidentals;
            }

            keys.Add(current);
        }

        return keys;
    }

    /// <summary>
    /// Whether alphaTab moved this track's keys by a nominal key: it takes the last of the track's PartSounding nominal key and Transpose element (the Transpose one moves keys
    /// by whole octaves, which the writer of this app undoes itself).
    /// </summary>
    private static bool KeyMovedByNominalKey(XElement track)
    {
        bool moved = false;
        foreach (var child in track.Elements())
        {
            if (child.Name.LocalName == "PartSounding" && child.Element("NominalKey") is { } nominalKey)
            {
                moved = Tuning.NoteNames.IndexOf(nominalKey.Value) > 0;
            }
            else if (child.Name.LocalName == "Transpose")
            {
                moved = false;
            }
        }

        return moved;
    }

    private static void GiveConcertKeys(Track track, List<int> concertKeys)
    {
        foreach (var staff in track.Staves)
        {
            for (int barIndex = 0; barIndex < staff.Bars.Count && barIndex < concertKeys.Count; barIndex++)
            {
                staff.Bars[barIndex].KeySignature = (KeySignature)concertKeys[barIndex];
            }
        }
    }
}
