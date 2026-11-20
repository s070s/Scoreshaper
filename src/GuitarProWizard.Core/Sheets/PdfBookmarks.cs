using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using static System.FormattableString;

namespace GuitarProWizard.Core.Sheets;

/// <summary>A bookmark: its text and the 0-based number of the page it opens.</summary>
public sealed record PdfBookmark(string Title, int PageIndex);

/// <summary>
/// Adds bookmarks (the outline) to a finished PDF of the sheet writer. The PDF library has no call for bookmarks, so
/// they are added the way the PDF standard allows for any file: the new objects and the changed catalog are appended
/// as an update after the end of the file; the pages themselves stay as they are.
/// </summary>
public static partial class PdfBookmarks
{
    private const string NotUnderstood = "the PDF has a structure the bookmarks cannot be added to.";

    public static byte[] Add(byte[] pdf, IReadOnlyList<PdfBookmark> bookmarks)
    {
        if (bookmarks.Count == 0)
        {
            return pdf;
        }

        string text = Encoding.Latin1.GetString(pdf);
        var file = ReadStructure(text);
        var pages = new List<int>();
        CollectPages(text, file, file.PagesObject, pages);
        if (bookmarks.Any(bookmark => bookmark.PageIndex < 0 || bookmark.PageIndex >= pages.Count))
        {
            throw new InvalidDataException(NotUnderstood);
        }

        int outlineRoot = file.Size;
        int firstItem = outlineRoot + 1;
        // A file that ends without a line break would run its end mark into the first new object.
        byte[] separator = pdf.Length > 0 && pdf[^1] == (byte)'\n' ? [] : [(byte)'\n'];
        int updateStart = pdf.Length + separator.Length;
        var update = new StringBuilder();
        var offsets = new List<(int Number, int Offset)>();
        void AddObject(int number, string body)
        {
            offsets.Add((number, updateStart + update.Length));
            update.Append(Invariant($"{number} 0 obj\n{body}\nendobj\n"));
        }

        AddObject(file.RootObject, ChangedCatalog(file.CatalogText, outlineRoot));
        AddObject(outlineRoot, Invariant($"<</Type /Outlines /First {firstItem} 0 R /Last {firstItem + bookmarks.Count - 1} 0 R /Count {bookmarks.Count}>>"));
        for (int index = 0; index < bookmarks.Count; index++)
        {
            AddObject(firstItem + index, OutlineItem(bookmarks[index], pages[bookmarks[index].PageIndex], outlineRoot, firstItem, index, bookmarks.Count));
        }

        int xrefOffset = updateStart + update.Length;
        update.Append("xref\n");
        foreach (var (number, offset) in offsets.OrderBy(entry => entry.Number))
        {
            update.Append(Invariant($"{number} 1\n{offset:D10} 00000 n \n"));
        }

        int newSize = firstItem + bookmarks.Count;
        update.Append(Invariant($"trailer\n<</Size {newSize} /Root {file.RootObject} 0 R /Prev {file.XrefOffset}{file.KeptTrailerEntries}>>\n"));
        update.Append(Invariant($"startxref\n{xrefOffset}\n%%EOF\n"));
        return [.. pdf, .. separator, .. Encoding.Latin1.GetBytes(update.ToString())];
    }

    private static string OutlineItem(PdfBookmark bookmark, int pageObject, int parent, int firstItem, int index, int count)
    {
        var item = new StringBuilder(Invariant($"<</Title <{HexText(bookmark.Title)}> /Parent {parent} 0 R"));
        if (index > 0)
        {
            item.Append(Invariant($" /Prev {firstItem + index - 1} 0 R"));
        }

        if (index < count - 1)
        {
            item.Append(Invariant($" /Next {firstItem + index + 1} 0 R"));
        }

        return item.Append(Invariant($" /Dest [{pageObject} 0 R /Fit]>>")).ToString();
    }

    /// <summary>A PDF text string: UTF-16 with a byte order mark, written in hex so no letter needs escaping.</summary>
    private static string HexText(string title) => "FEFF" + Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(title));

    private static string ChangedCatalog(string catalog, int outlineRoot)
    {
        string trimmed = catalog.Trim();
        if (!trimmed.EndsWith(">>", StringComparison.Ordinal) || trimmed.Contains("/Outlines", StringComparison.Ordinal))
        {
            throw new InvalidDataException(NotUnderstood);
        }

        string pageMode = trimmed.Contains("/PageMode", StringComparison.Ordinal) ? "" : " /PageMode /UseOutlines";
        return trimmed[..^2] + Invariant($" /Outlines {outlineRoot} 0 R{pageMode}>>");
    }

    /// <summary>What the last cross-reference table and trailer say: where each object is, the catalog and the page tree.</summary>
    private sealed record Structure(
        Dictionary<int, int> ObjectOffsets, int Size, int RootObject, int XrefOffset, string KeptTrailerEntries, string CatalogText, int PagesObject);

    private static Structure ReadStructure(string text)
    {
        var start = StartXrefPattern().Matches(text).LastOrDefault() ?? throw new InvalidDataException(NotUnderstood);
        int xrefOffset = int.Parse(start.Groups[1].Value, CultureInfo.InvariantCulture);
        int trailerStart = text.IndexOf("trailer", xrefOffset, StringComparison.Ordinal);
        if (string.CompareOrdinal(text, xrefOffset, "xref", 0, "xref".Length) != 0 || trailerStart < 0)
        {
            throw new InvalidDataException(NotUnderstood);
        }

        var offsets = ReadObjectOffsets(text[xrefOffset..trailerStart]);
        string trailer = text[trailerStart..start.Index];
        int size = int.Parse(Match(trailer, SizePattern()), CultureInfo.InvariantCulture);
        int root = int.Parse(Match(trailer, RootPattern()), CultureInfo.InvariantCulture);
        string kept = string.Concat(InfoPattern().Matches(trailer).Concat(IdPattern().Matches(trailer)).Select(match => " " + match.Value));
        string catalog = ObjectText(text, offsets, root);
        int pages = int.Parse(Match(catalog, PagesPattern()), CultureInfo.InvariantCulture);
        return new Structure(offsets, size, root, xrefOffset, kept, catalog, pages);
    }

    private static string Match(string text, Regex pattern)
    {
        var found = pattern.Match(text);
        return found.Success ? found.Groups[1].Value : throw new InvalidDataException(NotUnderstood);
    }

    /// <summary>Object number to byte offset, from the lines of a cross-reference table ("0 12" starts a run, then one line per object).</summary>
    private static Dictionary<int, int> ReadObjectOffsets(string table)
    {
        var offsets = new Dictionary<int, int>();
        int number = 0;
        foreach (string line in table.Split('\n').Skip(1).Select(line => line.Trim()))
        {
            var run = RunPattern().Match(line);
            var entry = EntryPattern().Match(line);
            if (run.Success)
            {
                number = int.Parse(run.Groups[1].Value, CultureInfo.InvariantCulture);
            }
            else if (entry.Success)
            {
                if (entry.Groups[2].Value == "n")
                {
                    offsets[number] = int.Parse(entry.Groups[1].Value, CultureInfo.InvariantCulture);
                }

                number++;
            }
        }

        return offsets;
    }

    private static string ObjectText(string text, Dictionary<int, int> offsets, int number)
    {
        if (!offsets.TryGetValue(number, out int offset))
        {
            throw new InvalidDataException(NotUnderstood);
        }

        int bodyStart = text.IndexOf("obj", offset, StringComparison.Ordinal) + "obj".Length;
        int bodyEnd = text.IndexOf("endobj", bodyStart, StringComparison.Ordinal);
        return bodyEnd < 0 ? throw new InvalidDataException(NotUnderstood) : text[bodyStart..bodyEnd];
    }

    /// <summary>The page objects in reading order: a tree node lists its children, a page is a leaf.</summary>
    private static void CollectPages(string text, Structure file, int node, List<int> pages)
    {
        string body = ObjectText(text, file.ObjectOffsets, node);
        if (!PagesNodePattern().IsMatch(body))
        {
            pages.Add(node);
            return;
        }

        string kids = Match(body, KidsPattern());
        foreach (Match kid in ReferencePattern().Matches(kids))
        {
            CollectPages(text, file, int.Parse(kid.Groups[1].Value, CultureInfo.InvariantCulture), pages);
        }
    }

    [GeneratedRegex(@"startxref\s+(\d+)")]
    private static partial Regex StartXrefPattern();

    [GeneratedRegex(@"/Size\s+(\d+)")]
    private static partial Regex SizePattern();

    [GeneratedRegex(@"/Root\s+(\d+)\s+0\s+R")]
    private static partial Regex RootPattern();

    [GeneratedRegex(@"/Info\s+\d+\s+0\s+R")]
    private static partial Regex InfoPattern();

    [GeneratedRegex(@"/ID\s*\[[^\]]*\]")]
    private static partial Regex IdPattern();

    [GeneratedRegex(@"/Pages\s+(\d+)\s+0\s+R")]
    private static partial Regex PagesPattern();

    [GeneratedRegex(@"^(\d+)\s+\d+$")]
    private static partial Regex RunPattern();

    [GeneratedRegex(@"^(\d{10})\s+\d{5}\s+([nf])")]
    private static partial Regex EntryPattern();

    [GeneratedRegex(@"/Type\s*/Pages(?![\w])")]
    private static partial Regex PagesNodePattern();

    [GeneratedRegex(@"/Kids\s*\[([^\]]*)\]")]
    private static partial Regex KidsPattern();

    [GeneratedRegex(@"(\d+)\s+0\s+R")]
    private static partial Regex ReferencePattern();
}
