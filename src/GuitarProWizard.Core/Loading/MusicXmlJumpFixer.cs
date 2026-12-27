using System.Text.RegularExpressions;
using System.Xml.Linq;
using AlphaTab.Model;
using static GuitarProWizard.Core.Loading.MusicXmlFile;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// D.C., D.S., To Coda and Fine of a MusicXML song. Score programs write them as a sound element inside a direction, of which alphaTab reads only the tempo.
/// The signs are set on the bars from the file, and words that say only what a sign says are taken out before alphaTab reads the file.
/// </summary>
internal static partial class MusicXmlJumpFixer
{
    private const string DaCapo = "dacapo";
    private const string DalSegno = "dalsegno";
    private const string ToCoda = "tocoda";
    private const string Fine = "fine";
    private const string Segno = "segno";
    private const string Coda = "coda";

    private static readonly string[] Kinds = [DaCapo, DalSegno, ToCoda, Fine, Segno, Coda];

    /// <summary>One sign the file states: its bar (from 0), the attribute of the sound element, its value and the words of its direction.</summary>
    private sealed record FileSign(int Bar, string Kind, string Name, string Words);

    private sealed record Jump(Direction Plain, Direction AlCoda, Direction AlDoubleCoda, Direction AlFine);

    private static readonly Jump FromStart = new(
        Direction.JumpDaCapo, Direction.JumpDaCapoAlCoda, Direction.JumpDaCapoAlDoubleCoda, Direction.JumpDaCapoAlFine);

    private static readonly Jump FromSegno = new(
        Direction.JumpDalSegno, Direction.JumpDalSegnoAlCoda, Direction.JumpDalSegnoAlDoubleCoda, Direction.JumpDalSegnoAlFine);

    private static readonly Jump FromSegnoSegno = new(
        Direction.JumpDalSegnoSegno, Direction.JumpDalSegnoSegnoAlCoda, Direction.JumpDalSegnoSegnoAlDoubleCoda, Direction.JumpDalSegnoSegnoAlFine);

    // The words are compared in small letters, without dots and with single spaces.
    private static readonly Dictionary<string, Regex> SignWords = new()
    {
        [DaCapo] = DaCapoWords(),
        [DalSegno] = DalSegnoWords(),
        [ToCoda] = ToCodaWords(),
        [Fine] = FineWords(),
        [Segno] = SegnoWords(),
        [Coda] = CodaWords(),
    };

    [GeneratedRegex("^(d c|dc|da capo)( al (double )?(coda|fine))?$")]
    private static partial Regex DaCapoWords();

    [GeneratedRegex("^(d s( s)?|dss?|dal segno( segno)?)( al (double )?(coda|fine))?$")]
    private static partial Regex DalSegnoWords();

    [GeneratedRegex("^(to|da|al) (double )?coda$")]
    private static partial Regex ToCodaWords();

    [GeneratedRegex("^fine$")]
    private static partial Regex FineWords();

    [GeneratedRegex("^segno( segno)?$")]
    private static partial Regex SegnoWords();

    [GeneratedRegex("^(double )?coda$")]
    private static partial Regex CodaWords();

    [GeneratedRegex("[\\s.]+")]
    private static partial Regex DotsAndBlanks();

    /// <summary>The file without the words that a sign of their bar says already; the same bytes when there are none.</summary>
    public static byte[] RemoveSignWords(byte[] fileBytes)
    {
        var document = TryRead(fileBytes);
        if (document is null)
        {
            return fileBytes;
        }

        var parts = Parts(document);
        var kinds = ReadSigns(parts).ToLookup(sign => sign.Bar, sign => sign.Kind);
        var said = parts
            .SelectMany(measures => measures.SelectMany((measure, bar) => WordsOf(measure).Where(words => SaysOnly(words, kinds[bar]))))
            .ToList();
        if (said.Count == 0)
        {
            return fileBytes;
        }

        foreach (var words in said)
        {
            var type = words.Parent!;
            words.Remove();
            if (!type.HasElements)
            {
                type.Remove();
            }
        }

        return ToBytes(document);
    }

    public static void Fix(Score score, MusicXmlContent content)
    {
        var parts = content.Parts.Select(part => part.Measures).ToList();
        var signs = ReadSigns(parts).Where(sign => sign.Bar < score.MasterBars.Count).ToList();
        var segnos = NamesInOrder(signs, Segno);
        var codas = NamesInOrder(signs, Coda);
        foreach (var bar in signs.GroupBy(sign => sign.Bar))
        {
            var masterBar = score.MasterBars[bar.Key];
            // alphaTab set a plain sign for a sound element that stands straight in the bar, and for a printed coda beside "To Coda".
            foreach (var sign in bar)
            {
                RemovePlain(masterBar, sign.Kind);
            }

            foreach (var sign in bar)
            {
                string measureWords = string.Join(" ", parts.Where(measures => bar.Key < measures.Count).SelectMany(measures => WordsOf(measures[bar.Key])).Select(Plain));
                masterBar.AddDirection(DirectionOf(sign, measureWords, signs, segnos, codas));
            }
        }
    }

    /// <summary>The signs of the first part, and of each further part only those no part before it has.</summary>
    private static List<FileSign> ReadSigns(List<List<XElement>> parts)
    {
        var signs = new List<FileSign>();
        foreach (var measures in parts)
        {
            var known = signs.Select(sign => (sign.Kind, sign.Name)).ToHashSet();
            var own = measures.SelectMany((measure, bar) => measure.Elements().SelectMany(element => SignsOf(element, bar)));
            signs.AddRange(own.Where(sign => !known.Contains((sign.Kind, sign.Name))).ToList());
        }

        return signs;
    }

    private static IEnumerable<FileSign> SignsOf(XElement element, int bar)
    {
        var sound = element.Name.LocalName == "direction" ? Child(element, "sound") : element;
        if (sound is null || sound.Name.LocalName != "sound")
        {
            return [];
        }

        string words = string.Join(" ", Named(element.Elements(), "direction-type").Elements().Where(child => child.Name.LocalName == "words").Select(Plain));
        return Kinds.Where(kind => sound.Attribute(kind) is not null).Select(kind => new FileSign(bar, kind, sound.Attribute(kind)!.Value, words));
    }

    private static IEnumerable<XElement> WordsOf(XElement measure) =>
        Named(measure.Elements(), "direction").SelectMany(direction => Named(direction.Elements(), "direction-type"))
            .SelectMany(type => Named(type.Elements(), "words"));

    private static string Plain(XElement words) => DotsAndBlanks().Replace(words.Value, " ").Trim().ToLowerInvariant();

    private static bool SaysOnly(XElement words, IEnumerable<string> kinds)
    {
        string plain = Plain(words);
        return kinds.Any(kind => SignWords[kind].IsMatch(plain));
    }

    private static List<string> NamesInOrder(List<FileSign> signs, string kind) =>
        signs.Where(sign => sign.Kind == kind).OrderBy(sign => sign.Bar).Select(sign => sign.Name).Distinct().ToList();

    private static void RemovePlain(MasterBar masterBar, string kind)
    {
        Direction plain = kind switch
        {
            DaCapo => Direction.JumpDaCapo,
            DalSegno => Direction.JumpDalSegno,
            ToCoda => Direction.JumpDaCoda,
            Fine => Direction.TargetFine,
            Segno => Direction.TargetSegno,
            _ => Direction.TargetCoda,
        };
        masterBar.Directions?.Delete(plain);
        if (kind == ToCoda)
        {
            masterBar.Directions?.Delete(Direction.TargetCoda);
        }
    }

    private static Direction DirectionOf(FileSign sign, string measureWords, List<FileSign> signs, List<string> segnos, List<string> codas)
    {
        // The second name of a sign is the double sign.
        bool isSecondSegno = segnos.IndexOf(sign.Name) > 0;
        bool isSecondCoda = codas.IndexOf(sign.Name) > 0;
        return sign.Kind switch
        {
            Segno => isSecondSegno ? Direction.TargetSegnoSegno : Direction.TargetSegno,
            Coda => isSecondCoda ? Direction.TargetDoubleCoda : Direction.TargetCoda,
            ToCoda => isSecondCoda ? Direction.JumpDaDoubleCoda : Direction.JumpDaCoda,
            Fine => Direction.TargetFine,
            DaCapo => KindOf(FromStart, sign, measureWords, signs),
            _ => KindOf(isSecondSegno ? FromSegnoSegno : FromSegno, sign, measureWords, signs),
        };
    }

    /// <summary>Where the jump leads: as its words say, or as the other signs of the song let it.</summary>
    private static Direction KindOf(Jump jump, FileSign sign, string measureWords, List<FileSign> signs)
    {
        string words = sign.Words.Contains("al ", StringComparison.Ordinal) ? sign.Words : measureWords;
        if (words.Contains("al double coda", StringComparison.Ordinal))
        {
            return jump.AlDoubleCoda;
        }

        if (words.Contains("al coda", StringComparison.Ordinal))
        {
            return jump.AlCoda;
        }

        if (words.Contains("al fine", StringComparison.Ordinal))
        {
            return jump.AlFine;
        }

        if (signs.Exists(other => other.Kind == ToCoda))
        {
            return jump.AlCoda;
        }

        return signs.Exists(other => other.Kind == Fine) ? jump.AlFine : jump.Plain;
    }
}
