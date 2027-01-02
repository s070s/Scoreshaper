using System.Xml;
using System.Xml.Linq;
using AlphaTab.Model;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// The song keeps its concert key in every bar and a written-pitch track only shows it moved (<see cref="Editing.WrittenKeySignature"/>). A Guitar Pro file holds the concert key
/// too (the files this app writes, since they have its mark), but alphaTab's reader moves the keys by each track's own shift, so the bars get the keys of the file back.
/// MusicXML files state written keys and are repaired from their own XML (<see cref="MusicXmlConcertKeys"/>).
/// </summary>
public static class ConcertKeyFixer
{
    // Files the app saved before it had its mark hold the key that alphaTab moved.
    private const string AlphaTabComment = "Written by alphaTab";

    /// <summary><paramref name="scoreText"/> is the score.gpif of a Guitar Pro 6 to 8 file and <paramref name="musicXml"/> the XML of a MusicXML file, each null for any other file.</summary>
    public static void Fix(Score score, byte[] bytes, string? scoreText, XDocument? musicXml)
    {
        if (musicXml is not null)
        {
            // Not FixMovedKeys: the key of the first part may be the written key of a clarinet.
            var shiftsOfBars = MusicXmlConcertKeys.Fix(score, musicXml);
            MoveChordNamesToSound(score, shiftsOfBars);
            return;
        }

        // A score text means Guitar Pro 6 to 8, which holds the written pitch once for the track.
        if (scoreText is not null)
        {
            GiveLaterStavesTheShift(score);
        }

        if (scoreText is null || !FileSignatures.IsZip(bytes))
        {
            // Guitar Pro 6 and older: the first track's keys are moved as the others are.
            MoveFirstTrackKeysBack(score);
            FixMovedKeys(score);
            return;
        }

        if (!Export.GuitarProWriter.HasAppMark(scoreText) && scoreText.Contains(AlphaTabComment, StringComparison.Ordinal))
        {
            GiveFirstTrackKeys(score);
            return;
        }

        GiveFileKeys(score, scoreText);
    }

    /// <summary>The file names the chords of a transposing part as its player reads them; the song keeps the sounding names, as it does with the notes.</summary>
    /// <param name="shiftsOfBars">The bars of the staves whose instrument changes inside the song (see <see cref="MusicXmlConcertKeys.Fix"/>).</param>
    private static void MoveChordNamesToSound(Score score, Dictionary<Bar, int> shiftsOfBars)
    {
        var bars = score.Tracks.SelectMany(track => track.Staves).Where(staff => !staff.IsPercussion).SelectMany(staff => staff.Bars)
            .Where(bar => !shiftsOfBars.ContainsKey(bar));
        Editing.WrittenKeySignature.MoveChordNames(bars, bar => (int)bar.Staff.DisplayTranspositionPitch, bar => bar.KeySignature);
        foreach (var (bar, semitones) in shiftsOfBars.Where(entry => entry.Value % MusicLimits.SemitonesPerOctave != 0))
        {
            MoveChordNamesOfBar(bar, semitones);
        }
    }

    /// <summary>The same name in two bars is one chord of the staff, so each beat gets the chord that has its own new name.</summary>
    private static void MoveChordNamesOfBar(Bar bar, int semitones)
    {
        bool? useFlats = KeySpelling.FlatsOfSignature((int)bar.KeySignature);
        foreach (var beat in bar.Voices.SelectMany(voice => voice.Beats).Where(beat => !string.IsNullOrEmpty(beat.Chord?.Name)))
        {
            string sounding = ChordNames.Transpose(beat.Chord!.Name, semitones, useFlats);
            beat.ChordId = Editing.ChordNaming.IdFor(beat, sounding, []);
        }
    }

    /// <summary>alphaTab's reader gives the written pitch of a track only to the staves it has made by then, which is the first one.</summary>
    private static void GiveLaterStavesTheShift(Score score)
    {
        foreach (var track in score.Tracks.Where(track => !track.IsPercussion))
        {
            foreach (var staff in track.Staves.Skip(1))
            {
                staff.DisplayTranspositionPitch = track.Staves[0].DisplayTranspositionPitch;
            }
        }
    }

    /// <summary>alphaTab's reader moves the first track's keys by its own shift too, and those are the song's keys in the app.</summary>
    private static void MoveFirstTrackKeysBack(Score score)
    {
        var staff = score.Tracks[0].Staves[0];
        int shift = (int)staff.DisplayTranspositionPitch % MusicLimits.SemitonesPerOctave;
        if (staff.IsPercussion || shift == 0)
        {
            return;
        }

        foreach (var bar in staff.Bars)
        {
            bar.KeySignature = Editing.WrittenKeySignature.Moved(bar.KeySignature, shift);
        }
    }

    /// <summary>An old file of the app: the first track's key is the best there is, so every pitched track gets it.</summary>
    private static void GiveFirstTrackKeys(Score score)
    {
        var keys = score.MasterBars.Select(masterBar => (int)masterBar.KeySignature).ToList();
        foreach (var staff in score.Tracks.SelectMany(track => track.Staves).Where(staff => !staff.IsPercussion))
        {
            GiveKeys(staff, keys);
        }
    }

    private static void GiveFileKeys(Score score, string scoreText)
    {
        XElement? root = ReadScoreRoot(scoreText);
        if (root is null)
        {
            FixMovedKeys(score);
            return;
        }

        var keys = ConcertKeysOfBars(root);
        foreach (var staff in score.Tracks.SelectMany(track => track.Staves))
        {
            GiveKeys(staff, keys);
        }
    }

    private static void GiveKeys(Staff staff, List<int> keys)
    {
        for (int barIndex = 0; barIndex < staff.Bars.Count && barIndex < keys.Count; barIndex++)
        {
            staff.Bars[barIndex].KeySignature = (KeySignature)keys[barIndex];
        }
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

    /// <summary>The score text as XML, or null when it cannot be read as XML.</summary>
    private static XElement? ReadScoreRoot(string scoreText)
    {
        try
        {
            return XDocument.Parse(scoreText).Root;
        }
        catch (XmlException)
        {
            // alphaTab read the file, so it is a song; only the key repair is simpler then.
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
}
