using System.Globalization;
using System.Net;
using System.Text;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Export;

namespace GuitarProWizard.Core.Library;

/// <summary>
/// Writes catalog.csv (for spreadsheets) and catalog.html (a page that sorts by any column when its heading is clicked)
/// into the run's report folder: one row per song, read from the original files.
/// </summary>
public static class CatalogWriter
{
    public const string CsvFileName = "catalog.csv";
    public const string HtmlFileName = "catalog.html";

    private static readonly string[] Header =
    [
        "File", "Title", "Artist", "Album", "Key", "Key fit", "Tunings", "Tempo (BPM)", "Length", "Length (s)", "Bars", "Tracks",
        "Notes per second", "Techniques", "Level", "Same music as", "Exact copy of", "Status",
    ];

    // A spreadsheet runs a cell that starts with one of these as a formula; an apostrophe in front makes it plain text.
    private static readonly char[] FormulaStarts = ['=', '+', '-', '@', '\t', '\r'];

    private static readonly int LengthColumn = Array.IndexOf(Header, "Length");
    private static readonly int LengthSecondsColumn = Array.IndexOf(Header, "Length (s)");

    public static void Write(string reportFolder, IEnumerable<FileReport> files)
    {
        var rows = files.OrderBy(file => file.RelativePath, StringComparer.OrdinalIgnoreCase).Select(Cells).ToList();
        SafeFile.WriteAllText(Path.Combine(reportFolder, CsvFileName), BuildCsv(rows), new UTF8Encoding(true));
        SafeFile.WriteAllText(Path.Combine(reportFolder, HtmlFileName), BuildHtml(rows), new UTF8Encoding(false));
    }

    private static string[] Cells(FileReport file)
    {
        var facts = file.Facts;
        if (facts == null)
        {
            return [file.RelativePath, "", "", "", "", "", "", "", "", "", "", "", "", "", "", file.SameMusicAs, file.ExactCopyOf, StatusText(file)];
        }

        return
        [
            file.RelativePath, facts.Title, facts.Artist, facts.Album, facts.Key.Text, facts.Key.CoverageText, facts.TuningText,
            facts.TempoText, facts.LengthText, Number((int)Math.Round(facts.LengthSeconds)), Number(facts.Bars), Number(facts.Tracks),
            facts.NotesPerSecond.ToString("0.0", CultureInfo.InvariantCulture), string.Join(", ", facts.Techniques),
            Number(facts.Level), file.SameMusicAs, file.ExactCopyOf, StatusText(file),
        ];
    }

    /// <summary>The status word the window shows; a skipped song says why ("Skipped - tuning filter").</summary>
    private static string StatusText(FileReport file)
    {
        string word = StatusWords.Of(file.Status, file.DoneKind);
        if (file.Status != FileStatus.Skipped)
        {
            return word;
        }

        string cause = SkipCause(file);
        return cause.Length > 0 ? $"{word} - {cause}" : word;
    }

    private static string SkipCause(FileReport file)
    {
        // The cause comes from the reason: with "Keep" a song can be an exact copy and be skipped for another reason.
        string filter = SongFilter.FilterNameOf(file.Reason);
        if (filter.Length > 0)
        {
            return filter;
        }

        if (file.Reason.StartsWith(LibraryChecks.ExactCopyReasonStart, StringComparison.Ordinal))
        {
            return "exact copy";
        }

        return file.Reason.StartsWith(LibraryChecks.SameMusicReasonStart, StringComparison.Ordinal) ? "same music" : "";
    }

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static string BuildCsv(List<string[]> rows)
    {
        var csv = new StringBuilder();
        csv.AppendLine(string.Join(",", Header.Select(Quote)));
        foreach (var row in rows)
        {
            csv.AppendLine(string.Join(",", row.Select(Quote)));
        }

        return csv.ToString();
    }

    private static string Quote(string value)
    {
        string safe = value.Length > 0 && Array.IndexOf(FormulaStarts, value[0]) >= 0 ? "'" + value : value;
        return "\"" + safe.Replace("\"", "\"\"") + "\"";
    }

    private static string BuildHtml(List<string[]> rows)
    {
        var html = new StringBuilder();
        html.AppendLine("<!doctype html><html lang=\"en\"><head><meta charset=\"utf-8\">");
        html.AppendLine($"<title>{Settings.ProductInfo.Name} catalogue</title>");
        html.AppendLine(PageStyle);
        html.AppendLine("</head><body>");
        html.AppendLine(CultureInfo.InvariantCulture, $"<h1>Song catalogue</h1><p>{rows.Count} songs. Click a column heading to sort, or type in the box to find songs.</p>");
        html.AppendLine("<p><input type=\"search\" id=\"search\" placeholder=\"Search songs\" aria-label=\"Search songs\"></p>");
        html.AppendLine("<table><thead><tr>");
        foreach (string heading in Header)
        {
            html.Append("<th>").Append(WebUtility.HtmlEncode(heading)).Append("</th>");
        }

        html.AppendLine("</tr></thead><tbody>");
        foreach (var row in rows)
        {
            html.Append("<tr>");
            for (int column = 0; column < row.Length; column++)
            {
                // Length shows m:ss, which sorts by its seconds; the sort script reads whole numbers from the other cells itself.
                html.Append(column == LengthColumn ? $"<td data-sort=\"{row[LengthSecondsColumn]}\">" : "<td>");
                html.Append(WebUtility.HtmlEncode(row[column])).Append("</td>");
            }

            html.AppendLine("</tr>");
        }

        html.AppendLine("</tbody></table>");
        html.AppendLine(SortScript);
        html.AppendLine("</body></html>");
        return html.ToString();
    }

    private const string PageStyle = """
        <style>
        :root { color-scheme: light dark; --line: #8884; --head: #8882; }
        body { font-family: "Segoe UI", sans-serif; margin: 16px; }
        table { border-collapse: collapse; font-size: 13px; }
        th, td { border: 1px solid var(--line); padding: 4px 8px; text-align: left; vertical-align: top; }
        th { background: var(--head); cursor: pointer; position: sticky; top: 0; }
        th::after { content: " ⇅"; opacity: 0.4; }
        th[aria-sort="ascending"]::after { content: " ▲"; opacity: 1; }
        th[aria-sort="descending"]::after { content: " ▼"; opacity: 1; }
        #search { font-size: 14px; padding: 4px 8px; width: 280px; }
        </style>
        """;

    // Sorts numbers as numbers ("9" before "10") and text without case; a second click reverses the order. The arrow
    // in the heading shows the sorted column. The search box hides the rows that do not contain the typed words.
    private const string SortScript = """
        <script>
        const headings = Array.from(document.querySelectorAll("th"));
        headings.forEach((heading, column) => {
          let ascending = true;
          heading.addEventListener("click", () => {
            headings.forEach(other => other.removeAttribute("aria-sort"));
            heading.setAttribute("aria-sort", ascending ? "ascending" : "descending");
            const body = document.querySelector("tbody");
            const rows = Array.from(body.rows);
            const value = row => row.cells[column].dataset.sort ?? row.cells[column].textContent;
            const asNumber = text => text.trim() === "" ? NaN : Number(text);
            rows.sort((a, b) => {
              const first = asNumber(value(a)), second = asNumber(value(b));
              const order = !isNaN(first) && !isNaN(second) ? first - second : value(a).localeCompare(value(b), undefined, { sensitivity: "base" });
              return ascending ? order : -order;
            });
            ascending = !ascending;
            rows.forEach(row => body.appendChild(row));
          });
        });
        document.getElementById("search").addEventListener("input", event => {
          const words = event.target.value.toLowerCase().split(" ").filter(word => word.length > 0);
          document.querySelectorAll("tbody tr").forEach(row => {
            const text = row.textContent.toLowerCase();
            row.hidden = !words.every(word => text.includes(word));
          });
        });
        </script>
        """;
}
