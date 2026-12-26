using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// The text of a MusicXML file as alphaTab can read it. alphaTab's XML reader takes every file for UTF-8 (or UTF-16 with its byte mark) and turns a
/// hexadecimal code such as &amp;#xE9; into an empty sign. Such a file is written as UTF-8 with the letters themselves before anything reads it.
/// </summary>
internal static partial class MusicXmlTextFixer
{
    // Room for the first line of a file, which names its alphabet.
    private const int LongestDeclaration = 200;

    [GeneratedRegex("&#(?:x(?<hex>[0-9a-fA-F]+)|(?<digits>[0-9]+));")]
    private static partial Regex NumericCode();

    [GeneratedRegex("(?<before>^<\\?xml[^>]*?\\bencoding\\s*=\\s*[\"'])(?<name>[^\"']*)")]
    private static partial Regex DeclaredName();

    /// <summary>The same bytes for a file that needs nothing of this, and for every file that is no MusicXML.</summary>
    public static byte[] Fix(byte[] fileBytes)
    {
        try
        {
            bool isZip = FileSignatures.IsZip(fileBytes);
            if (isZip ? !FileSignatures.IsMusicXml(fileBytes) : !StartsLikeXml(fileBytes))
            {
                return fileBytes;
            }

            byte[] written = isZip ? FixEntries(fileBytes) : FixText(fileBytes);
            // Checked on the result: a file in a Windows alphabet or with a broken code may only now be readable as XML.
            return written != fileBytes && FileSignatures.IsMusicXml(written) ? written : fileBytes;
        }
        catch (InvalidDataException)
        {
            // A damaged file is left to alphaTab, which says what is wrong with it.
            return fileBytes;
        }
    }

    // An XML text starts with < or with a byte mark.
    private static bool StartsLikeXml(byte[] bytes) => bytes.Length > 0 && bytes[0] is (byte)'<' or 0xEF or 0xFF or 0xFE;

    /// <summary>The compressed file packed again with its song texts fixed; stored without compression, which alphaTab reads for every file.</summary>
    private static byte[] FixEntries(byte[] fileBytes)
    {
        using var input = new ZipArchive(new MemoryStream(fileBytes), ZipArchiveMode.Read);
        var scoreNames = FileSignatures.ScoreEntries(input).Select(entry => entry.FullName).ToHashSet(StringComparer.Ordinal);
        using var output = new MemoryStream();
        bool isChanged = false;
        using (var packed = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var entry in input.Entries)
            {
                byte[] content = ContentOf(entry);
                byte[] written = scoreNames.Contains(entry.FullName) ? FixText(content) : content;
                isChanged |= written != content;
                using var to = packed.CreateEntry(entry.FullName, CompressionLevel.NoCompression).Open();
                to.Write(written);
            }
        }

        return isChanged ? output.ToArray() : fileBytes;
    }

    private static byte[] ContentOf(ZipArchiveEntry entry)
    {
        using var from = entry.Open();
        using var content = new MemoryStream();
        from.CopyTo(content);
        return content.ToArray();
    }

    private static byte[] FixText(byte[] bytes)
    {
        var otherEncoding = OtherEncodingOf(bytes);
        // A byte mark wins over the encoding given here.
        using var reader = new StreamReader(new MemoryStream(bytes), otherEncoding ?? Encoding.UTF8);
        string text = reader.ReadToEnd();
        if (otherEncoding is null && !NumericCode().IsMatch(text))
        {
            return bytes;
        }

        text = NumericCode().Replace(text, LetterOf);
        text = DeclaredName().Replace(text, "${before}UTF-8", 1);
        return Encoding.UTF8.GetBytes(text);
    }

    /// <summary>The alphabet the first line names, when it is not UTF-8 and the file has no byte mark; else null.</summary>
    private static Encoding? OtherEncodingOf(byte[] bytes)
    {
        // With a byte mark in front, the pattern does not match.
        string start = Encoding.Latin1.GetString(bytes, 0, Math.Min(bytes.Length, LongestDeclaration));
        var declaration = DeclaredName().Match(start);
        string name = declaration.Groups["name"].Value;
        if (!declaration.Success || name.Equals("utf-8", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        // A name of UTF-16 or UTF-32 in a text of single bytes is a wrong one.
        bool isWrongName = name.StartsWith("utf", StringComparison.OrdinalIgnoreCase);
        return isWrongName ? Encoding.UTF8 : OldTextCodePage.Named(name) ?? Encoding.UTF8;
    }

    /// <summary>The letter of a numeric code; the signs of XML itself keep a code, by name, and a number that is no letter gives nothing.</summary>
    private static string LetterOf(Match code)
    {
        var hex = code.Groups["hex"];
        string digits = hex.Success ? hex.Value : code.Groups["digits"].Value;
        var style = hex.Success ? NumberStyles.AllowHexSpecifier : NumberStyles.None;
        if (!int.TryParse(digits, style, CultureInfo.InvariantCulture, out int number) || !IsXmlLetter(number))
        {
            return "";
        }

        string letter = char.ConvertFromUtf32(number);
        return letter switch
        {
            "<" => "&lt;",
            ">" => "&gt;",
            "&" => "&amp;",
            "\"" => "&quot;",
            "'" => "&apos;",
            _ => letter,
        };
    }

    private static bool IsXmlLetter(int number) =>
        number is 0x9 or 0xA or 0xD or (>= 0x20 and <= 0xD7FF) or (>= 0xE000 and <= 0xFFFD) or (>= 0x10000 and <= 0x10FFFF);
}
