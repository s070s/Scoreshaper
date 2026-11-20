using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Sheets;

/// <summary>
/// Collects the drawn sheets of one song's parts, in part order, and makes the song's one PDF from them. A part whose
/// sheet could not be made stays in the list without a drawing: it is left out of the PDF and named on its first page.
/// </summary>
public sealed class SongSheetBook
{
    /// <summary>The ending of the song PDF's name: "Song name - sheets.pdf".</summary>
    public const string NameEnding = " - sheets";

    private sealed class BookPart(string partLine)
    {
        public string PartLine { get; } = partLine;
        public int Speed { get; set; }
        public SheetSection? Sheet { get; set; }
    }

    private readonly List<BookPart> parts = [];

    /// <summary>Starts the next part; its sheets (one per practice speed) are added with <see cref="AddSheet"/>.</summary>
    public void StartPart(string partLine) => parts.Add(new BookPart(partLine));

    /// <summary>
    /// Adds a sheet of the part that was started last. A part has one place in the song PDF: the sheet at full speed,
    /// or the first one made when no full-speed sheet is made (practice speeds without 100%).
    /// </summary>
    public void AddSheet(int speed, SheetHeading heading, SheetDrawing drawing)
    {
        var part = parts[^1];
        bool replaces = part.Sheet == null || (speed == PracticeSpeeds.FullSpeed && part.Speed != PracticeSpeeds.FullSpeed);
        if (replaces)
        {
            part.Speed = speed;
            part.Sheet = new SheetSection(drawing, heading);
        }
    }

    /// <summary>Takes the part that was started last out again (it turned out to have no files, so no sheet is missing).</summary>
    public void ForgetLastPart() => parts.RemoveAt(parts.Count - 1);

    /// <summary>
    /// True when the last part started still needs a sheet drawn at this speed for the song PDF: it has none yet, or
    /// this is full speed and the one kept is not (used when the part's own PDF is left alone and only drawn for the book).
    /// </summary>
    public bool Wants(int speed) =>
        parts.Count > 0 && (parts[^1].Sheet == null || (speed == PracticeSpeeds.FullSpeed && parts[^1].Speed != PracticeSpeeds.FullSpeed));

    public bool HasParts => parts.Count > 0;

    public bool HasSheets => parts.Any(part => part.Sheet != null);

    /// <summary>The part lines of the parts whose sheet is not in the song PDF.</summary>
    public IReadOnlyList<string> MissingParts => parts.Where(part => part.Sheet == null).Select(part => part.PartLine).ToList();

    /// <summary>The sentence on the first page that names the parts left out, or "" when no part is.</summary>
    public static string MissingNote(IReadOnlyList<string> missingParts) =>
        missingParts.Count == 0 ? "" : $"Not in this PDF ({(missingParts.Count == 1 ? "its sheet" : "their sheets")} could not be made): " + string.Join("; ", missingParts);

    /// <summary>The song's PDF with the sheets of all parts that have one.</summary>
    public SheetFile Make(SheetSettings sheet, string songTitle)
    {
        var sections = parts.Where(part => part.Sheet != null).Select(part => part.Sheet!).ToList();
        string note = MissingNote(MissingParts);
        if (note.Length > 0)
        {
            sections[0] = sections[0] with { Heading = sections[0].Heading with { Note = note } };
        }

        double scale = SheetWriter.DrawingScale(sheet);
        return TimeLimit.Run(() => SheetPdfWriter.WriteBook(sections, sheet.Paper, scale, songTitle), "The sheet writer did not finish for this song");
    }
}
