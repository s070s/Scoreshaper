using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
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

    /// <summary>True for the text tab: it holds no tempo, so it is written once and its name has no speed.</summary>
    public bool HoldsNoTempo { get; init; }

    /// <summary>True when the part has files at other speeds too: the full-speed file is then named "(100%)", so it sorts with its siblings.</summary>
    public bool HasOtherSpeeds { get; init; }

    /// <summary>Added to file names: " (70%)" for a practice speed, " (speed-up)", "" at full speed (" (100%)" next to other speeds).</summary>
    public string NameSuffix => HoldsNoTempo ? ""
        : IsSpeedUp ? $" ({SpeedUpLabel})"
        : Speed == PracticeSpeeds.FullSpeed && !HasOtherSpeeds ? "" : $" ({Speed}%)";

    /// <summary>The speed the file names end in; 0 when they name none.</summary>
    public int NamedSpeed => IsSpeedUp || NameSuffix.Length == 0 ? 0 : Speed;
}

/// <summary>Pipeline steps 8–10 for one part: build, After-split track operations, validate, write safely.</summary>
public sealed class PartWriter(WizardSettings settings, ISet<string> usedPaths, IReadOnlySet<string>? ownedPaths = null,
    NoteWritten? noteWritten = null, Func<string, bool>? isUsersFile = null, Action<string, byte[]>? writeFile = null,
    Func<string, bool>? isOtherSongs = null, bool isFromMidi = false)
{
    /// <summary>Reason on a part whose files were already there (If file exists = Skip).</summary>
    public const string ExistsReason = "The files already exist.";
    /// <summary>Ending of an output entry that was not written because the file exists (If file exists = Skip).</summary>
    private const string SkippedOutputEnding = " (exists, skipped)";
    private const string NoStringTrack = "The song has no track with strings (guitar, bass), so it has no text tab.";
    /// <summary>Ending of a file still being written; Clean output folder removes leftovers.</summary>
    public const string TemporarySuffix = ".partial";

    /// <summary>One piece per start of the program, so two PCs that save into one folder never share an unfinished file.</summary>
    private static readonly string OwnPiece = "." + Guid.NewGuid().ToString("N")[..4];

    /// <summary>With "Add a number" a part whose name was taken while it was written gets new names, at most this often.</summary>
    private const int MostNameAttempts = 3;

    /// <summary>The paths that may be written over: a file was there when the names were chosen.</summary>
    private readonly HashSet<string> replaceable = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>True once a file of another run stood where a file of this part was to go.</summary>
    private bool isNameTaken;

    /// <summary>The name under which this program writes the file before it gets its own.</summary>
    public static string TemporaryPath(string finalPath) => finalPath + OwnPiece + TemporarySuffix;

    /// <summary>
    /// Gives the unfinished file its name. Without <paramref name="mayReplace"/> a file that is there is left as it is: the
    /// unfinished one is removed and the answer is false.
    /// </summary>
    public static bool TryMoveIntoPlace(string temporaryPath, string finalPath, bool mayReplace)
    {
        try
        {
            File.Move(temporaryPath, finalPath, mayReplace);
            return true;
        }
        catch (IOException) when (!mayReplace && File.Exists(finalPath))
        {
            TryDelete(temporaryPath);
            return false;
        }
    }

    /// <summary>Each track's family as decided on the whole song, for the printed sheet (null after track changes).</summary>
    private IReadOnlyList<InstrumentFamily>? sheetFamilies;

    /// <summary>The song's own number (1-based) of each bar of the part, for the sheet's line numbers.</summary>
    private IReadOnlyList<int>? sheetSongBars;

    /// <summary>True when the part is also written at full speed, which is the sheet the song's PDF keeps.</summary>
    private bool fullSpeedSheetComes;

    /// <summary>The part's bars as the report has them, for the list of written files ("" for the song's PDF).</summary>
    private string partBars = "";

    /// <summary>The group's name when other tracks of the song have strings, so a part without any is only left out; else "".</summary>
    private string namedGroupBesideStrings = "";

    /// <summary>Why the part has no text tab, when it is skipped for that.</summary>
    private string noTabReason = "";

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
        // A named group holds only some of the song's tracks, so the song can have its text tabs elsewhere.
        namedGroupBesideStrings = group.Name.Length > 0 && pool.Template.Tracks.Any(track => TextTabWriter.StringedStaff(track) is not null) ? group.Name : "";
        noTabReason = "";
        var built = ScoreBuilder.Build(pool, part.Bars, group.TrackIndexes, settings.Keep, settings.Split.WriteOutRepeats, songBars: songBars);
        report.Warnings.AddRange(built.Warnings);
        var score = built.Score;
        var expected = new ExpectedContent(part.Bars.Count, group.TrackIndexes.Count, pool.CountNotes(part.Bars, group.TrackIndexes) + built.NotesWrittenOut);
        bool hasAfterSplit = settings.Tracks.Operations.Any(operation => operation.When == OperationTiming.AfterSplit);
        if (hasAfterSplit)
        {
            SongFamilies.Remember(score, trackFamilies ?? []);
            report.Warnings.AddRange(TrackOperationRunner.Apply(score, settings.Tracks.Operations, OperationTiming.AfterSplit, songBars));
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

        if (!StageAndPublish(score, variants, report, heading, songBook))
        {
            return;
        }

        bool anyWritten = report.Outputs.Any(output => !IsSkippedOutputText(output));
        // A sheet that could not be made writes nothing either, but its file was not there: the part is done with the sheet missing.
        bool wasAllThere = !anyWritten && report.SheetsMissing == 0;
        report.Status = wasAllThere ? FileStatus.Skipped : FileStatus.Success;
        if (wasAllThere)
        {
            report.Reason = ExistsReason;
        }

        // A part without its text tab is skipped even when its sheet was made.
        if (noTabReason.Length > 0)
        {
            report.Status = FileStatus.Skipped;
            report.Reason = noTabReason;
        }
    }

    /// <summary>Writes the part's files and gives them their names; false = the part failed.</summary>
    private bool StageAndPublish(Score score, IReadOnlyList<OutputVariant> variants, PartReport report, SheetHeading heading, SongSheetBook? songBook)
    {
        for (int attempt = 1; ; attempt++)
        {
            isNameTaken = false;
            var files = new List<PartFile>();
            try
            {
                string variantProblem = StageVariants(score, variants, report, heading, songBook != null, files);
                if (variantProblem.Length > 0)
                {
                    Fail(report, variantProblem);
                    return false;
                }

                CheckOldFilesAreFree(files);
                PublishFiles(files, report, songBook);
                bool wantsNewNames = isNameTaken && settings.Output.IfFileExists == ExistingFileMode.AddNumber && attempt < MostNameAttempts;
                if (!wantsNewNames)
                {
                    return true;
                }

                // All files of the part take the next free number, so none stays under the old one.
                RemoveNewFiles(files, report);
                report.ExistingFiles.Clear();
                report.PlannedFiles.Clear();
                report.ReservedNames.Clear();
                report.OutputSpeeds.Clear();
            }
            catch
            {
                RemoveNewFiles(files, report);
                throw;
            }
            finally
            {
                DeleteTemporaryFiles(files);
            }
        }
    }

    /// <summary>
    /// One planned file of a part. FinalPath null = left alone because it exists. A Guitar Pro, MIDI, MusicXML or text file
    /// holds the Bytes waiting under its temporary name; a sheet holds what it is drawn from.
    /// </summary>
    private sealed record PartFile(string PlannedPath, string? FinalPath)
    {
        public byte[]? Bytes { get; init; }
        public SheetJob? Sheet { get; init; }
        public int NamedSpeed { get; set; }
        /// <summary>True when a file was there before this run wrote over it.</summary>
        public bool ReplacedAFile { get; set; }
        /// <summary>True once the new file has its final name.</summary>
        public bool IsMoved { get; set; }
        /// <summary>True when another run's file has taken the name, so this one is left alone like a file that was there.</summary>
        public bool IsTaken { get; set; }
    }

    private sealed record SheetJob(byte[] GuitarProBytes, SheetHeading Heading, Score? ReadPart, int Speed);

    /// <summary>Writes and checks every file of every speed under its temporary name; "" or the reason the part failed.</summary>
    private string StageVariants(Score score, IReadOnlyList<OutputVariant> variants, PartReport report, SheetHeading heading,
        bool hasSongBook, List<PartFile> files)
    {
        foreach (var variant in variants)
        {
            // The speed-up file already has its own speed in every round.
            NoteTempoHeldAtLimit(score, variant, report);
            var variantScore = variant.IsSpeedUp ? BuildSpeedUp(score, report) : score;
            int speed = variant.IsSpeedUp ? PracticeSpeeds.FullSpeed : variant.Speed;
            string problem = "";
            int filesBefore = files.Count;
            var variantHeading = speed == PracticeSpeeds.FullSpeed ? heading : heading with { DetailsLine = JoinDetails(heading.DetailsLine, $"{speed}% speed") };
            TempoScaler.WithSpeed(variantScore, speed, () =>
                problem = StageFiles(variantScore, variant.Paths, report, variantHeading, speed, variant.IsSpeedUp, hasSongBook, files));
            files.Skip(filesBefore).ToList().ForEach(file => file.NamedSpeed = variant.NamedSpeed);
            if (problem.Length > 0)
            {
                return problem;
            }
        }

        return "";
    }

    /// <summary>Says that a very low practice speed could not be as slow as asked, because a MIDI file cannot hold such a tempo.</summary>
    private void NoteTempoHeldAtLimit(Score part, OutputVariant variant, PartReport report)
    {
        IReadOnlyList<int> speeds = variant.IsSpeedUp ? PracticeSpeeds.Read(settings.Practice.Speeds) : [variant.Speed];
        foreach (int speed in speeds.Where(speed => TempoScaler.IsHeldAtLimit(part, speed)))
        {
            string limit = TempoScaler.LowestMidiTempo.ToString(System.Globalization.CultureInfo.InvariantCulture);
            string note = $"At {speed.ToString(System.Globalization.CultureInfo.InvariantCulture)}% the tempo would be lower than a MIDI file can hold, so it is {limit}.";
            if (!report.Warnings.Contains(note))
            {
                report.Warnings.Add(note);
            }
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
        var songBars = sheetSongBars == null ? null : bars.Select(bar => sheetSongBars[bar]).ToList();
        var built = ScoreBuilder.Build(
            partPool, bars, tracks, settings.Keep, settings.Split.WriteOutRepeats, isSpeedUp: speeds.Count > 1, songBars: songBars);
        // Only the rounds can bring up a new warning, for example a pickup bar that now comes again.
        report.Warnings.AddRange(built.Warnings.Except(report.Warnings).ToList());
        // The part was read again for the rounds: the fermata lengths of the whole band go along.
        for (int index = 0; index < bars.Count && index < built.Score.MasterBars.Count; index++)
        {
            Export.FermataHold.Carry(part.MasterBars[bars[index]], built.Score.MasterBars[index]);
        }

        TempoScaler.ApplyRounds(built.Score, barCount, speeds);
        return built.Score;
    }

    /// <summary>Prepares one file per path; "" or the reason the part failed.</summary>
    private string StageFiles(Score score, IReadOnlyList<string> plannedPaths, PartReport report, SheetHeading heading, int speed,
        bool isSpeedUp, bool hasSongBook, List<PartFile> files)
    {
        byte[]? guitarProBytes = null;
        // The .gp file as read back by its check; the sheet uses it instead of reading the part once more.
        Score? readPart = null;
        var outputExpected = new ExpectedContent(score.MasterBars.Count, score.Tracks.Count, ScoreFacts.CountNotes(score))
        {
            PitchSum = OutputValidator.PitchSumOf(score),
        };
        var names = FileNamer.NameOutputs(plannedPaths, settings.Output.IfFileExists, usedPaths, ownedPaths, isUsersFile, isOtherSongs);
        for (int index = 0; index < plannedPaths.Count; index++)
        {
            // From here on the planned path is the one with the run's number, also for a file that is left alone.
            string plannedPath = names[index].Path;
            string? finalPath = names[index].IsSkipped ? null : plannedPath;
            report.ReservedNames.Add(plannedPath);
            // Both spellings are planned: with "Add a number" the file without the number stays in use.
            report.PlannedFiles.Add(plannedPaths[index]);
            report.PlannedFiles.Add(plannedPath);
            if (finalPath != null && (settings.Output.IfFileExists == ExistingFileMode.Overwrite || File.Exists(finalPath)))
            {
                replaceable.Add(finalPath);
            }

            string extension = Path.GetExtension(plannedPath);
            if (extension.Equals(SheetWriter.Extension, StringComparison.OrdinalIgnoreCase))
            {
                // A sheet that is left alone is still drawn when the song's PDF needs it.
                bool bookMayWantIt = hasSongBook && (speed == PracticeSpeeds.FullSpeed || !fullSpeedSheetComes);
                SheetJob? job = null;
                if (finalPath != null || bookMayWantIt)
                {
                    // The sheet is made from exactly the bytes of the part's Guitar Pro file at this speed.
                    guitarProBytes ??= GuitarProWriter.ToBytes(score);
                    job = new SheetJob(guitarProBytes, heading, readPart, speed);
                }

                files.Add(new PartFile(plannedPath, finalPath) { Sheet = job });
                readPart = null;
                continue;
            }

            if (finalPath == null)
            {
                files.Add(new PartFile(plannedPath, null));
                continue;
            }

            string problem;
            if (IsConvertedFormat(extension))
            {
                problem = StageConverted(plannedPath, finalPath, score, report, isSpeedUp, files);
            }
            else
            {
                bool isMidi = extension.Equals(MidiWriter.Extension, StringComparison.OrdinalIgnoreCase);
                // A MIDI song's .gp file holds loudness marks that its sheet must not show, so the two do not share bytes.
                byte[] bytes = isMidi ? MidiWriter.ToBytes(score)
                    : isFromMidi ? RoundedGuitarProBytes(score)
                    : guitarProBytes ??= GuitarProWriter.ToBytes(score);
                files.Add(new PartFile(plannedPath, finalPath) { Bytes = bytes });
                problem = Stage(finalPath, bytes,
                    written => isMidi ? OutputValidator.CheckMidi(written) : OutputValidator.CheckGuitarPro(written, outputExpected, out readPart));
                if (isFromMidi)
                {
                    // Read back from the marked file, so the sheet must not use it.
                    readPart = null;
                }

                if (!isMidi)
                {
                    WarnOfLostLevels(score, finalPath, report);
                }
            }

            if (problem.Length > 0)
            {
                return problem;
            }
        }

        return "";
    }

    /// <summary>The Guitar Pro file of a MIDI song: its values rounded to notation while the bytes are made, as the Editor saves it.</summary>
    private byte[] RoundedGuitarProBytes(Score score)
    {
        var rounding = NotePerformanceRounding.Apply(score, settings.Keep.Dynamics);
        try
        {
            return GuitarProWriter.ToBytes(score);
        }
        finally
        {
            // The MIDI file and the sheet of the same part are made from the song as it was.
            rounding.Restore();
        }
    }

    private static void WarnOfLostLevels(Score score, string path, PartReport report)
    {
        foreach (string lost in GuitarProSounds.LostLevelParts(score))
        {
            report.Warnings.Add($"{Path.GetFileName(path)}: {lost}.");
        }
    }

    /// <summary>A replaced file that is read-only or open in another program is found before any old file is touched.</summary>
    private static void CheckOldFilesAreFree(List<PartFile> files)
    {
        var replaced = files.Where(file => file.Bytes != null && File.Exists(file.FinalPath));
        foreach (var file in replaced.Where(file => !SongSaver.IsFree(file.FinalPath!)))
        {
            throw SafeFile.Denied(file.FinalPath!, new IOException("The file cannot be opened for writing."));
        }
    }

    /// <summary>Gives the checked files their names, then draws the sheets; the report lists them in the planned order.</summary>
    private void PublishFiles(List<PartFile> files, PartReport report, SongSheetBook? songBook)
    {
        foreach (var file in files.Where(file => file.Bytes != null))
        {
            file.ReplacedAFile = File.Exists(file.FinalPath);
            file.IsMoved = Publish(file.FinalPath!, file.Bytes!);
            file.IsTaken = !file.IsMoved;
        }

        foreach (var file in files)
        {
            int outputsBefore = report.Outputs.Count;
            if (file.Sheet != null)
            {
                PublishSheet(file, file.Sheet, report, songBook);
            }
            else if (file.FinalPath == null || file.IsTaken)
            {
                report.Outputs.Add(SkippedOutputText(file.PlannedPath));
                report.ExistingFiles.Add(file.PlannedPath);
            }
            else
            {
                report.Outputs.Add(file.FinalPath);
                report.ReplacedFiles |= IsOwnReplacedFile(file);
            }

            NoteSpeed(report, outputsBefore, file.NamedSpeed);
        }
    }

    private static void NoteSpeed(PartReport report, int outputsBefore, int speed)
    {
        foreach (string output in report.Outputs.Skip(outputsBefore).Where(_ => speed > 0))
        {
            report.OutputSpeeds[output] = speed;
        }
    }

    /// <summary>A file that exists here is either written over by Overwrite or one this song made earlier (watch folder).</summary>
    private bool IsOwnReplacedFile(PartFile file) => file.ReplacedAFile && ownedPaths?.Contains(file.FinalPath!) == true;

    private void PublishSheet(PartFile file, SheetJob job, PartReport report, SongSheetBook? songBook)
    {
        if (file.FinalPath == null)
        {
            report.Outputs.Add(SkippedOutputText(file.PlannedPath));
            report.ExistingFiles.Add(file.PlannedPath);
            if (songBook?.Wants(job.Speed) == true)
            {
                // The part's own sheet is left alone, but the song's PDF still needs it.
                WriteSheet(null, job.GuitarProBytes, job.Heading, report, job.ReadPart, songBook, job.Speed);
            }

            return;
        }

        file.ReplacedAFile = File.Exists(file.FinalPath);
        bool wasTakenBefore = isNameTaken;
        isNameTaken = false;
        bool sheetWritten = WriteSheet(file.FinalPath, job.GuitarProBytes, job.Heading, report, job.ReadPart, songBook, job.Speed);
        file.IsMoved = sheetWritten;
        if (isNameTaken)
        {
            report.Outputs.Add(SkippedOutputText(file.PlannedPath));
            report.ExistingFiles.Add(file.PlannedPath);
        }

        isNameTaken |= wasTakenBefore;
        report.ReplacedFiles |= sheetWritten && IsOwnReplacedFile(file);
    }

    /// <summary>
    /// A failed part keeps no file it made where there was none; only files this run moved into place are touched. One
    /// that took the place of an older file stays, because the older one is gone.
    /// </summary>
    private static void RemoveNewFiles(List<PartFile> files, PartReport report)
    {
        foreach (var file in files.Where(file => file.IsMoved))
        {
            if (file.ReplacedAFile)
            {
                report.Warnings.Add($"Already written over the older file, so it stays: {file.FinalPath}");
                continue;
            }

            TryDelete(file.FinalPath!);
        }

        report.Outputs.Clear();
    }

    private static void DeleteTemporaryFiles(List<PartFile> files)
    {
        foreach (var file in files.Where(file => file.Bytes != null && !file.IsMoved))
        {
            TryDelete(TemporaryPath(file.FinalPath!));
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Nothing more can be done; the reason of the part matters more.
        }
    }

    /// <summary>Why a part of only some tracks has no text tab, in the run and in Preview.</summary>
    internal static string NoTextTabReason(string groupName) => $"{groupName} has no strings, so it has no text tab.";

    private static bool IsConvertedFormat(string extension) =>
        extension.Equals(MusicXmlWriter.Extension, StringComparison.OrdinalIgnoreCase) || extension.Equals(TextTabWriter.Extension, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Prepares the MusicXML file (what it cannot hold goes into the part's warnings) or the text tab file (every string track) of the part; "" or the reason the part failed.
    /// </summary>
    private string StageConverted(string plannedPath, string finalPath, Score score, PartReport report, bool isSpeedUp, List<PartFile> files)
    {
        if (Path.GetExtension(finalPath).Equals(TextTabWriter.Extension, StringComparison.OrdinalIgnoreCase))
        {
            var written = TextTabWriter.WriteAll(score, sheetSongBars);
            if (written.Text.Length == 0)
            {
                if (namedGroupBesideStrings.Length == 0)
                {
                    return NoStringTrack;
                }

                // No file and no failure: the sheet of this part and the other parts are still made.
                noTabReason = NoTextTabReason(namedGroupBesideStrings);
                return "";
            }

            AddNotices(report, written.Notices, isSpeedUp);
            byte[] tab = TextTabWriter.ToBytes(written.Text);
            files.Add(new PartFile(plannedPath, finalPath) { Bytes = tab });
            return Stage(finalPath, tab, OutputValidator.CheckTextTab);
        }

        try
        {
            var written = MusicXmlWriter.Write(score);
            AddNotices(report, written.Notices, isSpeedUp);
            files.Add(new PartFile(plannedPath, finalPath) { Bytes = written.Bytes });
            return Stage(finalPath, written.Bytes, bytes => OutputValidator.CheckMusicXml(bytes, score.Tracks.Count));
        }
        catch (InvalidDataException error)
        {
            return error.Message;
        }
    }

    /// <summary>
    /// A part at several speeds is written once per speed; its notices are said once. The speed-up file plays the part several
    /// times, so its counts are higher: the files of the single speeds, which come before it, have said them already.
    /// </summary>
    private static void AddNotices(PartReport report, IEnumerable<string> notices, bool isSpeedUp)
    {
        if (!isSpeedUp)
        {
            report.Warnings.AddRange(notices.Except(report.Warnings).ToList());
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
        catch (Exception error) when (IsOnlyTheSheetsProblem(error))
        {
            // For example a sheet of an earlier run that is still open in a PDF viewer, or a read-only one.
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

        // Said once for a part, also when it has a sheet for each speed.
        if (sheet.LetterNotice.Length > 0 && !report.Warnings.Contains(sheet.LetterNotice))
        {
            report.Warnings.Add(sheet.LetterNotice);
        }

        songBook?.AddSheet(speed, heading, sheet.Drawing);
        if (finalPath == null || isNameTaken)
        {
            return false;
        }

        report.Outputs.Add(finalPath);
        return true;
    }

    /// <summary>
    /// Writes the song's one PDF (checked like a part's sheet); Problem is "" or the reason it was not written.
    /// </summary>
    public string WriteSongSheet(string finalPath, SheetFile sheet)
    {
        // Overwrite replaces anyway; else only the song's own file (watch folder) or an empty one may be written over.
        var there = new FileInfo(finalPath);
        if (there.Exists && (ownedPaths?.Contains(finalPath) == true || there.Length == 0))
        {
            replaceable.Add(finalPath);
        }

        string problem = WriteValidated(finalPath, sheet.Bytes, written => OutputValidator.CheckPdf(written, sheet.PageCount));
        return isNameTaken ? "a file of that name came from another run, so it was left as it is." : problem;
    }

    /// <summary>
    /// True when a PDF could not be made for a reason of its own. A full disk or a missing drive is not one: every
    /// further file would fail too, so it goes on to stop the run.
    /// </summary>
    public static bool IsOnlyTheSheetsProblem(Exception error) =>
        error is InvalidDataException or InvalidOperationException or ArgumentException or IOException or UnauthorizedAccessException
        && !ErrorText.IsFullDiskOrMissingDrive(error);

    private static string JoinDetails(string details, string more) => details.Length > 0 ? $"{details} · {more}" : more;

    /// <summary>True for an Outputs entry that only says a file was left alone ("name.gp (exists, skipped)").</summary>
    public static bool IsSkippedOutputText(string output) => output.EndsWith(SkippedOutputEnding, StringComparison.Ordinal);

    public static string SkippedOutputText(string plannedPath) => Path.GetFileName(plannedPath) + SkippedOutputEnding;

    /// <summary>Writes to a temporary file, checks it, then renames: no half-written outputs.</summary>
    private string WriteValidated(string finalPath, byte[] bytes, Func<byte[], string> check)
    {
        try
        {
            string problem = Stage(finalPath, bytes, check);
            if (problem.Length == 0)
            {
                _ = Publish(finalPath, bytes);
            }

            return problem;
        }
        finally
        {
            // After the rename there is none; after a failed check or a full disk it must not stay.
            TryDelete(TemporaryPath(finalPath));
        }
    }

    /// <summary>Writes the temporary file and checks it; "" or what is wrong with it.</summary>
    private string Stage(string finalPath, byte[] bytes, Func<byte[], string> check)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(finalPath)!);
        string temporaryPath = TemporaryPath(finalPath);
        (writeFile ?? File.WriteAllBytes)(temporaryPath, bytes);
        return settings.Run.ValidateOutputs ? check(File.ReadAllBytes(temporaryPath)) : "";
    }

    /// <summary>False when the name was taken while the file was written.</summary>
    private bool Publish(string finalPath, byte[] bytes)
    {
        bool mayReplace = settings.Output.IfFileExists == ExistingFileMode.Overwrite || replaceable.Contains(finalPath);
        try
        {
            if (!TryMoveIntoPlace(TemporaryPath(finalPath), finalPath, mayReplace))
            {
                isNameTaken = true;
                return false;
            }
        }
        catch (UnauthorizedAccessException error)
        {
            throw SafeFile.Denied(finalPath, error);
        }

        noteWritten?.Invoke(finalPath, bytes, partBars);
        return true;
    }

    private static void Fail(PartReport report, string reason)
    {
        report.Status = FileStatus.Failed;
        report.Reason = reason;
    }
}
