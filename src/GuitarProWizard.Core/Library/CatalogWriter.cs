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
        "File", "Title", "Artist", "Album", "Key", "Key fit", "Tunings", "Tempo (BPM)", "Length", "Bars", "Tracks",
        "Notes per second", "Techniques", "Level", "Same music as", "Exact copy of", "Status",
    ];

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
            return [file.RelativePath, "", "", "", "", "", "", "", "", "", "", "", "", "", file.SameMusicAs, file.ExactCopyOf, file.Status.ToString()];
        }

        return
        [
            file.RelativePath, facts.Title, facts.Artist, facts.Album, facts.Key.Text, facts.Key.CoverageText, facts.TuningText,
            facts.TempoText, facts.LengthText, Number(facts.Bars), Number(facts.Tracks),
            facts.NotesPerSecond.ToString("0.0", CultureInfo.InvariantCulture), string.Join(", ", facts.Techniques),
            Number(facts.Level), file.SameMusicAs, file.ExactCopyOf, file.Status.ToString(),
        ];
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

    private static string Quote(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";

    private static string BuildHtml(List<string[]> rows)
    {
        var html = new StringBuilder();
        html.AppendLine("<!doctype html><html lang=\"en\"><head><meta charset=\"utf-8\">");
        html.AppendLine($"<title>{Settings.ProductInfo.Name} catalog</title>");
        html.AppendLine(PageStyle);
        html.AppendLine("</head><body>");
        html.AppendLine(CultureInfo.InvariantCulture, $"<h1>Song catalog</h1><p>{rows.Count} songs. Click a column heading to sort.</p>");
        html.AppendLine("<table><thead><tr>");
        foreach (string heading in Header)
        {
            html.Append("<th>").Append(WebUtility.HtmlEncode(heading)).Append("</th>");
        }

        html.AppendLine("</tr></thead><tbody>");
        foreach (var row in rows)
        {
            html.Append("<tr>");
            foreach (string cell in row)
            {
                html.Append("<td>").Append(WebUtility.HtmlEncode(cell)).Append("</td>");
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
        </style>
        """;

    // Sorts numbers as numbers ("9" before "10") and text without case; a second click reverses the order.
    private const string SortScript = """
        <script>
        document.querySelectorAll("th").forEach((heading, column) => {
          let ascending = true;
          heading.addEventListener("click", () => {
            const body = document.querySelector("tbody");
            const rows = Array.from(body.rows);
            const value = row => row.cells[column].textContent;
            rows.sort((a, b) => {
              const first = parseFloat(value(a)), second = parseFloat(value(b));
              const order = !isNaN(first) && !isNaN(second) ? first - second : value(a).localeCompare(value(b), undefined, { sensitivity: "base" });
              return ascending ? order : -order;
            });
            ascending = !ascending;
            rows.forEach(row => body.appendChild(row));
          });
        });
        </script>
        """;
}
