using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using AlphaTab.Model;
using static GuitarProWizard.Core.Loading.MusicXmlFile;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// The chord names of a MusicXML song. alphaTab makes a name of the root, the kind and the degrees only: it passes over the bass of a slash chord and
/// writes signs that no part of the app reads. Before alphaTab reads the file, the whole ending of each chord ("m7b5/G") goes into the text of its kind.
/// </summary>
internal static partial class MusicXmlHarmonyFixer
{
    private const string NoChordKind = "none";

    // What the app writes after the root for each kind of MusicXML.
    private static readonly Dictionary<string, string> Endings = new()
    {
        ["major"] = "",
        ["minor"] = "m",
        ["augmented"] = "aug",
        ["diminished"] = "dim",
        ["dominant"] = "7",
        ["major-seventh"] = "maj7",
        ["minor-seventh"] = "m7",
        ["diminished-seventh"] = "dim7",
        ["augmented-seventh"] = "aug7",
        ["half-diminished"] = "m7b5",
        ["major-minor"] = "mMaj7",
        ["major-sixth"] = "6",
        ["minor-sixth"] = "m6",
        ["dominant-ninth"] = "9",
        ["major-ninth"] = "maj9",
        ["minor-ninth"] = "m9",
        ["dominant-11th"] = "11",
        ["major-11th"] = "maj11",
        ["minor-11th"] = "m11",
        ["dominant-13th"] = "13",
        ["major-13th"] = "maj13",
        ["minor-13th"] = "m13",
        ["suspended-second"] = "sus2",
        ["suspended-fourth"] = "sus4",
        ["power"] = "5",
        [NoChordKind] = "N.C.",
    };

    [GeneratedRegex("/[A-G]")]
    private static partial Regex SlashNote();

    [GeneratedRegex("[0-9]+")]
    private static partial Regex Number();

    /// <summary>One chord of a harmony element: its root, its kind, its bass and its degrees. One element may hold several.</summary>
    private sealed class Harmony
    {
        public XElement? Root { get; init; }
        public XElement? Kind { get; set; }
        public XElement? Bass { get; set; }
        public List<XElement> Degrees { get; } = [];
    }

    /// <summary>The file with the chord endings written out, as plain XML; the same bytes for a file without a chord (and for every other format).</summary>
    public static byte[] Fix(byte[] fileBytes)
    {
        var document = MusicXmlFile.TryRead(fileBytes);
        var elements = document is null ? [] : Named(document.Descendants(), "harmony").ToList();
        if (elements.Count == 0)
        {
            return fileBytes;
        }

        elements.SelectMany(ChordsOf).ToList().ForEach(Rewrite);
        using var output = new MemoryStream();
        using (var writer = new StreamWriter(output, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)))
        {
            document!.Save(writer, SaveOptions.DisableFormatting);
        }

        return output.ToArray();
    }

    /// <summary>A guard for the kind texts of a file: the two signs for diminished chords, which no chord tool reads, become words.</summary>
    public static void ReplaceSigns(Score score)
    {
        var staves = score.Tracks.SelectMany(track => track.Staves).Where(staff => staff.Chords is not null);
        foreach (var chord in staves.SelectMany(staff => staff.Chords!.Select(pair => pair.Value)))
        {
            chord.Name = chord.Name?.Replace("\u25CB", "dim").Replace("\u2349", "m7b5") ?? "";
        }
    }

    private static List<Harmony> ChordsOf(XElement element)
    {
        var chords = new List<Harmony>();
        foreach (var child in element.Elements())
        {
            string name = child.Name.LocalName;
            if (name == "root")
            {
                chords.Add(new Harmony { Root = child });
                continue;
            }

            if (chords.Count == 0)
            {
                chords.Add(new Harmony());
            }

            var chord = chords[^1];
            chord.Kind = name == "kind" ? child : chord.Kind;
            chord.Bass = name == "bass" ? child : chord.Bass;
            if (name == "degree")
            {
                chord.Degrees.Add(child);
            }
        }

        return chords;
    }

    private static void Rewrite(Harmony chord)
    {
        if (chord.Kind is not { } kind)
        {
            return;
        }

        string value = kind.Value.Trim();
        string? written = kind.Attribute("text")?.Value;
        string? own = Endings.GetValueOrDefault(value);
        bool isOwnNeeded = string.IsNullOrEmpty(written) || IsOnlyANumberBesideASymbol(kind, written);
        string ending = (isOwnNeeded ? own : written) ?? written ?? "";
        ending = WithDegrees(ending, value, chord.Degrees) + BassOf(chord.Bass, ending);
        chord.Degrees.ForEach(degree => degree.Remove());
        // An empty text makes alphaTab use the kind's value, which is right for a plain major chord only.
        if (ending.Length > 0 || own is not null)
        {
            kind.SetAttributeValue("text", ending);
        }

        RemoveRootLetter(chord.Root, value);
    }

    // With use-symbols the file prints a sign and then the text: "7" alone does not say that the chord is diminished.
    private static bool IsOnlyANumberBesideASymbol(XElement kind, string text) =>
        kind.Attribute("use-symbols")?.Value == "yes" && text.All(char.IsAsciiDigit);

    /// <summary>A chord of kind none, or whose root is printed as nothing, is named by its ending alone.</summary>
    private static void RemoveRootLetter(XElement? root, string kindValue)
    {
        if (root is null || Child(root, "root-step") is not { } step)
        {
            return;
        }

        if (kindValue == NoChordKind || step.Attribute("text")?.Value == "")
        {
            step.Value = "";
            Child(root, "root-alter")?.Remove();
        }
    }

    /// <summary>"/G", or "" without a bass or when the text of the kind has one already.</summary>
    private static string BassOf(XElement? bass, string ending)
    {
        if (bass is null || SlashNote().IsMatch(ending) || Child(bass, "bass-step") is not { } step)
        {
            return "";
        }

        return "/" + step.Value.Trim() + SignOf(Value(bass, "bass-alter"));
    }

    private static string SignOf(double alter) => alter switch
    {
        <= -2 => "bb",
        < 0 => "b",
        >= 2 => "##",
        > 0 => "#",
        _ => "",
    };

    /// <summary>The ending with the words of the degrees: "add9", "(b9)", "b5", "7sus4" and "(no3,no5)". A number the ending has already is not said twice.</summary>
    private static string WithDegrees(string ending, string kindValue, List<XElement> degrees)
    {
        var numbersSaid = Number().Matches(ending).Select(match => match.Value).ToHashSet();
        var leftOut = new List<string>();
        foreach (var degree in degrees.Where(degree => degree.Attribute("print-object")?.Value != "no"))
        {
            string number = Child(degree, "degree-value")?.Value.Trim() ?? "";
            string type = Child(degree, "degree-type")?.Value.Trim() ?? "";
            string sign = SignOf(Value(degree, "degree-alter"));
            if (type == "subtract")
            {
                leftOut.Add("no" + number);
            }
            else if (!numbersSaid.Contains(number))
            {
                ending = WithDegree(ending, kindValue, type, sign, number);
            }
        }

        return leftOut.Count == 0 ? ending : $"{ending}({string.Join(",", leftOut)})";
    }

    private static string WithDegree(string ending, string kindValue, string type, string sign, string number)
    {
        if (type == "alter")
        {
            return ending + sign + number;
        }

        if (sign.Length > 0)
        {
            return $"{ending}({sign}{number})";
        }

        bool isSeventhOfSuspendedChord = number == "7" && kindValue.StartsWith("suspended", StringComparison.Ordinal);
        return isSeventhOfSuspendedChord ? "7" + ending : $"{ending}add{number}";
    }
}
