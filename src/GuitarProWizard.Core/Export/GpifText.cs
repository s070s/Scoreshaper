using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace GuitarProWizard.Core.Export;

/// <summary>
/// Makes the score.gpif that alphaTab wrote well-formed XML. It writes drum names, drum types and tempo words as they are, keeps letters XML cannot
/// hold, and ends a CDATA block too early at a text that holds its end mark. Only the file is changed, never the song in memory.
/// </summary>
internal static partial class GpifText
{
    internal const string EntryName = "Content/score.gpif";
    private const string CdataStart = "<![CDATA[";
    private const string CdataEnd = "]]>";

    // Bytes that are no letter at all (half of an emoji) are dropped, not replaced.
    private static readonly Encoding Utf8DroppingBrokenBytes =
        Encoding.GetEncoding("utf-8", EncoderFallback.ReplacementFallback, new DecoderReplacementFallback(""));

    /// <summary>
    /// The Guitar Pro file with a readable score.gpif, on which <paramref name="finish"/> then writes what alphaTab's writer cannot; the same bytes when
    /// nothing had to change.
    /// </summary>
    public static byte[] MakeReadable(byte[] file, Func<string, string> finish)
    {
        using var stream = new MemoryStream();
        stream.Write(file);
        bool isChanged;
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            isChanged = archive.GetEntry(EntryName) is { } entry && Rewrite(entry, finish);
        }

        return isChanged ? stream.ToArray() : file;
    }

    private static bool Rewrite(ZipArchiveEntry entry, Func<string, string> finish)
    {
        using var content = entry.Open();
        using var copy = new MemoryStream();
        content.CopyTo(copy);
        byte[] before = copy.ToArray();
        byte[] after = Encoding.UTF8.GetBytes(finish(Readable(Utf8DroppingBrokenBytes.GetString(before))));
        if (after.AsSpan().SequenceEqual(before))
        {
            return false;
        }

        content.SetLength(0);
        content.Write(after);
        return true;
    }

    private static string Readable(string xml)
    {
        string text = XmlLetters.Clean(xml);
        text = CdataBlock().Replace(text, block => WithoutEarlyEnd(block));
        text = InstrumentSet().Replace(text, set => NameOrType().Replace(set.Value, Escaped));
        return Automation().Replace(text, automation => AutomationWords().Replace(automation.Value, Escaped));
    }

    // Not two CDATA blocks: alphaTab's reader keeps only the last one.
    private static string WithoutEarlyEnd(Match block)
    {
        string inside = block.Groups["inside"].Value;
        return inside.Contains(CdataEnd, StringComparison.Ordinal) ? Escape(inside) : block.Value;
    }

    private static string Escaped(Match element)
    {
        string inside = element.Groups["inside"].Value;
        bool isCdata = inside.StartsWith(CdataStart, StringComparison.Ordinal);
        return isCdata ? element.Value : element.Groups["open"].Value + Escape(inside) + element.Groups["close"].Value;
    }

    private static string Escape(string text) =>
        text.Replace("&", "&amp;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal).Replace(">", "&gt;", StringComparison.Ordinal);

    [GeneratedRegex(@"<!\[CDATA\[(?<inside>.*?)\]\]>(?=\s*</)", RegexOptions.Singleline)]
    private static partial Regex CdataBlock();

    [GeneratedRegex("<InstrumentSet>.*?</InstrumentSet>", RegexOptions.Singleline)]
    private static partial Regex InstrumentSet();

    [GeneratedRegex("(?<open><(?<tag>Name|Type)>)(?<inside>.*?)(?<close></\\k<tag>>)", RegexOptions.Singleline)]
    private static partial Regex NameOrType();

    [GeneratedRegex("<Automation>.*?</Automation>", RegexOptions.Singleline)]
    private static partial Regex Automation();

    [GeneratedRegex("(?<open><Text>)(?<inside>.*?)(?<close></Text>)", RegexOptions.Singleline)]
    private static partial Regex AutomationWords();
}
