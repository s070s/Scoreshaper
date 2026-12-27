namespace GuitarProWizard.Core.Batch;

/// <summary>The three count chips above the results table.</summary>
public enum ResultChip { All, Failed, Skipped }

/// <summary>The colour of a status pill: green Done, amber Check, red Failed, grey Working or Skipped. None = no pill.</summary>
public enum StatusPillKind { None, Working, Done, Check, Failed, Skipped }

/// <summary>What the filter needs to know about one row of the results table. <paramref name="IsSongSkipped"/>: on a part row, its whole song was left out.</summary>
public sealed record ResultLine(
    string SongName, string PartName, bool IsSongRow, bool IsFailed, bool IsSkipped, bool IsSongSkipped = false, int PartNumber = 0);

/// <summary>The songs counted by each chip: every song, the failed ones, the skipped ones.</summary>
public sealed record ResultChipCounts(int All, int Failed, int Skipped)
{
    public int Of(ResultChip chip) => chip switch
    {
        ResultChip.Failed => Failed,
        ResultChip.Skipped => Skipped,
        _ => All,
    };
}

/// <summary>Which rows of the results table are shown for the chosen chip and the text in the search box, and the pill of each status.</summary>
public static class ResultFilter
{
    /// <summary>Counts songs (not parts), so "Failed 2" is two songs.</summary>
    public static ResultChipCounts Count(IEnumerable<ResultLine> lines)
    {
        int all = 0;
        int failed = 0;
        int skipped = 0;
        foreach (ResultLine line in lines.Where(line => line.IsSongRow))
        {
            all++;
            failed += line.IsFailed ? 1 : 0;
            skipped += line.IsSkipped ? 1 : 0;
        }

        return new ResultChipCounts(all, failed, skipped);
    }

    /// <summary>The counts after some rows were taken out of the table and others put in, without counting the whole table.</summary>
    public static ResultChipCounts CountAfter(ResultChipCounts counts, IEnumerable<ResultLine> removed, IEnumerable<ResultLine> added)
    {
        ResultChipCounts gone = Count(removed);
        ResultChipCounts come = Count(added);
        return new ResultChipCounts(counts.All - gone.All + come.All, counts.Failed - gone.Failed + come.Failed, counts.Skipped - gone.Skipped + come.Skipped);
    }

    /// <summary>A row is shown when it fits the chip and the search; a song row also when one of its parts does.</summary>
    public static bool IsShown(ResultChip chip, string search, ResultLine line, IEnumerable<ResultLine> partsOfSong)
    {
        if (Fits(chip, search, line))
        {
            return true;
        }

        return line.IsSongRow && partsOfSong.Any(part => Fits(chip, search, part));
    }

    /// <summary>A part row needs its song to be open, except while a search is on: then every part that matches shows (the open state is not changed).</summary>
    public static bool ShowsPartRow(bool isSongOpen, string search) => isSongOpen || search.Trim().Length > 0;

    private static bool Fits(ResultChip chip, string search, ResultLine line) => FitsChip(chip, line) && FitsSearch(search, line);

    private static bool FitsChip(ResultChip chip, ResultLine line) => chip switch
    {
        ResultChip.Failed => line.IsFailed,
        // By the song, as the chip counts: a part left out of a song that was made does not bring the song up.
        ResultChip.Skipped => line.IsSongRow ? line.IsSkipped : line.IsSongSkipped,
        _ => true,
    };

    /// <summary>
    /// A part matches by its own text (number, section, files) or its song's name, the typed text as a whole or word by word; case and
    /// accents do not matter.
    /// </summary>
    private static bool FitsSearch(string search, ResultLine line)
    {
        string text = search.Trim();
        return text.Length == 0 || Library.ShownText.Matches(text, line.SongName, line.PartName, line.PartNumber);
    }

    /// <summary>The pill of a status: unchanged songs are grey like Skipped, a stopped song is amber.</summary>
    public static StatusPillKind PillOf(FileStatus status, DoneKind doneKind) => status switch
    {
        FileStatus.Failed => StatusPillKind.Failed,
        FileStatus.Skipped => StatusPillKind.Skipped,
        FileStatus.Processing => StatusPillKind.Working,
        FileStatus.Cancelled => StatusPillKind.Check,
        _ when doneKind is DoneKind.Check or DoneKind.SheetMissing => StatusPillKind.Check,
        _ when doneKind == DoneKind.Unchanged => StatusPillKind.Skipped,
        _ => StatusPillKind.Done,
    };
}
