using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// Some numbers in a song's XML say how many strings or staves follow, or which staff or voice a note is in. alphaTab makes that many without asking,
/// so a small made-up file fills the whole memory. A number far above what any song has is refused before alphaTab reads it.
/// </summary>
internal sealed partial class XmlCountLimits
{
    private const int MostStringsOrStaves = 20;

    // Some programs number four voices for each staff.
    private const int MostVoices = 100;

    // No tag with a count, and no count itself, comes near this length.
    private const int LongestKept = 64 * 1024;

    private readonly StringBuilder tag = new();
    private readonly StringBuilder value = new();
    private bool isInTag;

    // The limit of the element whose text is being read; 0 when no count is being read.
    private int valueLimit;

    [GeneratedRegex("\\s(?<name>number|stringCount)\\s*=[^\"']*[\"'](?<value>[^\"']*)")]
    private static partial Regex CountAttribute();

    [GeneratedRegex("<!--.*?-->|<!\\[CDATA\\[|\\]\\]>", RegexOptions.Singleline)]
    private static partial Regex Markup();

    /// <summary>Takes the next sign of the text, with what <see cref="XmlTagDepth"/> says about its place.</summary>
    public void Read(char current, bool isTagSign, bool isEndTag)
    {
        if (isTagSign)
        {
            if (!isInTag)
            {
                tag.Clear();
                valueLimit = 0;
                isInTag = true;
            }

            Keep(tag, current);
            return;
        }

        if (isInTag)
        {
            isInTag = false;
            ReadTag(tag.ToString());
            return;
        }

        if (valueLimit == 0)
        {
            return;
        }

        if (isEndTag)
        {
            CheckValue();
            return;
        }

        Keep(value, current);
    }

    private static void Keep(StringBuilder text, char current)
    {
        if (text.Length < LongestKept)
        {
            text.Append(current);
        }
    }

    private void ReadTag(string text)
    {
        int nameEnd = text.AsSpan().IndexOfAny([' ', '\t', '\r', '\n', '/']);
        string fullName = nameEnd < 0 ? text : text[..nameEnd];
        // alphaTab goes by the name without a prefix.
        string name = fullName[(fullName.LastIndexOf(':') + 1)..];
        CheckAttributes(name, text);
        if (text.EndsWith('/'))
        {
            return;
        }

        valueLimit = name switch
        {
            "staves" or "frame-strings" or "staff" => MostStringsOrStaves,
            "voice" => MostVoices,
            _ => 0,
        };
        value.Clear();
    }

    private static void CheckAttributes(string tagName, string text)
    {
        bool isNumberCounted = tagName is "clef" or "staff-details";
        foreach (Match attribute in CountAttribute().Matches(text))
        {
            if (isNumberCounted || attribute.Groups["name"].Value == "stringCount")
            {
                Check(attribute.Groups["value"].Value, MostStringsOrStaves);
            }
        }
    }

    private void CheckValue()
    {
        string text = Markup().Replace(value.ToString(), "");
        // The "<" of the end tag is the last sign.
        int end = text.LastIndexOf('<');
        Check(end < 0 ? text : text[..end], valueLimit);
        valueLimit = 0;
    }

    private static void Check(string written, int most)
    {
        string number = WebUtility.HtmlDecode(written).Trim();
        if (int.TryParse(number, NumberStyles.Integer, CultureInfo.InvariantCulture, out int count) && count > most)
        {
            throw new InvalidDataException(ReadFailures.Damaged);
        }
    }
}
