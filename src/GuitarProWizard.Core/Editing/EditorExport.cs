using System.Globalization;
using AlphaTab.Model;
using GuitarProWizard.Core.Audio;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Help;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Sheets;

namespace GuitarProWizard.Core.Editing;

/// <summary>The file types of the Export window (File menu).</summary>
public enum ExportFormat
{
    GuitarPro,
    Midi,
    Pdf,
    Png,
}

/// <summary>Which bars a PDF or PNG export prints (a Guitar Pro or MIDI file is always the whole song).</summary>
public enum ExportRange
{
    AllBars,
    BarRange,
    Selection,
}

/// <summary>What the Export window asks for. A null part is All tracks. The bars are 1-based, first to last, and only count for <see cref="ExportRange.BarRange"/>.</summary>
public sealed record ExportRequest(ExportFormat Format, string Folder, string SongName, IReadOnlyList<SongPart?> Parts, ExportRange Range = ExportRange.AllBars,
    int FirstBar = 1, int LastBar = 1, bool OnePdfWithAllParts = false, int PictureResolution = EditorExport.DefaultResolution);

/// <summary>What an export did: the plain sentence of why nothing was exported (then no file is left), or the files written; <see cref="Warning"/> is the rounding sentence of a Guitar Pro save.</summary>
public sealed record ExportResult(string Problem, IReadOnlyList<string> Files, string Warning = "", bool WasStopped = false);

/// <summary>
/// The Export window's work (File menu): Guitar Pro, MIDI, PDF or PNG files of the parts the musician ticked, in the folder they chose. The files are named
/// "Song - Part" (a PDF or MIDI or Guitar Pro file) or "Song - Part - 1" (a PNG per page); a name that is taken gets a number ("Song - Part 2") so an existing file
/// is never replaced. A PDF and PNG are the song as the Editor prints it (<see cref="SongParts.PrintedSheet"/>: parts, bars per line, bar numbers, track names,
/// concert pitch). Every sheet is made before the first file is written, and a file that fails to write takes the files of the same export with it.
/// </summary>
public static class EditorExport
{
    /// <summary>The picture resolutions of a PNG export, in dots per inch.</summary>
    public static readonly IReadOnlyList<int> PictureResolutions = [72, 150, 300];

    public const int DefaultResolution = 150;

    public const string DemoLine = "The Demo does not export songs. The full version exports Guitar Pro, MIDI, PDF and PNG files.";

    private const string NameSeparator = " - ";
    private const string UnnamedSong = "Untitled";
    private const string NothingExported = "Nothing was exported.";
    private const string PngEnding = ".png";

    /// <summary>Said when a file made in this folder is a song of the next run.</summary>
    public const string SongsFolderSentence = "This is your songs folder: Process reads these files as songs too.";

    /// <summary>
    /// <see cref="SongsFolderSentence"/> when a run would read a file with this ending in <paramref name="folder"/> as a song: the ending
    /// is one of the ticked file types and the folder lies in the songs folder, not in the save folder. Else "".
    /// </summary>
    public static string SongsFolderLine(string ending, string folder, (string SongsFolder, string SaveFolder) folders, InputSettings input)
    {
        string songsFolder = FolderPaths.Clean(folders.SongsFolder);
        bool isRead = input.FileTypes.Contains(ending, StringComparer.OrdinalIgnoreCase);
        if (!isRead || songsFolder.Length == 0 || string.IsNullOrWhiteSpace(folder) || folder.Contains('\0'))
        {
            return "";
        }

        bool isInSongs = input.IncludeSubfolders
            ? SourceScanner.IsSameOrInside(folder, songsFolder)
            : SourceScanner.NormalizeFolder(folder).Equals(SourceScanner.NormalizeFolder(songsFolder), StringComparison.OrdinalIgnoreCase);
        bool isInSaveFolder = SourceScanner.IsSameOrInside(folder, FolderPaths.Clean(folders.SaveFolder));
        return isInSongs && !isInSaveFolder ? SongsFolderSentence : "";
    }

    /// <summary>The line of the Export window: only its Guitar Pro and MIDI files can be read as songs.</summary>
    public static string SongsFolderLine(ExportFormat format, string folder, (string SongsFolder, string SaveFolder) folders, InputSettings input) => format switch
    {
        ExportFormat.GuitarPro => SongsFolderLine(GuitarProWriter.Extension, folder, folders, input),
        ExportFormat.Midi => SongsFolderLine(MidiWriter.Extension, folder, folders, input),
        _ => "",
    };

    /// <summary>
    /// Makes the files. <paramref name="selection"/> is the Editor's selection (only used by <see cref="ExportRange.Selection"/>);
    /// <paramref name="check"/> is the open song's list of unsure notes (null when it has none). <paramref name="show"/> is told what is made
    /// next; after <paramref name="cancel"/> no file is left (<see cref="ExportResult.WasStopped"/>). <paramref name="writeSong"/> makes the
    /// Guitar Pro bytes of the whole song, once for all parts; a test counts the calls.
    /// </summary>
    public static ExportResult Run(Score score, IReadOnlyList<SelectedItem> selection, ExportRequest request, SheetSettings sheet, SongSaver saver, AudioCheck? check = null,
        Action<string>? show = null, Func<Score, byte[]>? writeSong = null, CancellationToken cancel = default)
    {
        // A folder pasted with Copy as path has quotation marks around it.
        request = request with { Folder = FolderPaths.Clean(request.Folder) };
        string problem = CheckRequest(score, selection, request, saver.IsDemo, out var bars);
        if (problem.Length > 0)
        {
            return Failed(problem);
        }

        if (request.Format is ExportFormat.GuitarPro or ExportFormat.Midi)
        {
            return WriteSongFiles(score, request, saver, check, show, writeSong ?? GuitarProWriter.ToBytes, cancel);
        }

        List<(string Path, byte[] Bytes)> files;
        var notices = new HashSet<string>();
        try
        {
            byte[] songBytes = EmptySpaceFile.Write(score, () => (writeSong ?? GuitarProWriter.ToBytes)(score));
            files = request.Format == ExportFormat.Pdf
                ? MakePdfFiles(score, request, sheet, bars, notices, songBytes, show, cancel)
                : MakePngFiles(score, request, sheet, bars, notices, songBytes, show, cancel);
        }
        catch (OperationCanceledException)
        {
            return Stopped();
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            return Failed($"{ErrorText.Describe(error, "The sheet could not be made", ErrorText.TryAgainOrSupport)} {NothingExported}");
        }

        string tooLong = PathProblem(files.Select(file => file.Path));
        if (tooLong.Length > 0)
        {
            return Failed(tooLong);
        }

        string what = request.Format == ExportFormat.Pdf ? "PDF" : "PNG picture";
        var result = WriteAll(files, request.Folder, what, cancel);
        return result.Problem.Length > 0 || result.WasStopped ? result : result with { Warning = string.Join(" ", notices.Where(notice => notice.Length > 0)) };
    }

    /// <summary>"" when other programs can open every one of the paths, else why nothing is exported: asked before the first file is written.</summary>
    public static string PathProblem(IEnumerable<string> paths) =>
        paths.Any(DragMidi.IsTooLong) ? $"{SongSaver.PathTooLongMessage} {NothingExported}" : "";

    /// <summary>The line of the progress window: "Making page 12 of 60".</summary>
    public static string ProgressLine(string what, int number, int total) => $"Making {what} {number} of {total}";

    /// <summary>"Exported Song - All tracks.pdf." or "Exported 3 files."</summary>
    public static string DoneLine(IReadOnlyList<string> files) =>
        files.Count == 1 ? $"Exported {Path.GetFileName(files[0])}." : $"Exported {files.Count} files.";

    /// <summary>" - bars 5-8" for the name of a file that holds only some bars; "" for all bars.</summary>
    public static string BarsPart((int First, int Last)? bars)
    {
        if (bars is not { } chosen)
        {
            return "";
        }

        return chosen.First == chosen.Last
            ? string.Create(CultureInfo.InvariantCulture, $"{NameSeparator}bar {chosen.First}")
            : string.Create(CultureInfo.InvariantCulture, $"{NameSeparator}bars {chosen.First}-{chosen.Last}");
    }

    /// <summary>The name of a song's file without ending: "Song - Part" (any letter a file name cannot hold becomes _).</summary>
    public static string BaseName(string songName, string partName) =>
        Clean(string.IsNullOrWhiteSpace(songName) ? UnnamedSong : songName.Trim()) + NameSeparator + Clean(partName);

    /// <summary>
    /// The name to give a set of files: <paramref name="baseName"/> as it is, or with " (2)", " (3)" ... after it while any file of the set exists. A set of
    /// <paramref name="pageCount"/> pages is "Name - 1.ending", "Name - 2.ending" ...; a pageCount of 0 is the one file "Name.ending".
    /// </summary>
    public static string FreeName(string folder, string baseName, string ending, int pageCount, IEnumerable<string>? takenPaths = null)
    {
        // Files this export has made but not written yet count as there.
        var taken = new HashSet<string>(takenPaths ?? [], StringComparer.OrdinalIgnoreCase);
        for (int number = 1; ; number++)
        {
            string name = number == 1 ? baseName : $"{baseName} ({number})";
            var paths = Enumerable.Range(1, Math.Max(pageCount, 1)).Select(page => Path.Combine(folder, FileName(name, ending, pageCount == 0 ? 0 : page)));
            if (!paths.Any(path => taken.Contains(path) || Exists(path)))
            {
                return name;
            }
        }
    }

    /// <summary>Writes the files one after the other; the first one that fails removes the ones this export already wrote, so no partial export is left.</summary>
    public static ExportResult WriteAll(IReadOnlyList<(string Path, byte[] Bytes)> files, string folder, string what, CancellationToken cancel = default)
    {
        var written = new List<string>();
        foreach (var (path, bytes) in files)
        {
            if (cancel.IsCancellationRequested)
            {
                RemoveAll(written);
                return Stopped();
            }

            try
            {
                SafeFile.WriteAllBytes(path, bytes);
                written.Add(path);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                RemoveAll(written);
                return Failed($"{ErrorText.Describe(error, $"The {what} could not be written to {folder}", ErrorText.TryAgainOrChooseFolder)} {NothingExported}");
            }
        }

        return new ExportResult("", written);
    }

    private static string CheckRequest(Score score, IReadOnlyList<SelectedItem> selection, ExportRequest request, bool isDemo, out (int First, int Last)? bars)
    {
        bars = null;
        if (isDemo)
        {
            return DemoLine;
        }

        if (!Directory.Exists(request.Folder))
        {
            return "The folder is not there. Choose a folder that exists.";
        }

        if (request.Parts.Count == 0)
        {
            return "Tick at least one part to export.";
        }

        bool isSheet = request.Format is ExportFormat.Pdf or ExportFormat.Png;
        return isSheet ? CheckBars(score, selection, request.Range, request.FirstBar, request.LastBar, out bars) : "";
    }

    /// <summary>"" when the bars of a printed sheet are fine (<paramref name="bars"/> is then the 1-based span, or null for all bars), else the sentence that says why not.</summary>
    public static string CheckBars(Score score, IReadOnlyList<SelectedItem> selection, ExportRange range, int firstBar, int lastBar, out (int First, int Last)? bars)
    {
        bars = null;
        if (range == ExportRange.AllBars)
        {
            return "";
        }

        if (range == ExportRange.Selection)
        {
            if (selection.Count == 0)
            {
                return "Select notes or bars first, or choose all bars.";
            }

            bars = (selection.Min(item => item.Position.Bar) + 1, selection.Max(item => item.Position.Bar) + 1);
            return "";
        }

        bool fits = firstBar >= 1 && firstBar <= lastBar && lastBar <= score.MasterBars.Count;
        bars = (firstBar, lastBar);
        return fits ? "" : $"Choose bars from 1 to {score.MasterBars.Count}, with the first bar before the last.";
    }

    private static List<(string Path, byte[] Bytes)> MakePdfFiles(Score score, ExportRequest request, SheetSettings sheet, (int First, int Last)? bars,
        HashSet<string> notices, byte[] songBytes, Action<string>? show, CancellationToken cancel)
    {
        var files = new List<(string Path, byte[] Bytes)>();
        int partNumber = 0;
        SheetFile Printed(SongPart? part)
        {
            show?.Invoke(ProgressLine("part", ++partNumber, request.Parts.Count));
            cancel.ThrowIfCancellationRequested();
            return SongParts.PrintedSheet(score, part, sheet, bars, songBytes, request.SongName);
        }

        if (request.OnePdfWithAllParts)
        {
            var book = new SongSheetBook();
            foreach (var part in request.Parts)
            {
                var printed = Printed(part);
                var heading = SongParts.PrintedHeading(score, part, request.SongName);
                book.StartPart(heading.PartLine);
                book.AddSheet(PracticeSpeeds.FullSpeed, heading, printed.Drawing!);
            }

            string bookName = FreeName(request.Folder, Clean(request.SongName.Length > 0 ? request.SongName : UnnamedSong) + SongSheetBook.NameEnding + BarsPart(bars), SheetWriter.Extension, 0);
            var made = book.Make(sheet, SongParts.TitleOr(score, request.SongName));
            notices.Add(made.LetterNotice);
            files.Add((Path.Combine(request.Folder, bookName + SheetWriter.Extension), made.Bytes));
            return files;
        }

        foreach (var part in request.Parts)
        {
            string baseName = BaseName(request.SongName, part?.Name ?? SongParts.AllTracksName) + BarsPart(bars);
            string name = FreeName(request.Folder, baseName, SheetWriter.Extension, 0, files.Select(file => file.Path));
            var printed = Printed(part);
            notices.Add(printed.LetterNotice);
            files.Add((Path.Combine(request.Folder, name + SheetWriter.Extension), printed.Bytes));
        }

        return files;
    }

    private static List<(string Path, byte[] Bytes)> MakePngFiles(Score score, ExportRequest request, SheetSettings sheet, (int First, int Last)? bars,
        HashSet<string> notices, byte[] songBytes, Action<string>? show, CancellationToken cancel)
    {
        // Every sheet first: only then is the number of all pages known.
        var sheets = new List<(SheetHeading Heading, SheetFile Printed)>();
        foreach (var part in request.Parts)
        {
            cancel.ThrowIfCancellationRequested();
            var printed = SongParts.PrintedSheet(score, part, sheet, bars, songBytes, request.SongName);
            notices.Add(printed.LetterNotice);
            sheets.Add((SongParts.PrintedHeading(score, part, request.SongName), printed));
        }

        var files = new List<(string Path, byte[] Bytes)>();
        double scale = SheetWriter.DrawingScale(sheet);
        int total = sheets.Sum(entry => entry.Printed.PageCount);
        foreach (var (heading, printed) in sheets)
        {
            string baseName = BaseName(request.SongName, heading.PartLine) + BarsPart(bars);
            string name = FreeName(request.Folder, baseName, PngEnding, printed.PageCount, files.Select(file => file.Path));
            for (int page = 1; page <= printed.PageCount; page++)
            {
                show?.Invoke(ProgressLine("page", files.Count + 1, total));
                cancel.ThrowIfCancellationRequested();
                byte[] drawn = SheetPdfWriter.PreviewPage(printed.Drawing!, heading, sheet.Paper, scale, page - 1, request.PictureResolution);
                byte[] picture = PngResolution.Mark(drawn, request.PictureResolution);
                files.Add((Path.Combine(request.Folder, FileName(name, PngEnding, page)), picture));
            }
        }

        return files;
    }

    /// <summary>One Guitar Pro or MIDI file per ticked part, each written and checked by the song saver; a failure removes the files of this export.</summary>
    private static ExportResult WriteSongFiles(Score score, ExportRequest request, SongSaver saver, AudioCheck? check, Action<string>? show,
        Func<Score, byte[]> writeSong, CancellationToken cancel)
    {
        // Made at the first part that needs it, and only once; a part's file holds rests where the song has empty space.
        var filledBytes = new Lazy<byte[]>(() => EmptySpaceFile.Write(score, () => writeSong(score)));
        string ending = request.Format == ExportFormat.Midi ? MidiWriter.Extension : GuitarProWriter.Extension;
        var written = new List<string>();
        var warnings = new List<string>();
        foreach (var part in request.Parts)
        {
            show?.Invoke(ProgressLine("file", written.Count + 1, request.Parts.Count));
            if (cancel.IsCancellationRequested)
            {
                RemoveAll(written);
                return Stopped();
            }

            string name = FreeName(request.Folder, BaseName(request.SongName, part?.Name ?? SongParts.AllTracksName), ending, 0);
            string path = Path.Combine(request.Folder, name + ending);
            string problem = SaveOne(score, part, path, saver, check, filledBytes, out string warning);
            if (problem.Length > 0)
            {
                RemoveAll(written);
                return Failed($"{problem} {NothingExported}");
            }

            written.Add(path);
            if (warning.Length > 0 && !warnings.Contains(warning))
            {
                warnings.Add(warning);
            }
        }

        return new ExportResult("", written, string.Join(" ", warnings));
    }

    private static string SaveOne(Score score, SongPart? part, string path, SongSaver saver, AudioCheck? check, Lazy<byte[]> filledBytes,
        out string warning)
    {
        try
        {
            var file = part is null ? score : PartScore(score, part, filledBytes.Value);
            var carried = part is null ? check : CheckOfPart(score, part, file, check);
            return saver.Save(file, path, new SaveOptions(AudioCheck: carried), out warning);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            warning = "";
            return ErrorText.Describe(error, "The part could not be made", ErrorText.TryAgainOrSupport);
        }
    }

    // The part's file has only its tracks, in the song's order, so the marks take the new track numbers.
    private static AudioCheck? CheckOfPart(Score score, SongPart part, Score file, AudioCheck? check)
    {
        var tracks = SongParts.IndexesOf(score, part).Order().ToList();
        return UncheckedNotes.Carried(file, check, mark => tracks.Contains(mark.Track) ? mark with { Track = tracks.IndexOf(mark.Track) } : null);
    }

    /// <summary>A copy of the song with only the tracks of the part (the open song never changes); what is kept beside the song comes along.</summary>
    private static Score PartScore(Score score, SongPart part, byte[] filledSongBytes)
    {
        var copy = ScoreReader.Load(filledSongBytes);
        EditorExtras.CopyAll(score, copy);
        // Before the tracks are taken out: a fermata holds as long as it does with the whole band.
        Export.FermataHold.KeepLengths(copy);
        var keep = SongParts.IndexesOf(score, part).ToHashSet();
        foreach (int index in Enumerable.Range(0, copy.Tracks.Count).Reverse().Where(index => !keep.Contains(index)))
        {
            new DeleteTrackCommand(index).Apply(copy);
        }

        return copy;
    }

    private static string FileName(string name, string ending, int page) => page == 0 ? name + ending : $"{name}{NameSeparator}{page}{ending}";

    private static bool Exists(string path) => File.Exists(path) || Directory.Exists(path);

    private static string Clean(string name)
    {
        char[] invalidLetters = Path.GetInvalidFileNameChars();
        return string.Concat(name.Select(letter => invalidLetters.Contains(letter) ? '_' : letter));
    }

    private static ExportResult Failed(string problem) => new(problem, []);

    private static ExportResult Stopped() => new("", [], WasStopped: true);

    private static void RemoveAll(IEnumerable<string> paths)
    {
        foreach (string path in paths)
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // The sentence of the first problem is the one to tell.
            }
        }
    }
}
