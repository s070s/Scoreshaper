using System.Globalization;
using System.Net;
using System.Text;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Export;

namespace GuitarProWizard.Core.Library;

/// <summary>
/// Writes catalog.csv (for spreadsheets) and catalog.html (a page that sorts by any column when its heading is pressed)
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
    private static readonly int KeyFitColumn = Array.IndexOf(Header, "Key fit");
    private static readonly int TempoColumn = Array.IndexOf(Header, "Tempo (BPM)");

    /// <param name="isStoppedByUser">The run was stopped with Stop run: the page then says when songs are missing from it.</param>
    public static void Write(string reportFolder, IEnumerable<FileReport> files, bool isStoppedByUser = false)
    {
        var reports = files.ToList();
        var rows = reports.OrderBy(file => file.RelativePath, ShownText.Order).Select(Cells).ToList();
        string stoppedSentence = isStoppedByUser ? StoppedSentence(reports) : "";
        SafeFile.WriteAllText(Path.Combine(reportFolder, CsvFileName), BuildCsv(rows), new UTF8Encoding(true));
        SafeFile.WriteAllText(Path.Combine(reportFolder, HtmlFileName), BuildHtml(rows, stoppedSentence), new UTF8Encoding(false));
    }

    /// <summary>"The catalogue holds 262 of 1,162 songs, because you stopped the run."; "" when the stop left no song out.</summary>
    public static string StoppedSentence(IReadOnlyCollection<FileReport> files)
    {
        int leftOut = files.Count(file => file.Status == FileStatus.Cancelled && file.Facts == null);
        if (leftOut == 0)
        {
            return "";
        }

        string held = (files.Count - leftOut).ToString("N0", CultureInfo.InvariantCulture);
        string all = files.Count.ToString("N0", CultureInfo.InvariantCulture);
        return $"The catalogue holds {held} of {all} songs, because you stopped the run.";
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
        // A filter names itself ("tuning filter"); every other reason has the words of the results card.
        string filter = SongFilter.FilterNameOf(file.Reason);
        return filter.Length > 0 ? filter : SkipKinds.CatalogueWords(SkipKinds.Of(file));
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

    /// <summary>A cell of a CSV file, for both writers of one.</summary>
    internal static string Quote(string value)
    {
        string safe = value.Length > 0 && Array.IndexOf(FormulaStarts, value[0]) >= 0 ? "'" + value : value;
        return "\"" + safe.Replace("\"", "\"\"") + "\"";
    }

    /// <summary>The text of a cell without the apostrophe <see cref="Quote"/> put in front of a formula sign.</summary>
    internal static string Unquote(string cell)
    {
        bool isGuarded = cell.Length > 1 && cell[0] == '\'' && Array.IndexOf(FormulaStarts, cell[1]) >= 0;
        return isGuarded ? cell[1..] : cell;
    }

    private static string BuildHtml(List<string[]> rows, string stoppedSentence)
    {
        var html = new StringBuilder();
        html.AppendLine("<!doctype html><html lang=\"en\"><head><meta charset=\"utf-8\">");
        html.AppendLine($"<title>{Settings.ProductInfo.Name} catalogue</title>");
        html.AppendLine(PageStyle);
        html.AppendLine("</head><body>");
        // The count is a status line of its own, so a screen reader says how many songs a search leaves.
        html.AppendLine(CultureInfo.InvariantCulture, $"<h1>Song catalogue</h1><p><span id=\"count\" role=\"status\">{SongCount(rows.Count)}</span>. Press or click a column heading to sort, or type in the box to find songs.</p>");
        if (stoppedSentence.Length > 0)
        {
            html.AppendLine(CultureInfo.InvariantCulture, $"<p><strong>{WebUtility.HtmlEncode(stoppedSentence)}</strong></p>");
        }

        html.AppendLine("<p><input type=\"search\" id=\"search\" placeholder=\"Search songs\" aria-label=\"Search songs\"></p>");
        html.AppendLine("<table aria-label=\"Song catalogue\"><thead><tr>");
        foreach (string heading in Header)
        {
            // A button, so the keyboard reaches the heading and Enter and Space sort.
            html.Append("<th scope=\"col\"><button type=\"button\">").Append(WebUtility.HtmlEncode(heading)).Append("</button></th>");
        }

        html.AppendLine("</tr></thead><tbody>");
        foreach (var row in rows)
        {
            html.Append("<tr>");
            // The file name heads its row, so a screen reader says which song a cell belongs to.
            html.Append("<th scope=\"row\">").Append(WebUtility.HtmlEncode(row[0])).Append("</th>");
            for (int column = 1; column < row.Length; column++)
            {
                string sortValue = SortValue(row, column);
                html.Append(sortValue.Length > 0 ? $"<td data-sort=\"{WebUtility.HtmlEncode(sortValue)}\">" : "<td>");
                html.Append(WebUtility.HtmlEncode(row[column])).Append("</td>");
            }

            html.AppendLine("</tr>");
        }

        html.AppendLine("</tbody></table>");
        html.AppendLine(SortScript);
        html.AppendLine("</body></html>");
        return html.ToString();
    }

    /// <summary>
    /// The value a cell sorts by when its text is no plain number: the seconds of m:ss, the percent of the key fit, the main tempo of
    /// "120 (100-140)"; "" for every other cell, which the sort script reads itself.
    /// </summary>
    private static string SortValue(string[] row, int column)
    {
        if (column == LengthColumn)
        {
            return row[LengthSecondsColumn];
        }

        if (column == KeyFitColumn)
        {
            return row[column].TrimEnd('%');
        }

        return column == TempoColumn ? row[column].Split(' ')[0] : "";
    }

    /// <summary>The words for the number of songs; the search puts them behind "12 of".</summary>
    private static string SongCount(int count) => count == 1 ? "1 song" : $"{Number(count)} songs";

    private const string PageStyle = """
        <style>
        :root { color-scheme: light dark; --line: #8884; --head: #8882; }
        body { font-family: "Segoe UI", sans-serif; margin: 16px; }
        table { border-collapse: collapse; font-size: 13px; }
        th, td { border: 1px solid var(--line); padding: 4px 8px; text-align: left; vertical-align: top; }
        thead th { background: var(--head); cursor: pointer; position: sticky; top: 0; }
        thead th::after { content: " ⇅"; opacity: 0.4; }
        thead th[aria-sort="ascending"]::after { content: " ▲"; opacity: 1; }
        thead th[aria-sort="descending"]::after { content: " ▼"; opacity: 1; }
        thead button { font: inherit; color: inherit; background: none; border: 0; padding: 0; cursor: pointer; }
        tbody th { font-weight: normal; }
        #search { font-size: 14px; padding: 4px 8px; width: 280px; }
        </style>
        """;

    // Sorts numbers as numbers ("9" before "10") and text without case; a second click reverses the order. The arrow
    // in the heading shows the sorted column. The search box hides the rows that do not contain the typed words.
    private const string SortScript = """
        <script>
        const headings = Array.from(document.querySelectorAll("thead th"));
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
              const order = !isNaN(first) && !isNaN(second) ? first - second : value(a).localeCompare(value(b), undefined, { sensitivity: "base", numeric: true });
              return ascending ? order : -order;
            });
            ascending = !ascending;
            rows.forEach(row => body.appendChild(row));
          });
        });
        const count = document.getElementById("count");
        const allSongs = count.textContent;
        // Without accents and with one Greek sigma, so "cafe" finds "Café" and a half-typed word finds its longer one.
        const plain = text => text.normalize("NFD").replace(/[\u0300-\u036f]/g, "").toLowerCase().replace(/ς/g, "σ");
        document.getElementById("search").addEventListener("input", event => {
          const words = plain(event.target.value).split(" ").filter(word => word.length > 0);
          let shown = 0;
          document.querySelectorAll("tbody tr").forEach(row => {
            const text = plain(row.textContent);
            row.hidden = !words.every(word => text.includes(word));
            shown += row.hidden ? 0 : 1;
          });
          const found = shown === 0 ? "No song fits." : `${shown} of ${allSongs}`;
          count.textContent = words.length === 0 ? allSongs : found;
        });
        </script>
        """;
}
