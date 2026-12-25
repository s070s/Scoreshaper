using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Help;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Sheets;
using GuitarProWizard.Core.Splitting;
using GuitarProWizard.Core.Tracks;
using GuitarProWizard.Core.Validation;

namespace GuitarProWizard.Core.Batch;

/// <summary>
/// One set of files for a part: the part at one practice speed (100 = as written), or the speed-up file that plays the
/// part once at each speed. Paths holds one file per output format (.gp, .mid, .pdf).
/// </summary>
public sealed record OutputVariant(int Speed, bool IsSpeedUp, IReadOnlyList<string> Paths)
{
    public const string SpeedUpLabel = "speed-up";

    /// <summary>True when the part has files at other speeds too: the full-speed file is then named "(100%)", so it sorts with its siblings.</summary>
    public bool HasOtherSpeeds { get; init; }

    /// <summary>Added to file names: " (70%)" for a practice speed, " (speed-up)", "" at full speed (" (100%)" next to other speeds).</summary>
    public string NameSuffix => IsSpeedUp ? $" ({SpeedUpLabel})" : Speed == PracticeSpeeds.FullSpeed && !HasOtherSpeeds ? "" : $" ({Speed}%)";
}

/// <summary>Pipeline steps 8–10 for one part: build, After-split track operations, validate, write safely.</summary>
public sealed class PartWriter(WizardSettings settings, ISet<string> usedPaths, IReadOnlySet<string>? ownedPaths = null,
    NoteWritten? noteWritten = null, Func<string, bool>? isUsersFile = null)
{
    /// <summary>Reason on a part whose files were already there (If file exists = Skip).</summary>
    public const string ExistsReason = "The files already exist.";
    /// <summary>Ending of an output entry that was not written because the file exists (If file exists = Skip).</summary>
    private const string SkippedOutputEnding = " (exists, skipped)";
    private const string NoStringTrack = "The song has no track with strings (guitar, bass), so it has no text tab.";
    /// <summary>Ending of a file still being written; Clean output folder removes leftovers.</summary>
    public const string TemporarySuffix = ".partial";

    /// <summary>Each track's family as decided on the whole song, for the printed sheet (null after track changes).</summary>
    private IReadOnlyList<InstrumentFamily>? sheetFamilies;

    /// <summary>The song's own number (1-based) of each bar of the part, for the sheet's line numbers.</summary>
    private IReadOnlyList<int>? sheetSongBars;

    /// <summary>True when the part is also written at full speed, which is the sheet the song's PDF keeps.</summary>
    private bool fullSpeedSheetComes;

    /// <summary>The part's bars as the report has them, for the list of written files ("" for the song's PDF).</summary>
    private string partBars = "";

    /// <param name="trackFamilies">The family of each of the group's tracks, decided on the whole song.</param>
    /// <param name="songBook">Where the part's drawn sheet is also collected for the song's one PDF, or null when there is none.</param>
    /// <param name="songBars">The song's own bar number (1-based) of each bar of the part; the sheet numbers its lines by it.</param>
    public void Write(BarPool pool, TrackGroup group, PartPlan part, IReadOnlyList<OutputVariant> variants, PartReport report, SheetHeading heading,
        IReadOnlyList<InstrumentFamily>? trackFamilies = null, SongSheetBook? songBook = null, IReadOnlyList<int>? songBars = null)
    {
        sheetFamilies = trackFamilies;
        sheetSongBars = songBars;
        partBars = ReportWriter.BarsText(report.OriginalBars);
        fullSpeedSheetComes = variants.Any(variant => !variant.IsSpeedUp && variant.Speed == PracticeSpeeds.FullSpeed);
        var built = ScoreBuilder.Build(pool, part.Bars, group.TrackIndexes, settings.Keep, settings.Split.WriteOutRepeats);
        report.Warnings.AddRange(built.Warnings);
        var score = built.Score;
        var expected = new ExpectedContent(part.Bars.Count, group.TrackIndexes.Count, pool.CountNotes(part.Bars, group.TrackIndexes) + built.NotesWrittenOut);
        bool hasAfterSplit = settings.Tracks.Operations.Any(operation => operation.When == OperationTiming.AfterSplit);
        if (hasAfterSplit)
        {
            report.Warnings.AddRange(TrackOperationRunner.Apply(score, settings.Tracks.Operations, OperationTiming.AfterSplit));
            report.Tracks = string.Join(", ", score.Tracks.Select(track => track.Name));
            // Track operations change the tracks and notes on purpose; the plan is now the changed score.
            expected = new ExpectedContent(part.Bars.Count, score.Tracks.Count, ScoreFacts.CountNotes(score));
            // The tracks may no longer be the group's tracks, so the sheet decides the families on the part.
            sheetFamilies = null;
        }

        if (settings.Run.ValidateOutputs)
        {
            string problem = OutputValidator.CheckBuiltScore(score, expected);
            if (problem.Length > 0)
            {
                Fail(report, problem);
                return;
            }
        }

        bool anyWritten = false;
        foreach (var variant in variants)
        {
            // The speed-up file already has its own speed in every round.
            var variantScore = variant.IsSpeedUp ? BuildSpeedUp(score, report) : score;
            int speed = variant.IsSpeedUp ? PracticeSpeeds.FullSpeed : variant.Speed;
            var outcome = (Problem: "", Wrote: false);
            var variantHeading = speed == PracticeSpeeds.FullSpeed ? heading : heading with { DetailsLine = JoinDetails(heading.DetailsLine, $"{speed}% speed") };
            TempoScaler.WithSpeed(variantScore, speed, () => outcome = WriteFiles(variantScore, variant.Paths, report, variantHeading, songBook, speed));
            if (outcome.Problem.Length > 0)
            {
                Fail(report, outcome.Problem);
                return;
            }

            anyWritten |= outcome.Wrote;
        }

        report.Status = anyWritten ? FileStatus.Success : FileStatus.Skipped;
        if (!anyWritten)
        {
            report.Reason = ExistsReason;
        }
    }

    /// <summary>
    /// The part once per practice speed, slowest first. The part is saved once and reloaded as the source of its own
    /// bars, so only the small part (never the whole song) is copied.
    /// </summary>
    private Score BuildSpeedUp(Score part, PartReport report)
    {
        var speeds = PracticeSpeeds.Read(settings.Practice.Speeds);
        var partPool = new BarPool(ScoreSource.SnapshotOf(part));
        int barCount = part.MasterBars.Count;
        var bars = Enumerable.Range(0, speeds.Count).SelectMany(_ => Enumerable.Range(0, barCount)).ToList();
        var tracks = Enumerable.Range(0, part.Tracks.Count).ToList();
        var built = ScoreBuilder.Build(partPool, bars, tracks, settings.Keep, settings.Split.WriteOutRepeats);
        // Only the rounds can bring up a new warning, for example a pickup bar that now comes again.
        report.Warnings.AddRange(built.Warnings.Except(report.Warnings).ToList());
        TempoScaler.ApplyRounds(built.Score, barCount, speeds);
        return built.Score;
    }

    /// <summary>Writes one file per path; Problem is "" or the reason the part failed.</summary>
    private (string Problem, bool Wrote) WriteFiles(Score score, IReadOnlyList<string> plannedPaths, PartReport report, SheetHeading heading,
        SongSheetBook? songBook, int speed)
    {
        byte[]? guitarProBytes = null;
        // The .gp file as read back by its check; the sheet uses it instead of reading the part once more.
        Score? readPart = null;
        bool wrote = false;
        var outputExpected = new ExpectedContent(score.MasterBars.Count, score.Tracks.Count, ScoreFacts.CountNotes(score));
        var finalPaths = FileNamer.ResolveConflicts(plannedPaths, settings.Output.IfFileExists, usedPaths, ownedPaths, isUsersFile);
        for (int index = 0; index < plannedPaths.Count; index++)
        {
            string plannedPath = plannedPaths[index];
            string? finalPath = finalPaths[index];
            // Both spellings are planned: with "Add a number" the file without the number stays in use.
            report.PlannedFiles.Add(plannedPath);
            report.PlannedFiles.Add(finalPath ?? plannedPath);
            string extension = Path.GetExtension(plannedPath);
            bool isSheet = extension.Equals(SheetWriter.Extension, StringComparison.OrdinalIgnoreCase);
            if (finalPath == null)
            {
                report.Outputs.Add(SkippedOutputText(plannedPath));
                report.ExistingFiles.Add(plannedPath);
                bool bookWantsIt = songBook?.Wants(speed) == true && (speed == PracticeSpeeds.FullSpeed || !fullSpeedSheetComes);
                if (isSheet && bookWantsIt)
                {
                    // The part's own sheet is left alone, but the song's PDF still needs it.
                    guitarProBytes ??= GuitarProWriter.ToBytes(score);
                    WriteSheet(null, guitarProBytes, heading, report, readPart, songBook, speed);
                    readPart = null;
                }

                continue;
            }

            // A file that exists here is either written over by Overwrite or one this song made earlier (watch folder).
            bool existedBefore = File.Exists(finalPath) && ownedPaths?.Contains(finalPath) == true;
            if (isSheet)
            {
                // The sheet is made from exactly the bytes of the part's Guitar Pro file at this speed.
                guitarProBytes ??= GuitarProWriter.ToBytes(score);
                bool sheetWritten = WriteSheet(finalPath, guitarProBytes, heading, report, readPart, songBook, speed);
                report.ReplacedFiles |= sheetWritten && existedBefore;
                wrote |= sheetWritten;
                readPart = null;
                continue;
            }

            if (IsConvertedFormat(extension))
            {
                string convertProblem = WriteConverted(finalPath, extension, score, report);
                if (convertProblem.Length > 0)
                {
                    return (convertProblem, wrote);
                }

                report.Outputs.Add(finalPath);
                report.ReplacedFiles |= existedBefore;
                wrote = true;
                continue;
            }

            bool isMidi = extension.Equals(MidiWriter.Extension, StringComparison.OrdinalIgnoreCase);
            byte[] bytes = isMidi ? MidiWriter.ToBytes(score) : guitarProBytes ??= GuitarProWriter.ToBytes(score);
            string problem = WriteValidated(finalPath, bytes,
                written => isMidi ? OutputValidator.CheckMidi(written) : OutputValidator.CheckGuitarPro(written, outputExpected, out readPart));
            if (problem.Length > 0)
            {
                return (problem, wrote);
            }

            report.Outputs.Add(finalPath);
            report.ReplacedFiles |= existedBefore;
            wrote = true;
        }

        return ("", wrote);
    }

    private static bool IsConvertedFormat(string extension) =>
        extension.Equals(MusicXmlWriter.Extension, StringComparison.OrdinalIgnoreCase) || extension.Equals(TextTabWriter.Extension, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Writes the MusicXML file (what it cannot hold goes into the part's warnings) or the text tab file (every string track) of the part; "" or the reason the part failed.
    /// </summary>
    private string WriteConverted(string finalPath, string extension, Score score, PartReport report)
    {
        if (extension.Equals(TextTabWriter.Extension, StringComparison.OrdinalIgnoreCase))
        {
            string text = TextTabWriter.WriteAll(score);
            return text.Length == 0 ? NoStringTrack : WriteValidated(finalPath, TextTabWriter.ToBytes(text), OutputValidator.CheckTextTab);
        }

        try
        {
            var written = MusicXmlWriter.Write(score);
            report.Warnings.AddRange(written.Notices);
            return WriteValidated(finalPath, written.Bytes, bytes => OutputValidator.CheckMusicXml(bytes, score.Tracks.Count));
        }
        catch (InvalidDataException error)
        {
            return error.Message;
        }
    }

    /// <summary>
    /// The printed sheet (finalPath null = the part's file is not written, only drawn for the song's PDF). A sheet that
    /// cannot be made or fails its checks is left out with a warning; the part's other files are already checked and
    /// stay (only the sheet is missing). A sheet that was made also goes into the song book.
    /// </summary>
    private bool WriteSheet(string? finalPath, byte[] guitarProBytes, SheetHeading heading, PartReport report, Score? readPart,
        SongSheetBook? songBook, int speed)
    {
        string problem;
        SheetFile? sheet = null;
        try
        {
            sheet = SheetWriter.Make(guitarProBytes, heading, settings.Sheets.WithConcertPitch(settings.Editor.ConcertPitch), readPart, sheetFamilies, sheetSongBars);
            problem = finalPath == null ? "" : WriteValidated(finalPath, sheet.Bytes, written => OutputValidator.CheckPdf(written, sheet.PageCount));
        }
        catch (Exception error) when (error is InvalidDataException or InvalidOperationException or ArgumentException or IOException)
        {
            // An IOException is, for example, a sheet of an earlier run that is still open in a PDF viewer.
            problem = ErrorText.Reason(error, ErrorText.TryAgainOrSupport);
        }

        if (problem.Length > 0 || sheet?.Drawing == null)
        {
            if (finalPath == null)
            {
                // Only drawn for the song's PDF: the part's own sheet was never asked for in this run.
                report.Warnings.Add($"Not in the song PDF: {problem}");
                return false;
            }

            report.Warnings.Add($"PDF sheet not made: {problem}");
            report.SheetsMissing++;
            return false;
        }

        songBook?.AddSheet(speed, heading, sheet.Drawing);
        if (finalPath == null)
        {
            return false;
        }

        report.Outputs.Add(finalPath);
        return true;
    }

    /// <summary>
    /// Writes the song's one PDF (checked like a part's sheet); Problem is "" or the reason it was not written.
    /// </summary>
    public string WriteSongSheet(string finalPath, SheetFile sheet) =>
        WriteValidated(finalPath, sheet.Bytes, written => OutputValidator.CheckPdf(written, sheet.PageCount));

    private static string JoinDetails(string details, string more) => details.Length > 0 ? $"{details} · {more}" : more;

    /// <summary>True for an Outputs entry that only says a file was left alone ("name.gp (exists, skipped)").</summary>
    public static bool IsSkippedOutputText(string output) => output.EndsWith(SkippedOutputEnding, StringComparison.Ordinal);

    public static string SkippedOutputText(string plannedPath) => Path.GetFileName(plannedPath) + SkippedOutputEnding;

    /// <summary>Writes to a temporary file, checks it, then renames: no half-written outputs.</summary>
    private string WriteValidated(string finalPath, byte[] bytes, Func<byte[], string> check)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(finalPath)!);
        string temporaryPath = finalPath + TemporarySuffix;
        File.WriteAllBytes(temporaryPath, bytes);
        if (settings.Run.ValidateOutputs)
        {
            byte[] written = File.ReadAllBytes(temporaryPath);
            string problem = check(written);
            if (problem.Length > 0)
            {
                File.Delete(temporaryPath);
                return problem;
            }
        }

        try
        {
            File.Move(temporaryPath, finalPath, overwrite: true);
        }
        catch (UnauthorizedAccessException error)
        {
            File.Delete(temporaryPath);
            throw SafeFile.Denied(finalPath, error);
        }

        noteWritten?.Invoke(finalPath, bytes, partBars);
        return "";
    }

    private static void Fail(PartReport report, string reason)
    {
        report.Status = FileStatus.Failed;
        report.Reason = reason;
        foreach (string output in report.Outputs.Where(File.Exists))
        {
            // Outputs of a failed part are invalid as a set, so the ones already written are deleted too.
            File.Delete(output);
        }

        report.Outputs.Clear();
    }
}
