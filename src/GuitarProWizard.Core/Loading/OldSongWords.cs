using System.Text;
using AlphaTab.Model;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// A .gp4 or .gp5 file keeps the words of the song as one text with the number of their track. Without a track alphaTab throws them away,
/// so they are read from the head of the file and kept in the song's Notice.
/// </summary>
internal static class OldSongWords
{
    public const string Heading = "Words of the song:";

    public const string Warning = "The words of this song belong to no track, so they do not stand under the notes. You find them in Song " +
        "information, under Notice. You can copy them into the Lyrics window of the singer's track.";

    private const int FirstVersionWithWords = 4;
    private const int VersionRoom = 30;
    private const int MostNoticeLines = 1000;
    private const int Verses = 5;

    /// <summary>The words that belong to no track, each text that starts later with its bar; "" for every other file.</summary>
    public static string Of(byte[] fileBytes, int pcCodePage)
    {
        int version = FileSignatures.OldGuitarProVersion(fileBytes);
        if (version is < FirstVersionWithWords or > 5)
        {
            return "";
        }

        try
        {
            return Read(new OldGuitarProCursor(fileBytes), version, pcCodePage);
        }
        catch (InvalidDataException)
        {
            return "";
        }
    }

    /// <summary>Puts the words at the end of the Notice, under their own heading.</summary>
    public static void AddToNotices(Score score, byte[] fileBytes, int pcCodePage) => AddToNotices(score, Of(fileBytes, pcCodePage));

    /// <summary>The same for words that are read already; "" adds nothing.</summary>
    public static void AddToNotices(Score score, string words)
    {
        if (words.Length == 0)
        {
            return;
        }

        string before = string.IsNullOrEmpty(score.Notices) ? "" : $"{score.Notices}\n\n";
        score.Notices = $"{before}{Heading}\n{words}";
    }

    /// <summary>Takes the words out of the Notice again, for a run that leaves the lyrics out.</summary>
    public static void TakeOutOfNotices(Score score)
    {
        string[] lines = (score.Notices ?? "").ReplaceLineEndings("\n").Split('\n');
        // Only the heading the app wrote: alone on its line, and the last one.
        int heading = Array.LastIndexOf(lines, Heading);
        if (heading < 0)
        {
            return;
        }

        // The empty line in front of the heading is the app's too.
        int kept = heading > 0 && lines[heading - 1].Length == 0 ? heading - 1 : heading;
        score.Notices = string.Join("\n", lines[..kept]);
    }

    private static string Read(OldGuitarProCursor cursor, int version, int pcCodePage)
    {
        SkipToTheWords(cursor, version);
        // The track counted from 1; 0 is no track.
        if (cursor.Int32() != 0)
        {
            return "";
        }

        var verses = new List<(int FirstBar, byte[] Text)>();
        for (int verse = 0; verse < Verses; verse++)
        {
            verses.Add((cursor.Int32(), cursor.SizedText()));
        }

        var texts = Decode([.. verses.Select(verse => verse.Text)], pcCodePage);
        var parts = verses.Zip(texts, (verse, text) => PartOf(verse.FirstBar, text)).Where(part => part.Length > 0);
        return string.Join("\n", parts);
    }

    /// <summary>The version, the texts of the song and the notice lines stand in front of the words.</summary>
    private static void SkipToTheWords(OldGuitarProCursor cursor, int version)
    {
        cursor.SkipName(VersionRoom);
        // Version 5 has the writer of the music as its own text.
        int textCount = version >= 5 ? 9 : 8;
        for (int text = 0; text < textCount; text++)
        {
            cursor.SkipText();
        }

        int noticeLines = cursor.Count(MostNoticeLines);
        for (int line = 0; line < noticeLines; line++)
        {
            cursor.SkipText();
        }

        // The triplet feel of version 4.
        cursor.Skip(version < 5 ? 1 : 0);
    }

    /// <summary>UTF-8 first, else the code page of the PC, and Western when that would mix two alphabets inside words.</summary>
    internal static List<string> Decode(List<byte[]> texts, int pcCodePage)
    {
        var read = texts.ConvertAll(bytes => OldTextCodePage.Decode(bytes, pcCodePage));
        if (OldTextCodePage.SuitsTheTexts(read))
        {
            return read;
        }

        return texts.ConvertAll(bytes => OldTextCodePage.Decode(bytes, OldTextCodePage.Western));
    }

    internal static string PartOf(int firstBar, string text)
    {
        string plain = text.ReplaceLineEndings("\n").Trim();
        if (plain.Length == 0)
        {
            return "";
        }

        return firstBar > 1 ? $"From bar {firstBar}:\n{plain}" : plain;
    }
}
