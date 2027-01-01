using System.Collections.Concurrent;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Help;
using GuitarProWizard.Core.Library;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Watching;

namespace GuitarProWizard.Core.Batch;

/// <summary>Runs Preview (previewOnly = true, nothing written) or Process over the input folder.</summary>
public sealed partial class BatchProcessor
{
    private static readonly double[] EstimateCheckpoints = [0.25, 0.50, 0.75];
    private static readonly TimeSpan ProgressInterval = TimeSpan.FromSeconds(1);
    /// <summary>Memory one song may need at its peak: alphaTab needed about 650 MB to load the largest test song.</summary>
    private const long MemoryPerSongBytes = 700L * 1024 * 1024;
    /// <summary>Folders named in the after-run notice; the log lists them all.</summary>
    private const int MostFoldersNamed = 3;
    /// <summary>Songs skipped before the run that get their own line in the window's log.</summary>
    private const int MostSkippedLinesSent = 100;

    /// <summary>The start of the reason of a song left out by the Demo's limit; the results card recognises the song by it.</summary>
    public const string OverTheLimitStart = "Over the Demo limit";

    /// <summary>The reason a song past the Demo limit gets (the audio step uses it too).</summary>
    public static string OverTheLimitReason(int limit) => $"{OverTheLimitStart}: Process saves {limit} songs per run.";

    internal static string UnreadableFoldersNotice(int count, string names)
    {
        string whose = count == 1 ? "its" : "their";
        return $"{Counts.Of(count, "folder")} could not be opened, so {whose} songs were left out: {names}.";
    }

    internal static string StuckSavesNotice(int stuck)
    {
        string keep = stuck == 1 ? "keeps" : "keep";
        return $"{Counts.Of(stuck, "save", "is", "are")} stuck in the background and {keep} the processor busy. Close and reopen the app to free it.";
    }

    private readonly Func<TimeSpan>? clockOverride;
    private readonly int? songLimit;
    private readonly Action<string, byte[]>? writeFile;
    private readonly MovedSongs? songStores;
    private readonly Func<string, string>? moveToRecycleBin;

    /// <param name="songLimit">Songs one Process run may save; null = the edition's limit (none in the full version).</param>
    /// <param name="writeFile">Writes a new file of a part; null = to the disk (a test puts a full disk here).</param>
    /// <param name="songStores">What is kept for each song file, which the file that stays takes over from a moved copy; null = nothing is carried.</param>
    /// <param name="moveToRecycleBin">Moves a copy away, "" when done; null = to the Recycle Bin (a test gives its own).</param>
    public BatchProcessor(
        Func<TimeSpan>? clockOverride = null, int? songLimit = null, Action<string, byte[]>? writeFile = null,
        MovedSongs? songStores = null, Func<string, string>? moveToRecycleBin = null)
    {
        this.songStores = songStores;
        this.moveToRecycleBin = moveToRecycleBin;
        this.clockOverride = clockOverride;
        this.writeFile = writeFile;
        this.songLimit = songLimit ?? ProductInfo.SongsPerRunLimit;
    }

    /// <param name="onlyFiles">
    /// Paths inside the input folder to process (for "Move chosen songs"); null = every song in the folder.
    /// </param>
    /// <param name="watchSession">The watch folder's session: its batches share one report folder; null = a report folder of its own.</param>
    public Task<BatchResult> RunAsync(
        WizardSettings settings, bool previewOnly, IProgress<BatchProgress>? progress, CancellationToken cancellationToken,
        IReadOnlyCollection<string>? onlyFiles = null, WatchSession? watchSession = null)
    {
        var problems = SettingsValidator.Validate(settings).Where(problem => problem.StopsRun).ToList();
        if (problems.Count > 0)
        {
            throw new ArgumentException(string.Join(Environment.NewLine, problems.Select(problem => problem.Message)));
        }

        var frozenSettings = settings.Clone();
        return Task.Run(() => new BatchRun(
            frozenSettings, previewOnly, progress, clockOverride, onlyFiles, songLimit, watchSession, writeFile, songStores, moveToRecycleBin)
            .Run(cancellationToken));
    }

    /// <summary>
    /// The size of a song for the time estimate. A song that cannot be read any more (deleted right after the search) counts as 0, so the
    /// run goes on and only that song gets a failed row.
    /// </summary>
    internal static long SizeOf(string file)
    {
        try
        {
            return new FileInfo(file).Length;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    /// <summary>The notice about PDF sheets that could not be made; it names the status word of such a row.</summary>
    internal static string MissingSheetsNotice(int sheets)
    {
        string notMade = sheets == 1 ? "1 PDF sheet was" : $"{sheets} PDF sheets were";
        return $"{notMade} not made. The other files of those parts were saved. {CommandLineNotices.MissingSheetAdvice.App}";
    }

    // The sentences below are counted from songs, so "Move chosen songs" makes them again from its joined list (SecondPass).

    /// <summary>The notice about songs that added no new music, or "" when none did.</summary>
    internal static string NoNewMusicNotice(IReadOnlyList<FileReport> files)
    {
        var addedNothing = files.Where(file =>
            file.Status == FileStatus.Skipped && file.Parts.Count > 0 && file.Parts.All(part => part.Status == FileStatus.Skipped && part.SameAs.Length > 0)).ToList();
        if (addedNothing.Count == 0)
        {
            return "";
        }

        string songs = addedNothing.Count == 1 ? "1 song added" : $"{addedNothing.Count} songs added";
        string renamedHint = files.Any(file => file.RepeatsOnlyGoneSongs)
            ? $" If it is one of these songs under a new name and you want its riffs again, delete their files in the save folder {CommandLineNotices.RenamedAdvice.App}"
            : "";
        return $"{songs} no new music: all of it is the same as music from other songs or from earlier runs.{renamedHint}";
    }

    /// <summary>The notice about songs that wait for a key, or "" when none does.</summary>
    internal static string UnclearKeyNotice(int waiting)
    {
        if (waiting == 0)
        {
            return "";
        }

        string songs = waiting == 1 ? "1 song has an unclear key (several keys fit equally or almost equally well), so it was not moved. Pick its key"
            : $"{waiting} songs have an unclear key (several keys fit equally or almost equally well), so they were not moved. Pick their keys";
        return $"{songs} in the results, then press \"Move chosen songs\".";
    }

    private const string FilesStaySentence = " Finished files are kept.";

    /// <summary>The one notice about a disk that is full or gone.</summary>
    internal static string DiskStoppedNotice(BatchResult result)
    {
        var sentences = RunSizeNotices.StoppedSongs(result, "written");
        string songs = sentences.Count > 0 ? $" {string.Join(", ", sentences)}." : "";
        return $"The run stopped: {result.StoppedBecause}{songs}{FilesStaySentence}";
    }

    /// <summary>State of one run; all counters change under one lock.</summary>
    private sealed partial class BatchRun
    {
        private readonly object gate = new();
        private readonly WizardSettings settings;
        private readonly bool previewOnly;
        private readonly IProgress<BatchProgress>? progress;
        // Stands still while the PC sleeps, so a night asleep counts neither as run time nor as slow speed.
        private readonly AwakeClock awakeClock = new();
        private readonly RunClock runClock;
        private readonly Func<TimeSpan> clock;
        private readonly RunLog log;
        private readonly List<(double Fraction, TimeSpan Elapsed, TimeSpan PredictedTotal)> estimates = [];
        private TimeEstimator estimator = new(1, () => TimeSpan.Zero);
        private FileReport[] reports = [];
        private long[] songWork = [];
        private readonly MovedSongs? songStores;
        private readonly Func<string, string>? moveToRecycleBin;
        private int filesDone;
        private string currentFile = "";
        private int nextCheckpoint;
        private CancellationToken token;
        /// <summary>Cancelled by the user's Stop, or by the run itself when nothing more can be written.</summary>
        private CancellationTokenSource? stop;
        private string stoppedBecause = "";
        private readonly List<string> unreadableFolders = [];
        private readonly SkippedFiles notRead = new();
        private readonly HashSet<string>? onlyFiles;
        private HashSet<int> notProcessed = [];
        private PartRegister? register;
        private int[] songRanks = [];
        private int[] sameMusicRanks = [];
        private readonly SameMusicClaims? sameMusicClaims;
        private readonly int? songLimit;
        private int leftOutByLimit;
        private readonly WatchSession? watchSession;
        private readonly Action<string, byte[]>? writeFile;
        // Shared by the rounds of a Demo run, so two songs never take the same output name.
        private readonly HashSet<string> usedPaths = new(StringComparer.OrdinalIgnoreCase);
        /// <summary>The list of the files this run writes; null in a Preview.</summary>
        private WrittenList? writtenList;
        private string reportFolder = "";
        private bool isRegisterUnread;
        private string registerNotice = "";
        private DateTime startedAt;

        public BatchRun(
            WizardSettings settings, bool previewOnly, IProgress<BatchProgress>? progress, Func<TimeSpan>? clockOverride,
            IReadOnlyCollection<string>? onlyFiles, int? songLimit, WatchSession? watchSession, Action<string, byte[]>? writeFile,
            MovedSongs? songStores, Func<string, string>? moveToRecycleBin)
        {
            this.songStores = songStores;
            this.moveToRecycleBin = moveToRecycleBin;
            this.watchSession = watchSession;
            this.writeFile = writeFile;
            this.settings = settings;
            this.previewOnly = previewOnly;
            this.progress = progress;
            this.songLimit = songLimit;
            this.onlyFiles = onlyFiles == null ? null : new HashSet<string>(onlyFiles, StringComparer.OrdinalIgnoreCase);
            runClock = new RunClock(clockOverride ?? (() => awakeClock.Elapsed));
            clock = () => runClock.Elapsed;
            sameMusicClaims = settings.Library.SkipSameMusic ? new SameMusicClaims() : null;
            log = new RunLog();
        }

        public BatchResult Run(CancellationToken cancellationToken)
        {
            using var runStop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            stop = runStop;
            token = runStop.Token;
            startedAt = DateTime.Now;
            using var clockScope = runClock.Use();
            writtenList = previewOnly ? null : new WrittenList(settings.Output.OutputFolder, settings.Input.InputFolder, EnsureReportFolder,
                watchSession is null ? null : watchSession.NoteWritten);
            log.Write($"{(previewOnly ? "Preview" : "Process")} started. Preset: {settings.PresetName}. Input: {settings.Input.InputFolder}");
            Send("Looking through the songs folder…", null);
            List<string> files;
            try
            {
                files = SourceScanner.Scan(settings.Input, settings.Output.OutputFolder, unreadableFolders, notRead, cancel: token);
            }
            catch (OperationCanceledException)
            {
                return StoppedWhileReading();
            }

            unreadableFolders.ForEach(folder => log.Write($"Could not open folder {folder}; its songs were left out."));
            // A watch batch is compared with the whole songs folder for exact copies, so the full list is kept.
            var allFiles = files;
            if (onlyFiles != null)
            {
                files = files.Where(file => onlyFiles.Contains(Path.GetRelativePath(settings.Input.InputFolder, file))).ToList();
            }

            log.Write($"Found {files.Count} song files.");
            var sizes = TimeEstimator.WorkPerFile(files.Select(SizeOf).ToList());
            songWork = sizes;
            estimator = new TimeEstimator(sizes.Sum(), clock);
            reports = files.Select(file => new FileReport
            {
                SourcePath = file,
                RelativePath = Path.GetRelativePath(settings.Input.InputFolder, file),
                IsPlan = previewOnly,
            }).ToArray();

            // A Preview writes no log.txt, so the log window names the folders.
            if (previewOnly)
            {
                unreadableFolders.ForEach(folder => Send(null, $"Could not open folder {folder}; its songs were left out."));
            }

            // Read before the copies are looked for, because a song that is saved already stays. A Preview reads them too, to name the
            // files as Process would.
            earlierResults = SavedResults.Read(settings.Output.OutputFolder, CancellationToken.None);
            var savedSongs = earlierResults.SavedSongPaths(settings.Input.InputFolder);
            foreach (var report in reports)
            {
                report.HasEarlierResults = savedSongs.Contains(report.SourcePath);
            }

            // With "Keep" the copies are still looked for when a catalog is written, so it can name each copy's original.
            if (settings.Library.ExactCopies != CopyMode.Keep || (WantsCatalog && !previewOnly) || settings.Library.SkipSameMusic)
            {
                Send("Looking for exact copies…", null);
                var movedCopies = new List<MovedCopy>();
                notProcessed = LibraryChecks.MarkExactCopies(
                    reports, settings.Library.ExactCopies, previewOnly, log, onlyFiles == null ? null : allFiles, settings.Input.InputFolder,
                    movedCopies, moveToRecycleBin, savedSongs, token);
                CarryFromMovedCopies(movedCopies);
                filesDone = notProcessed.Count;
                foreach (int index in notProcessed)
                {
                    estimator.FinishFile(index, sizes[index]);
                }
            }

            foreach (var report in reports)
            {
                report.IsNamedCopy = SongOrder.IsNamedLikeCopy(report.SourcePath, settings.Input.FileTypes);
            }

            songRanks = SongOrder.Instance.RanksOf(reports);
            sameMusicRanks = SongOrder.SavedFirst.RanksOf(reports);
            SendSongsSkippedBeforeTheRun();
            register = settings.Duplicates.AcrossSongs ? LoadRegister() : null;
            if (register is { StartsNewList: true })
            {
                log.Write("The list of saved riffs was made by another version of ScoreShaper, so a new list is started: riffs saved before can be saved once more.");
            }

            earlierNames = new EarlierSongNames(earlierResults, settings.Output.OutputFolder, settings.Input.InputFolder);
            partMidiTwins = new Lazy<PartMidiTwins>(() => PartMidiTwins.Of(settings.Input));
            FindOwnFiles();
            using (new Timer(_ => Send(null, null), null, ProgressInterval, ProgressInterval))
            {
                ProcessSongs(files, sizes);
            }

            var statusesBefore = reports.Select(report => report.Status).ToArray();
            var earlierSongs = watchSession?.SongsForComparison;
            SettleSameMusic(earlierSongs);
            if (register != null)
            {
                LibraryChecks.MarkSamePartsAcrossSongs(reports, settings.Duplicates, register, previewOnly, log, earlierSongs);
            }
            else if (settings.Library.SkipSameMusic)
            {
                LibraryChecks.NameKeptSongs(reports, log, earlierSongs);
            }

            TrySavePartIndex();
            RemarkCopiesWithOtherThings();

            SendSongsSkippedAfterTheRun(statusesBefore);
            // The window adds its own one summary line to the log, so no second "Finished" line is sent here.
            var result = Summarize();
            Send(null, null);
            return result;
        }

        /// <summary>The result of a Stop that came before the songs folder was read: no song is known, so there are no rows and no report.</summary>
        private BatchResult StoppedWhileReading()
        {
            var result = new BatchResult { WasCancelled = true, Elapsed = clock() };
            result.Notices.Add("Stopped by you while the songs folder was being read. Nothing was written.");
            return result;
        }

        /// <summary>
        /// Marks the songs with the same music. A song or part that was left out before writing for one that then saved
        /// nothing is processed again, unless the run was stopped.
        /// </summary>
        private void SettleSameMusic(IReadOnlyList<FileReport>? earlierSongs)
        {
            var withoutOriginal = LibraryChecks.MarkSameMusic(reports, settings.Library.SkipSameMusic, previewOnly, earlierSongs);
            register?.MarkWrittenFiles(reports);
            var indexes = Enumerable.Range(0, reports.Length)
                .Where(index => withoutOriginal.Contains(reports[index]) || HasPartsWithoutAFile(reports[index]))
                // A song a Preview already marked as past the limit keeps its plan and is not looked at again.
                .Where(index => !reports[index].Reason.StartsWith(OverTheLimitStart, StringComparison.Ordinal))
                .OrderBy(index => songRanks[index])
                .ToList();
            if (indexes.Count == 0)
            {
                return;
            }

            // Only what is processed now claims music, so of several twins the first that saves something keeps it.
            sameMusicClaims?.Clear();
            foreach (int index in indexes)
            {
                if (token.IsCancellationRequested)
                {
                    MarkAsStopped(index);
                }
                else if (IsPastTheLimit(reports[index]))
                {
                    LeaveOutPastTheLimit(index);
                }
                else
                {
                    ProcessAgain(index);
                }
            }

            // Names the song each twin of this second pass was left out for.
            LibraryChecks.MarkSameMusic(reports, settings.Library.SkipSameMusic, previewOnly, earlierSongs);
        }

        /// <summary>A part left out for another part that no file holds: not one of this run, and not one of an earlier run.</summary>
        private bool HasPartsWithoutAFile(FileReport report) => report.Parts.Any(part => IsWithoutAFile(report, part));

        private bool IsWithoutAFile(FileReport report, PartReport part)
        {
            if (register == null || !part.SkippedAcrossSongs)
            {
                return false;
            }

            string description = PartRegister.Describe(report.RelativePath, part.Group, part.PartNumber);
            if (register.EarlierRunOwner(part.InstrumentKey, part.MusicKey, report, description) != null)
            {
                return false;
            }

            return !reports.SelectMany(other => other.Parts).Any(other =>
                LibraryChecks.IsWritten(other) && other.InstrumentKey == part.InstrumentKey && other.MusicKey == part.MusicKey);
        }

        /// <summary>A song that does not count towards the Demo's limit yet cannot start to when the limit is used up.</summary>
        private bool IsPastTheLimit(FileReport report) =>
            songLimit is int limit && !UsesUpTheLimit(report) && reports.Count(UsesUpTheLimit) >= limit;

        private void LeaveOutPastTheLimit(int index)
        {
            var report = reports[index];
            report.Status = FileStatus.Skipped;
            report.Reason = OverTheLimitReason(songLimit!.Value);
            report.LeftOutByLimit = true;
            report.SameMusicAs = "";
            report.Parts = [];
            leftOutByLimit++;
        }

        private void MarkAsStopped(int index)
        {
            var report = reports[index];
            var parts = report.Parts.Where(part => IsWithoutAFile(report, part)).ToList();
            if (parts.Count == 0 && report.SameMusicAs.Length == 0)
            {
                // A part processed again before the stop has written this music in the meantime.
                return;
            }

            foreach (var part in parts)
            {
                part.Status = FileStatus.Cancelled;
                part.Reason = "Stopped before this part was written.";
                part.SkippedAcrossSongs = false;
                part.SameAs = "";
            }

            report.Status = FileStatus.Cancelled;
            report.Reason = "Stopped before all of this song was saved.";
            report.SameMusicAs = "";
        }

        /// <summary>
        /// Processes a song a second time. The files it saved the first time count as its own and are written again with the
        /// same music. A started song is finished even when the run is stopped now, so none of those rows is lost.
        /// </summary>
        private void ProcessAgain(int index)
        {
            var first = reports[index];
            var ownFiles = WatchSession.RealOutputs(first).ToHashSet(StringComparer.OrdinalIgnoreCase);
            usedPaths.ExceptWith(first.ReservedNames.Concat(first.Parts.SelectMany(part => part.ReservedNames)));
            ownFiles.UnionWith(OwnFilesOf(first.RelativePath) ?? Enumerable.Empty<string>());
            register?.ResetClaims(reports, songRanks);

            var second = CreateProcessor(index, ownFiles).Process(first.SourcePath, first.RelativePath, _ => { }, CancellationToken.None);
            CarryOver(first, second);
            second.TimeTaken += first.TimeTaken;
            KeepReplacedMarks(first, second);
            SayWhichFilesAreKept(second);
            reports[index] = second;
            if (second.Facts != null && !LibraryChecks.HasSavedFiles(second))
            {
                sameMusicClaims?.Release(second.Facts.MusicFingerprint, second.RelativePath);
            }

            LogFinishedSong(second, sendRows: false);
        }

        /// <summary>Writing a file of the first pass a second time does not replace anything the user had before the run.</summary>
        private static void KeepReplacedMarks(FileReport first, FileReport second)
        {
            foreach (var part in second.Parts)
            {
                var before = first.Parts.FirstOrDefault(other => other.Group == part.Group && other.PartNumber == part.PartNumber);
                if (before != null && LibraryChecks.IsWritten(before))
                {
                    part.ReplacedFiles = before.ReplacedFiles;
                }
            }
        }

        /// <summary>A list that cannot be read is left as it is; the run then knows of no riffs saved before.</summary>
        private PartRegister LoadRegister()
        {
            try
            {
                var loaded = PartRegister.Load(settings.Output.OutputFolder, settings.Input.InputFolder, match: settings.Match);
                loaded.KeepsRepeatsInSongs = settings.Duplicates.Mode == DuplicateRemovalMode.Off;
                return loaded;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                isRegisterUnread = true;
                registerNotice = ErrorText.Describe(error, $"The list of saved riffs ({PartRegister.IndexFileName}) could not be read, so riffs saved before can be saved once more", ErrorText.TryAgainOrChooseFolder);
                return PartRegister.Empty(settings.Output.OutputFolder, settings.Input.InputFolder, settings.Match);
            }
        }

        /// <summary>The songs' files are saved by now, so a list that cannot be written only gives a notice.</summary>
        private void TrySavePartIndex()
        {
            // Saving over a list that was not read would lose all its lines.
            if (isRegisterUnread)
            {
                return;
            }

            try
            {
                SavePartIndex();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                registerNotice = ErrorText.Describe(error, $"The list of saved riffs ({PartRegister.IndexFileName}) could not be saved", ErrorText.TryAgainOrChooseFolder);
            }
        }

        private void StopForTheDisk(Exception error)
        {
            lock (gate)
            {
                if (stoppedBecause.Length == 0)
                {
                    stoppedBecause = ErrorText.Reason(error, ErrorText.TryAgainOrChooseFolder);
                }
            }

            stop!.Cancel();
        }

        /// <summary>Writes the list of saved riffs. With "Also across songs" off an existing list only loses the lines that are out of date.</summary>
        private void SavePartIndex()
        {
            if (previewOnly)
            {
                return;
            }

            if (register != null)
            {
                register.Save(settings.Output.OutputFolder, reports);
            }
            else if (File.Exists(PartRegister.IndexPath(settings.Output.OutputFolder)))
            {
                PartRegister.Load(settings.Output.OutputFolder).Save(settings.Output.OutputFolder, reports);
            }
        }

        /// <summary>
        /// The demo saves only the first songs by name (so the musician knows which ones). Damaged songs do not use the limit
        /// up, so the songs are processed in rounds of what is still left of it; the rest are Skipped with the reason, and the
        /// notice after the run names the full version. Preview looks at every song and marks the ones past the limit.
        /// </summary>
        private void ProcessSongs(List<string> files, long[] sizes)
        {
            var toProcess = Enumerable.Range(0, files.Count).Where(index => !notProcessed.Contains(index)).ToList();
            if (songLimit is not int limit)
            {
                ProcessAll(files, sizes, toProcess);
                return;
            }

            var byName = toProcess.OrderBy(index => reports[index].RelativePath, StringComparer.OrdinalIgnoreCase).ToList();
            if (previewOnly)
            {
                ProcessAll(files, sizes, byName);
                MarkSongsPastTheLimitInPreview(byName, limit);
                return;
            }

            // The songs past the limit are out of the time estimate until a round reaches them, so the bar moves sensibly.
            long workPastTheLimit = byName.Skip(limit).Sum(index => sizes[index]);
            estimator.ChangeTotalWork(-workPastTheLimit);
            int used = 0;
            int next = 0;
            while (used < limit && next < byName.Count)
            {
                var round = byName.Skip(next).Take(limit - used).ToList();
                if (next >= limit)
                {
                    estimator.ChangeTotalWork(round.Sum(index => sizes[index]));
                }

                ProcessAll(files, sizes, round);
                next += round.Count;
                // A stopped song keeps its place, as it would have been tried without the Stop; else the loop would go on to the last
                // song and none would be named as past the limit.
                used = PlacesUsed(byName.Take(next)) + byName.Take(next).Count(index => reports[index].Status == FileStatus.Cancelled);
            }

            LeaveOutSongs(byName.Skip(next).ToList(), limit);
        }

        /// <summary>
        /// Only a song that was saved, or whose files were there already, uses up the limit. A damaged or stopped song, or one
        /// that a filter or "nothing to save" left out, does not.
        /// </summary>
        private static bool UsesUpTheLimit(FileReport report) => LibraryChecks.HasSavedFiles(report);

        /// <summary>
        /// The places of the limit these songs take up. With "Skip same music" twins take one place together, and a twin of an
        /// earlier watch batch takes none: the check after the run takes the others out again.
        /// </summary>
        private int PlacesUsed(IEnumerable<int> indexes)
        {
            var earlierMusic = MusicSavedEarlier();
            return indexes.Select(index => reports[index]).Where(UsesUpTheLimit).Select(MusicKeyOf)
                .Distinct().Count(music => !earlierMusic.Contains(music));
        }

        /// <summary>What makes two songs one for the limit: their music with "Skip same music", else every song is its own.</summary>
        private string MusicKeyOf(FileReport report)
        {
            string fingerprint = report.Facts?.MusicFingerprint ?? "";
            return sameMusicClaims != null && fingerprint.Length > 0 ? fingerprint : report.RelativePath;
        }

        private HashSet<string> MusicSavedEarlier() =>
            LibraryChecks.SavedEarlierSongs(reports, watchSession?.SongsForComparison).Select(MusicKeyOf).ToHashSet();

        private void LeaveOutSongs(List<int> leftOut, int limit)
        {
            foreach (int index in leftOut)
            {
                reports[index].Status = FileStatus.Skipped;
                reports[index].Reason = OverTheLimitReason(limit);
                reports[index].LeftOutByLimit = true;
                notProcessed.Add(index);
            }

            leftOutByLimit = leftOut.Count;
            filesDone += leftOut.Count;
            if (leftOut.Count > 0)
            {
                log.Write($"Demo version: {Counts.Of(leftOut.Count, "song")} left out (at most {limit} per run).");
            }

            // log.txt holds only their number.
            SendSkippedLines(leftOut, listsInView: true);
        }

        /// <summary>Preview has looked at every song; the ones Process would not reach are marked, the rest stay "Ready".</summary>
        private void MarkSongsPastTheLimitInPreview(List<int> byName, int limit)
        {
            var taken = MusicSavedEarlier();
            int used = 0;
            foreach (int index in byName)
            {
                if (!UsesUpTheLimit(reports[index]))
                {
                    continue;
                }

                if (used < limit)
                {
                    used += taken.Add(MusicKeyOf(reports[index])) ? 1 : 0;
                    continue;
                }

                LeaveOutOfThePlan(reports[index], OverTheLimitReason(limit));
                leftOutByLimit++;
            }
        }

        /// <summary>The song keeps its parts, so the buyer sees how it would be cut, but none of them is planned or names a file.</summary>
        private static void LeaveOutOfThePlan(FileReport report, string reason)
        {
            report.Status = FileStatus.Skipped;
            report.Reason = reason;
            report.SongSheet = "";
            // A part left out as a repeat keeps its own reason: the full version leaves it out too.
            foreach (var part in report.Parts.Where(part => part.Status == FileStatus.Pending || part.Reason == PartWriter.ExistsReason))
            {
                part.Status = FileStatus.Skipped;
                part.Reason = reason;
                part.Outputs.Clear();
            }
        }

        /// <summary>
        /// Exact copies are never processed, so no song line comes for them later; the window's
        /// log names the first ones here with their reason (log.txt has them all).
        /// </summary>
        private void SendSongsSkippedBeforeTheRun() => SendSkippedLines(notProcessed.Order().ToList(), listsInView: previewOnly);

        /// <summary>Songs that were "Done" and then found to repeat other music (same music, same parts in other songs) are skipped.</summary>
        private void SendSongsSkippedAfterTheRun(FileStatus[] statusesBefore) =>
            SendSkippedLines(Enumerable.Range(0, reports.Length)
                .Where(index => statusesBefore[index] == FileStatus.Success && reports[index].Status == FileStatus.Skipped).ToList(), listsInView: previewOnly);

        /// <param name="listsInView">True where log.txt does not name the songs: the line then points to the Skipped view.</param>
        private void SendSkippedLines(List<int> skippedIndexes, bool listsInView)
        {
            foreach (int index in skippedIndexes.Take(MostSkippedLinesSent))
            {
                Send(null, $"Skipped: {reports[index].RelativePath} — {reports[index].Reason}", FileStatus.Skipped);
            }

            if (skippedIndexes.Count > MostSkippedLinesSent)
            {
                string where = listsInView ? "the Skipped view lists them all" : "see log.txt";
                Send(null, $"…and {Counts.Of(skippedIndexes.Count - MostSkippedLinesSent, "more song")} skipped ({where}).");
            }
        }

        private void ProcessAll(List<string> files, long[] sizes, List<int> indexes)
        {
            int degree = settings.Run.ParallelFiles ? SongsAtOnce() : 1;
            var options = new ParallelOptions { MaxDegreeOfParallelism = degree };
            var namer = new SongProcessor(settings, previewOnly, usedPaths, earlierNames: earlierNames, partMidiTwins: partMidiTwins);
            // The biggest files start first, so no long song is left running alone at the end while other cores
            // wait; NoBuffering hands out one group at a time. The report is still sorted by name.
            var groups = indexes
                .GroupBy(index => namer.NameGroupOf(files[index], reports[index].RelativePath), StringComparer.OrdinalIgnoreCase)
                .Select(group => group.OrderBy(index => songRanks[index]).ToList())
                .OrderByDescending(group => group.Max(index => sizes[index]))
                .ThenBy(group => files[group[0]], StringComparer.OrdinalIgnoreCase)
                .ToList();
            var partitioner = Partitioner.Create(groups, EnumerablePartitionerOptions.NoBuffering);
            Parallel.ForEach(partitioner, options, group => group.ForEach(index => ProcessUnlessStopped(index, sizes[index])));
        }

        private void ProcessUnlessStopped(int index, long size)
        {
            if (token.IsCancellationRequested)
            {
                reports[index].Status = FileStatus.Cancelled;
                reports[index].Reason = "Stopped before this song started.";
                reports[index].NeverBegun = true;
                return;
            }

            ProcessOne(index, size);
        }

        /// <summary>
        /// Songs worked on at the same time: every core but one (kept for the window and Windows) on PCs with more than
        /// two cores, and never more than half of the PC's memory allows.
        /// </summary>
        private static int SongsAtOnce()
        {
            int cores = Environment.ProcessorCount;
            int byCores = cores > 2 ? cores - 1 : cores;
            long memoryForSongs = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / 2;
            int byMemory = (int)Math.Max(1, memoryForSongs / MemoryPerSongBytes);
            return Math.Max(1, Math.Min(byCores, byMemory));
        }

        private void ProcessOne(int index, long size)
        {
            var report = reports[index];
            lock (gate)
            {
                currentFile = report.RelativePath;
            }

            var finished = CreateProcessor(index, OwnFilesOf(report.RelativePath)).Process(
                report.SourcePath, report.RelativePath, fraction => estimator.SetFileProgress(index, size, fraction), token);
            CarryOver(report, finished);
            SayWhichFilesAreKept(finished);
            reports[index] = finished;
            estimator.FinishFile(index, size);
            lock (gate)
            {
                filesDone++;
            }

            RecordEstimateCheckpoint();
            LogFinishedSong(finished, sendRows: true);
        }

        private SongProcessor CreateProcessor(int index, IReadOnlySet<string>? ownedPaths) =>
            new(settings, previewOnly, usedPaths, register, songRanks[index], ownedPaths, sameMusicClaims, NoteWrittenFor(reports[index]),
                IsUsersFile(), writeFile, StopForTheDisk, IsOtherSongsFile(reports[index].RelativePath), earlierNames,
                sameMusicRanks[index], partMidiTwins);

        private NoteWritten? NoteWrittenFor(FileReport report)
        {
            if (writtenList == null)
            {
                return null;
            }

            var namer = new SongProcessor(settings, previewOnly, usedPaths, earlierNames: earlierNames, partMidiTwins: partMidiTwins);
            string songName = namer.SongNameOf(report.SourcePath, report.RelativePath);
            return (path, bytes, bars) => writtenList.Add(path, bytes, report.RelativePath, bars, songName);
        }

        /// <summary>
        /// Made at the first written file, so a run that is cut off still has its list. A watch session keeps one report folder.
        /// </summary>
        private string EnsureReportFolder()
        {
            if (reportFolder.Length == 0)
            {
                reportFolder = watchSession?.EnsureReportFolder(settings.Output.OutputFolder, startedAt)
                    ?? ReportWriter.CreateReportFolder(settings.Output.OutputFolder, startedAt);
            }

            return reportFolder;
        }

        /// <summary>What was known of the song before it was processed. With "Keep" a processed song can still be a copy.</summary>
        private static void CarryOver(FileReport before, FileReport after)
        {
            after.IsPlan = before.IsPlan;
            after.ExactCopyOf = before.ExactCopyOf;
            after.IsNamedCopy = before.IsNamedCopy;
            after.HasEarlierResults = before.HasEarlierResults;
        }

        /// <param name="sendRows">False in the second pass: the window already has rows of this song until the run ends.</param>
        private void LogFinishedSong(FileReport finished, bool sendRows)
        {
            string line = $"{StatusWords.OfSong(finished)}: {finished.RelativePath}" + (finished.Reason.Length > 0 ? $" — {finished.Reason}" : "");
            // The raw error text is in the "Details" column of report.csv, not in the log.
            // A song skipped as the same music is logged after the run, when the file that holds that music is known.
            bool isLoggedLater = finished.Status == FileStatus.Skipped && finished.SameMusicAs.Length > 0;
            if (!isLoggedLater)
            {
                log.Write(line);
            }

            Send(null, line, finished.Status, sendRows ? finished : null);
        }

        private void RecordEstimateCheckpoint()
        {
            lock (gate)
            {
                double fraction = estimator.Fraction;
                if (nextCheckpoint >= EstimateCheckpoints.Length || fraction < EstimateCheckpoints[nextCheckpoint])
                {
                    return;
                }

                nextCheckpoint++;
                var left = estimator.EstimateTimeLeft();
                if (left == null)
                {
                    return;
                }

                var elapsed = clock();
                estimates.Add((fraction, elapsed, elapsed + left.Value));
                log.Write($"Time estimate at {fraction:P0} done: about {TimeEstimator.FormatDuration(left.Value)} left " +
                    $"(predicted total {TimeEstimator.FormatDuration(elapsed + left.Value)}).");
            }
        }

        /// <summary>True when every part the song lost to other songs was lost to songs that are no longer in the songs folder.</summary>
        private bool OnlyRepeatsGoneSongs(FileReport report)
        {
            var lost = report.Parts.Where(part => part.SkippedAcrossSongs).ToList();
            return report.Status == FileStatus.Skipped && lost.Count > 0
                && lost.All(part => !File.Exists(Path.Combine(settings.Input.InputFolder, PartRegister.SongPathOf(part.SameAs))));
        }

        private BatchResult Summarize()
        {
            var elapsed = clock();
            var result = new BatchResult
            {
                Files = [.. reports],
                CarriedKeys = [.. carriedKeys],
                Successful = reports.Count(report => report.Status == FileStatus.Success),
                Failed = reports.Count(report => report.Status == FileStatus.Failed),
                Skipped = reports.Count(report => report.Status == FileStatus.Skipped),
                Cancelled = reports.Count(report => report.Status == FileStatus.Cancelled),
                WasCancelled = token.IsCancellationRequested,
                StoppedBecause = stoppedBecause,
                Elapsed = elapsed,
                // A run of some songs only carries the look through the whole folder, so it says nothing about the speed of this PC.
                WorkPerSecond = onlyFiles == null ? TimeEstimator.SpeedOfMadeSongs(reports, songWork, elapsed) : null,
            };
            LogEstimateAccuracy(result.Elapsed, result.WasCancelled);
            // Songs picked again from a finished run were all found before; only a whole-folder run says what was left out.
            // Without a song, the notice about that says what to do with songs of other programs.
            AddNotices(result, unreadableFolders, onlyFiles == null ? notRead.Describe(withExportAdvice: result.Files.Count > 0) : "");
            if (leftOutByLimit > 0 && songLimit is int limit)
            {
                result.AddNotice(previewOnly ? DemoPreviewNotice(limit) : DemoRunNotice(result, limit), NoticeAction.Buy);
            }

            if (registerNotice.Length > 0)
            {
                result.Notices.Add(registerNotice);
            }

            if (register is { HasLinesOfOtherSettings: true })
            {
                result.Notices.Add(PartRegister.OtherSettingsNotice);
            }

            AddWatchLines(result);
            AddOldFileNotices(result);
            result.Notices.ForEach(log.Write);
            string doneWord = previewOnly ? "ready" : "done";
            log.Write($"Summary: {result.Successful} {doneWord}, {result.Failed} failed, {result.Skipped} skipped, " +
                $"{result.Cancelled} stopped. Total time {TimeEstimator.FormatDuration(result.Elapsed)}.");
            if (previewOnly || result.Files.Count == 0)
            {
                return result;
            }

            SaveReport(result);
            return result;
        }

        private bool WantsCatalog => SettingRules.WantsCatalog(settings.Library.WriteCatalog, settings.Output.Format);

        /// <summary>Watch folder: the songs whose own files were written over, and the old files of a changed song that were not written again.</summary>
        private void AddWatchLines(BatchResult result)
        {
            if (watchSession == null)
            {
                return;
            }

            AddGoneSongLines(result);
            foreach (FileReport file in result.Files)
            {
                if (file.CouldNotBeReadNow)
                {
                    file.Reason = ReadFailures.ForWatch(file.Reason);
                }

                if (file.ReplacedFiles)
                {
                    log.Write(WatchBatch.ReplacedLine(file.RelativePath));
                }

                // A file changed since it was written is already named on the song's row as kept.
                var oldFiles = watchSession.OldFilesNotWritten(file).Except(ChangedFilesOf(file.RelativePath), StringComparer.OrdinalIgnoreCase).ToList();
                if (oldFiles.Count > 0)
                {
                    result.Notices.Add(WatchBatch.OldFilesKeptLine(file.RelativePath, oldFiles.Count));
                    file.Warnings.Add($"Old files kept: {string.Join(" | ", oldFiles)}");
                }
            }
        }

        /// <summary>Watch folder: songs of the session whose song file is gone, while the files made from it are kept.</summary>
        private void AddGoneSongLines(BatchResult result)
        {
            var gone = watchSession!.SongsGone(settings.Input.InputFolder);
            if (gone.Count <= WatchBatch.MostGoneSongsNamed)
            {
                result.Notices.AddRange(gone.Select(song => WatchBatch.GoneSongLine(song.Song, song.Files)));
                return;
            }

            result.Notices.Add(WatchBatch.GoneSongsLine(gone.Count));
            foreach (var (song, files) in gone)
            {
                log.Write(WatchBatch.GoneSongLine(song, files));
            }
        }

        private static string FullVersionSentence() =>
            $"The full version ({ProductInfo.PriceText}) processes every song at once: {ProductInfo.StoreLink}";

        private bool IsCatalogOnly => settings.Output.Format == OutputFormat.CatalogOnly;

        private string DemoPreviewNotice(int limit)
        {
            string whatProcessDoes = IsCatalogOnly ? $"puts {limit} songs per run into the catalogue" : $"saves {limit} songs per run";
            return $"Demo version: Process {whatProcessDoes}. Preview shows all songs and marks the ones past the limit \"Over the Demo limit\". " +
                FullVersionSentence();
        }

        /// <summary>Says what was really saved, what was not, and how to go on (Process finds the saved songs as existing files).</summary>
        private string DemoRunNotice(BatchResult result, int limit)
        {
            int saved = result.Successful;
            string songs = saved == 1 ? "song" : "songs";
            var counts = new List<string> { IsCatalogOnly ? $"{saved} {songs} in the catalogue" : $"{saved} new {songs} saved" };
            int existing = result.Files.Count(file =>
                file.Status == FileStatus.Skipped && file.Parts.Any(part => part.Reason == PartWriter.ExistsReason));
            if (existing > 0)
            {
                counts.Add($"{existing} already in the save folder");
            }

            if (result.Failed > 0)
            {
                counts.Add($"{result.Failed} could not be made");
            }

            counts.Add($"{leftOutByLimit} not tried because of the Demo limit");
            // A catalogue run finishes no song: it writes no song files.
            string whichSongs = IsCatalogOnly ? "these songs" : "the finished songs";
            // Process is greyed while the folder is watched.
            string howToGoOn = watchSession == null
                ? $"To go on, move {whichSongs} out of the songs folder, {CommandLineNotices.RunAgainAdvice.App} "
                : $"To go on, press Stop, move {whichSongs} out of the songs folder, then press Process. ";
            return $"Demo version: {string.Join("; ", counts)} ({limit} songs per run). {howToGoOn}{FullVersionSentence()}";
        }

        private void SaveReport(BatchResult result)
        {
            try
            {
                // A watch session keeps one report folder with the newest row of every song; other runs make their own.
                result.ReportFolder = EnsureReportFolder();
                if (watchSession != null)
                {
                    watchSession.Add(result.Files, log.Lines);
                    watchSession.SaveReport(WantsCatalog);
                    return;
                }

                ReportWriter.Write(result.ReportFolder, result.Files, log.Lines);
                if (WantsCatalog)
                {
                    CatalogWriter.Write(result.ReportFolder, result.Files, result.WasCancelled && result.StoppedBecause.Length == 0);
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // The new files are already saved; a report that cannot be written must not hide the results.
                result.ReportFolder = "";
                result.IsReportUnsaved = true;
                result.Notices.Add(ErrorText.Describe(error, "The report could not be saved", ErrorText.TryAgainOrChooseFolder));
            }
        }

        /// <summary>Messages the musician would otherwise miss: songs skipped because their files exist, and stuck saves.</summary>
        private void AddNotices(BatchResult result, List<string> unreadableFolders, string notReadText)
        {
            result.UnreadableFolders = unreadableFolders;
            AddResultNotices(result, previewOnly, SettingRules.WritesSongFiles(settings.Output.Format));
            // Only a run of the whole songs folder knows every song's tuning.
            bool sawAllSongs = onlyFiles == null && watchSession == null && leftOutByLimit == 0 && !token.IsCancellationRequested;
            string tuningNotice = sawAllSongs
                ? new SongFilter(settings.Library).UnknownTuningNotice(
                    result.Files.Select(file => file.Facts).OfType<SongFacts>(), result.Files.Count(file => file.Facts == null && file.ExactCopyOf.Length == 0))
                : "";
            if (tuningNotice.Length > 0)
            {
                result.Notices.Add(tuningNotice);
            }

            if (unreadableFolders.Count > 0)
            {
                string names = string.Join(", ", unreadableFolders.Take(MostFoldersNamed));
                string elsewhere = previewOnly ? $" and {unreadableFolders.Count - MostFoldersNamed} more (see Log)" : " and more (see log.txt)";
                string more = unreadableFolders.Count > MostFoldersNamed ? elsewhere : "";
                result.Notices.Add(UnreadableFoldersNotice(unreadableFolders.Count, $"{names}{more}"));
            }

            result.Files.ForEach(file => file.KeepsUsersFiles = UsersFilesLeftAlone(file).Count > 0);
            string existingFiles = ExistingFilesSkips.Notice(result.Files);
            if (existingFiles.Length > 0)
            {
                result.AddNotice(existingFiles, NoticeAction.RunAgainAndReplace);
            }

            result.Files.ForEach(file => file.RepeatsOnlyGoneSongs = OnlyRepeatsGoneSongs(file));
            string noNewMusic = NoNewMusicNotice(result.Files);
            if (noNewMusic.Length > 0)
            {
                result.Notices.Add(noNewMusic);
            }

            if (notReadText.Length > 0)
            {
                result.Notices.Add(notReadText);
            }

            // A run of some songs only says nothing about the folder: its songs may have gone since they were picked.
            if (result.Files.Count == 0 && onlyFiles == null)
            {
                result.Notices.Add(NoSongsNotice.For(settings.Input, notRead));
            }

            string unclearKeys = UnclearKeyNotice(result.SongsNeedingKeyChoice.Count());
            if (unclearKeys.Length > 0)
            {
                result.AddNotice(unclearKeys, NoticeAction.ChooseKeys);
            }

            int stuck = TimeLimit.StuckCount;
            if (stuck > 0)
            {
                result.Notices.Add(StuckSavesNotice(stuck));
            }
        }

        /// <summary>The first notices after a run: songs that failed, a run that was stopped, and sheets that could not be made.</summary>
        private static void AddResultNotices(BatchResult result, bool previewOnly, bool writesSongFiles)
        {
            if (result.Failed > 0)
            {
                result.AddNotice(result.FailedNotice(), NoticeAction.ShowFailed);
            }

            if (result.StoppedBecause.Length > 0)
            {
                result.Files.Where(file => file.Status == FileStatus.Cancelled).ToList().ForEach(file => file.StoppedByDisk = true);
                result.Notices.Add(DiskStoppedNotice(result));
            }
            else if (result.WasCancelled && result.Cancelled > 0)
            {
                string stopped = RunSizeNotices.StoppedNotice(result, previewOnly);
                result.Notices.Add(writesSongFiles ? stopped : stopped.Replace(FilesStaySentence, "", StringComparison.Ordinal));
            }

            if (result.SheetsMissing > 0)
            {
                result.Notices.Add(MissingSheetsNotice(result.SheetsMissing));
            }
        }

        private void LogEstimateAccuracy(TimeSpan actual, bool wasCancelled)
        {
            if (wasCancelled && estimates.Count > 0)
            {
                // A stopped run never reaches its real end time, so comparing would report a false error.
                log.Write("Estimate checks skipped: the run was stopped early.");
                return;
            }

            foreach (var estimate in estimates)
            {
                double errorPercent = (estimate.PredictedTotal - actual).TotalSeconds / Math.Max(0.001, actual.TotalSeconds) * 100;
                string verdict = Math.Abs(errorPercent) <= 20 ? "within ±20%" : "outside ±20%";
                log.Write($"Estimate check at {estimate.Fraction:P0}: predicted {TimeEstimator.FormatDuration(estimate.PredictedTotal)}, " +
                    $"actual {TimeEstimator.FormatDuration(actual)} ({Math.Round(errorPercent):+0;-0;0}%, {verdict}).");
            }
        }

        /// <param name="finishedStatus">The status of the file that just finished, when this update is about one.</param>
        /// <param name="finishedFile">The report of that file, so the window can show its rows while the run goes on.</param>
        private void Send(string? timeTextOverride, string? logLine, FileStatus? finishedStatus = null, FileReport? finishedFile = null)
        {
            if (progress == null)
            {
                return;
            }

            BatchProgress snapshot;
            lock (gate)
            {
                TimeSpan? timeLeft = timeTextOverride == null && !token.IsCancellationRequested ? estimator.EstimateTimeLeft() : null;
                string timeText = timeTextOverride ?? (token.IsCancellationRequested
                    ? "Stopping after the current part…"
                    : TimeEstimator.TimeLeftText(timeLeft));
                snapshot = new BatchProgress(
                    filesDone,
                    reports.Length,
                    currentFile,
                    reports.Count(report => report.Status == FileStatus.Success),
                    reports.Count(report => report.Status == FileStatus.Failed),
                    reports.Count(report => report.Status == FileStatus.Skipped),
                    estimator.Fraction,
                    clock(),
                    timeText,
                    logLine,
                    token.IsCancellationRequested,
                    finishedStatus,
                    finishedFile,
                    timeLeft);
            }

            progress.Report(snapshot);
        }
    }
}
