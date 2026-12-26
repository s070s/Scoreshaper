using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Core.Sheets;

/// <summary>The page range typed in the Windows print dialog, which leaves it to the program to send only those pages.</summary>
public static class PrintPageRange
{
    public const string NotTakenLine = "The printer did not take the pages. Check that it is on and connected, then try again.";

    // Printers report A4 with small rounding differences, so a page this little larger still counts as fitting.
    private const double FittingShare = 1.01;

    /// <summary>
    /// Where the page picture goes on the chosen paper: full size when the page fits, else smaller with the same proportions; centred
    /// both ways, and never larger. A paper size of 0 or less counts as the page size.
    /// </summary>
    public static (double X, double Y, double Width, double Height) PlaceOnPaper(double pageWidth, double pageHeight, double paperWidth, double paperHeight)
    {
        double width = paperWidth > 0 ? paperWidth : pageWidth;
        double height = paperHeight > 0 ? paperHeight : pageHeight;
        bool fits = pageWidth <= width * FittingShare && pageHeight <= height * FittingShare;
        double scale = fits ? 1 : Math.Min(width / pageWidth, height / pageHeight);
        double placedWidth = pageWidth * scale;
        double placedHeight = pageHeight * scale;
        return ((width - placedWidth) / 2, (height - placedHeight) / 2, placedWidth, placedHeight);
    }

    /// <summary>
    /// The job with only the pages from first to last (counted from 1 through the whole job). A range typed the wrong way round is
    /// turned round, and one outside the job gives the nearest pages there are.
    /// </summary>
    public static PrintJob WithPages(this PrintJob job, int first, int last)
    {
        if (job.Pages.Count == 0)
        {
            return job;
        }

        int lowest = Math.Clamp(Math.Min(first, last), 1, job.Pages.Count);
        int highest = Math.Clamp(Math.Max(first, last), 1, job.Pages.Count);
        return job with { Pages = [.. job.Pages.Skip(lowest - 1).Take(highest - lowest + 1)] };
    }
}
