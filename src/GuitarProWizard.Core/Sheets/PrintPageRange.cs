using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Core.Sheets;

/// <summary>The page range typed in the Windows print dialog, which leaves it to the program to send only those pages.</summary>
public static class PrintPageRange
{
    public const string NotTakenLine = "The printer did not take the pages. Check that it is on and connected, then try again.";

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
