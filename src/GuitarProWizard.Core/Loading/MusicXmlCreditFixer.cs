using System.Globalization;
using System.Xml.Linq;
using AlphaTab.Model;
using static GuitarProWizard.Core.Loading.MusicXmlFile;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// The head of a MusicXML file. alphaTab puts the composer under Artist and the arranger under Music, joins the pieces of a page text without a space
/// and misses a title that is only a text on page 1. Here the composer is the writer of the music (and the artist, which names and the catalogue use),
/// the arranger stands in the Notice box, and a large text in the middle of page 1 is the title of a song that has none.
/// </summary>
internal static class MusicXmlCreditFixer
{
    private const char NoBreakSpace = '\u00A0';
    private const string ArrangedBy = "Arranged by ";

    public static void Fix(Score score, XDocument document)
    {
        var root = document.Root!;
        var credits = Named(root.Elements(), "credit").Where(IsOnFirstPage).ToList();
        JoinPieces(score, credits);
        if (string.IsNullOrWhiteSpace(score.Title))
        {
            score.Title = TitleText(credits);
        }

        if (string.Equals(score.SubTitle.Trim(), score.Title.Trim(), StringComparison.Ordinal))
        {
            score.SubTitle = "";
        }

        NamePeople(score, root, credits);
    }

    private static bool IsOnFirstPage(XElement credit) => (credit.Attribute("page")?.Value ?? "1") == "1";

    /// <summary>A text that alphaTab took from a page text in pieces gets the spaces between the pieces.</summary>
    private static void JoinPieces(Score score, List<XElement> credits)
    {
        foreach (var credit in credits)
        {
            string glued = Plain(string.Concat(Named(credit.Elements(), "credit-words").Select(words => words.Value)));
            string joined = TextOf(credit);
            score.Title = Plain(score.Title) == glued ? joined : score.Title;
            score.SubTitle = Plain(score.SubTitle) == glued ? joined : score.SubTitle;
            score.Words = Plain(score.Words) == glued ? joined : score.Words;
            score.Copyright = Plain(score.Copyright) == glued ? joined : score.Copyright;
        }
    }

    private static string Plain(string text) => text.Replace(NoBreakSpace, ' ');

    /// <summary>The pieces of one page text, with a space between two where none is there.</summary>
    private static string TextOf(XElement credit)
    {
        string text = "";
        foreach (string piece in Named(credit.Elements(), "credit-words").Select(words => words.Value))
        {
            bool needsSpace = text.Length > 0 && piece.Length > 0 && !char.IsWhiteSpace(text[^1]) && !char.IsWhiteSpace(piece[0]);
            text += needsSpace ? " " + piece : piece;
        }

        return Plain(text).Trim();
    }

    /// <summary>The largest text in the middle of page 1 that does not say what it is; "" when there is none.</summary>
    private static string TitleText(List<XElement> credits) => credits
        .Where(credit => !Named(credit.Elements(), "credit-type").Any() && IsCentred(credit) && MayBeTitle(TextOf(credit)))
        .OrderByDescending(FontSizeOf)
        .Select(TextOf)
        .FirstOrDefault() ?? "";

    private static bool IsCentred(XElement credit)
    {
        var words = Child(credit, "credit-words");
        string place = words?.Attribute("halign")?.Value ?? words?.Attribute("justify")?.Value ?? "";
        return place == "center" && words?.Attribute("valign")?.Value != "bottom";
    }

    /// <summary>Not a page number and not a copyright line.</summary>
    private static bool MayBeTitle(string text) =>
        text.Any(char.IsLetter)
        && !text.StartsWith("page ", StringComparison.OrdinalIgnoreCase)
        && !text.Contains('©', StringComparison.Ordinal)
        && !text.Contains("copyright", StringComparison.OrdinalIgnoreCase)
        && !text.Contains("(c)", StringComparison.OrdinalIgnoreCase);

    private static double FontSizeOf(XElement credit)
    {
        string size = Child(credit, "credit-words")?.Attribute("font-size")?.Value ?? "";
        return double.TryParse(size, CultureInfo.InvariantCulture, out double points) ? points : 0;
    }

    private static void NamePeople(Score score, XElement root, List<XElement> credits)
    {
        var composers = PeopleOf(root, credits, "composer");
        var arrangers = PeopleOf(root, credits, "arranger");
        if (composers.Count == 0 && arrangers.Count == 0)
        {
            return;
        }

        string composer = string.Join(", ", composers);
        score.Music = composer;
        score.Artist = composer;
        if (arrangers.Count > 0)
        {
            AddNotice(score, ArrangerLine(arrangers));
        }
    }

    /// <summary>The people of one kind: those the file names as creators, else the page texts of that kind (which often name the same ones again).</summary>
    private static List<string> PeopleOf(XElement root, List<XElement> credits, string kind)
    {
        var named = Named(root.Elements(), "identification").SelectMany(identification => Named(identification.Elements(), "creator"))
            .Where(creator => creator.Attribute("type")?.Value == kind)
            .Select(creator => Plain(creator.Value).Trim());
        var creators = named.Where(name => name.Length > 0).Distinct().ToList();
        if (creators.Count > 0)
        {
            return creators;
        }

        return credits.Where(credit => Named(credit.Elements(), "credit-type").Any(type => type.Value.Trim() == kind))
            .Select(TextOf).Where(name => name.Length > 0).Distinct().ToList();
    }

    private static string ArrangerLine(List<string> arrangers)
    {
        string names = string.Join(", ", arrangers);
        // A page text often says it already: "Arranged by …" or "arr. …".
        return names.StartsWith("arr", StringComparison.OrdinalIgnoreCase) ? names : ArrangedBy + names;
    }

    private static void AddNotice(Score score, string line) =>
        score.Notices = string.IsNullOrEmpty(score.Notices) ? line : score.Notices + "\n" + line;
}
