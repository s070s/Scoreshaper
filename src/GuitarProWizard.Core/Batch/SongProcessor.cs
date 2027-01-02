using System.Text.RegularExpressions;
using AlphaTab.Model;
using GuitarProWizard.Core.Audio;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Duplicates;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Help;
using GuitarProWizard.Core.Library;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Midi;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Sheets;
using GuitarProWizard.Core.Splitting;
using GuitarProWizard.Core.Tracks;
using GuitarProWizard.Core.Validation;

namespace GuitarProWizard.Core.Batch;

/// <summary>Runs the whole pipeline for one source file (spec section 11) and returns its report.</summary>
public sealed partial class SongProcessor
{
    private const double LoadShare = 0.10;
    private const double AnalyzeShare = 0.30;
    private const double WriteShare = 0.60;

    private readonly WizardSettings settings;
    private readonly bool previewOnly;
    private readonly ISet<string> usedPaths;
    private readonly SongFilter filter;
    private readonly PartRegister? register;
    private readonly int songOrder;
    private readonly SameMusicClaims? sameMusic;
    private readonly IReadOnlySet<string>? ownedPaths;
    private readonly NoteWritten? noteWritten;
    private readonly Func<string, bool>? isUsersFile;
    private readonly Action<string, byte[]>? writeFile;
    private readonly Action<Exception>? stopRun;
    private readonly Func<string, bool>? isOtherSongs;
    private readonly EarlierSongNames? earlierNames;
    private bool isDiskGone;
    private readonly Lazy<PartMidiTwins> partMidiTwins;
    private readonly int sameMusicOrder;
    private OutputName? songSheetName;
    private bool isFromMidi;

    /// <param name="register">With "Also across songs": the run's part register.</param>
    /// <param name="songOrder">The song's place in the order in which songs give way to each other (see <see cref="SongOrder"/>).</param>
    /// <param name="sameMusic">With "Skip same music": the run's claims, so a song whose music is taken is skipped before it is written.</param>
    /// <param name="sameMusicOrder">The song's place among whole songs with the same music; null = <paramref name="songOrder"/>.</param>
    /// <param name="ownedPaths">Files this song made earlier in the watch session; they are written over (see FileNamer).</param>
    /// <param name="isOtherSongs">True for a file that a report names for another song, so its name is taken (see FileNamer).</param>
    /// <param name="partMidiTwins">The run's own, so the reports of a results folder are read once and not for each song.</param>
    public SongProcessor(
        WizardSettings settings, bool previewOnly, ISet<string> usedPaths, PartRegister? register = null, int songOrder = 0,
        IReadOnlySet<string>? ownedPaths = null, SameMusicClaims? sameMusic = null, NoteWritten? noteWritten = null,
        Func<string, bool>? isUsersFile = null, Action<string, byte[]>? writeFile = null, Action<Exception>? stopRun = null,
        Func<string, bool>? isOtherSongs = null, EarlierSongNames? earlierNames = null, int? sameMusicOrder = null,
        Lazy<PartMidiTwins>? partMidiTwins = null)
    {
        this.partMidiTwins = partMidiTwins ?? new Lazy<PartMidiTwins>(() => PartMidiTwins.Of(settings.Input));
        this.sameMusicOrder = sameMusicOrder ?? songOrder;
        this.earlierNames = earlierNames;
        this.isOtherSongs = isOtherSongs;
        this.writeFile = writeFile;
        this.stopRun = stopRun;
        this.isUsersFile = isUsersFile;
        this.noteWritten = noteWritten;
        this.ownedPaths = ownedPaths;
        this.settings = settings;
        this.previewOnly = previewOnly;
        this.usedPaths = usedPaths;
        this.register = register;
        this.songOrder = songOrder;
        this.sameMusic = sameMusic;
        filter = new SongFilter(settings.Library);
    }

    /// <summary>Ends the reason of a song that failed because a note cannot be played after the change.</summary>
    private const string NothingWrittenText = "Nothing was written for this song.";

    private const string TooDeepFolderReason =
        "The save folder is too deep: the file's path would be longer than 259 characters. Choose a shorter save folder.";

    public const string CatalogOnlyReason = "Described in the catalog (no song files are written).";

    /// <summary>The same in a Preview, which writes no catalogue either.</summary>
    public const string PlannedCatalogReason = "Will be in the catalogue (no song files are written).";

    public FileReport Process(string sourcePath, string relativePath, Action<double> reportProgress, CancellationToken token)
    {
        var report = new FileReport { SourcePath = sourcePath, RelativePath = relativePath, Status = FileStatus.Processing };
        var timer = RunClock.StartTimer();
        try
        {
            ProcessSong(report, reportProgress, token);
        }
        catch (TrackOperationException error) when (error.LeavesNoTracks)
        {
            Skip(report, $"{error.Message} Nothing to save for this song.");
        }
        catch (TrackOperationException error)
        {
            Fail(report, error.Message);
        }
        catch (PlanException error)
        {
            Fail(report, error.Message);
        }
        catch (PitchException error)
        {
            Fail(report, error.Message);
        }
        catch (InvalidDataException error)
        {
            // A clear reason from our own checks or writers (for example a note the Guitar Pro writer cannot save).
            Fail(report, error.Message);
            AddRawText(report, error, report.Reason);
        }
        catch (Exception error)
        {
            Fail(report, ReadFailures.Unexpected(SaveProblemLog(error, report.RelativePath)));
            AddRawText(report, error, report.Reason);
        }

        report.TimeTaken = timer();
        return report;
    }

    /// <summary>
    /// The library's own sentence goes to the "Details" column of report.csv, for support. The stack trace is never
    /// put into log.txt; an unexpected problem gets a problem log of its own (see <see cref="SaveProblemLog"/>).
    /// </summary>
    private static void AddRawText(FileReport report, Exception error, string shownReason, string prefix = "")
    {
        string raw = error.GetBaseException().Message;
        if (raw != shownReason)
        {
            report.Details.Add(prefix + raw);
        }
    }

    /// <summary>Saves the stack trace in the problem logs folder; returns the log's path, or "" when it could not be saved.</summary>
    private static string SaveProblemLog(Exception error, string where) => CrashLog.Write(error, $"song {where}");

    private void ProcessSong(FileReport report, Action<double> reportProgress, CancellationToken token)
    {
        var song = LoadSong(report);
        if (song == null)
        {
            return;
        }

        reportProgress(LoadShare);
        report.Warnings.AddRange(SoundRemarkWarnings(song.Score, settings.Tracks));
        var outputTracks = KeptTracks.Select(song.Score, TrackRule.Parse(settings.Tracks.KeepTracks));
        if (outputTracks.Count == 0)
        {
            // For example "Drums only" on a song without drums: nothing to save, which is not an error.
            Skip(report, "No track matches the \"Keep tracks\" rule, so there is nothing to save.");
            return;
        }

        var groups = OutputFileGroups.Build(song.Score, outputTracks, settings.Tracks.OutputFiles);
        if (settings.Tracks.OutputFiles == OutputFilesMode.OnePerTrack)
        {
            // All tracks, also those that are not kept: the list of saved riffs asks which names the song still has.
            var allTracks = OutputFileGroups.Build(song.Score, AllTracks(song.Score), OutputFilesMode.OnePerTrack);
            report.TrackNames = allTracks.Select(group => group.Name).ToList();
        }

        var songBook = StartSongBook(report);
        if (settings.Split.Method == SplitMethod.EveryNBeats)
        {
            CutAndWriteGroupByGroup(report, song, groups, reportProgress, songBook, token);
        }
        else
        {
            var sections = SongPlanner.FindSharedSections(song.Score, song.Pool, groups, settings);
            var jobs = groups.Select(group => new PlannedJob(
                song, SongPlanner.Plan(song.Score, song.Pool, group, settings, sharedSections: sections))).ToList();
            jobs.ForEach(planned => ApplyLaterChanges(planned.Song, planned.Job));
            reportProgress(LoadShare + AnalyzeShare);
            PrepareSourceIfBarsRepeat(song, jobs.Select(job => job.Job).ToList());
            WriteJobs(report, jobs, reportProgress, songBook, token);
        }

        WriteSongSheet(report, song, songBook);
        report.Status = OverallStatus(report);
    }

    /// <summary>"One PDF per song" is on and PDF sheets are made (a Preview names the song's PDF but writes nothing).</summary>
    private bool WantsSongSheet => settings.Sheets.MakeSheets && settings.Sheets.OnePdfPerSong && settings.Output.Format != OutputFormat.CatalogOnly;

    /// <summary>
    /// The book that collects the song's sheets, or null when there is no song PDF to make: the option is off, or the
    /// song's PDF is already there and "If file exists" is Skip (it is kept, so no sheet is drawn for it again).
    /// </summary>
    private SongSheetBook? StartSongBook(FileReport report)
    {
        if (!WantsSongSheet)
        {
            return null;
        }

        string plannedPath = PlannedSongSheetPath(report);
        report.PlannedSongSheet = plannedPath;
        // Taken now, also when the file is left alone: a later song with the same cut name then gets its own number.
        songSheetName = FileNamer.NameOutputs([plannedPath], settings.Output.IfFileExists, usedPaths, ownedPaths, isUsersFile, isOtherSongs)[0];
        var name = songSheetName;
        report.ReservedNames.Add(name.Path);
        if (!name.IsSkipped)
        {
            return new SongSheetBook();
        }

        report.PlannedSongSheet = name.Path;
        report.SongSheet = PartWriter.SkippedOutputText(name.Path);
        return null;
    }

    /// <summary>
    /// The song's one PDF with every part. A song with a failed or stopped part gets none (the song is not complete);
    /// a part whose sheet could not be made is left out and named on the PDF's first page.
    /// </summary>
    private void WriteSongSheet(FileReport report, LoadedSong song, SongSheetBook? songBook)
    {
        bool complete = report.Parts.All(part => part.Status is not (FileStatus.Failed or FileStatus.Cancelled));
        if (songBook == null || !report.Parts.Any(part => part.Status is FileStatus.Success or FileStatus.Pending or FileStatus.Skipped))
        {
            return;
        }

        if (!complete)
        {
            report.Warnings.Add("The PDF for the whole song was not made, because not every part could be made.");
            return;
        }

        if (!previewOnly && !songBook.HasSheets)
        {
            // Parts left out before they are written start no sheet; only a part whose sheet failed is worth a word.
            if (songBook.HasParts)
            {
                report.Warnings.Add("The PDF for the whole song was not made: no part's sheet could be made.");
            }

            return;
        }

        // A book is only there when StartSongBook took a name that is to be written.
        string finalPath = songSheetName!.Path;

        if (previewOnly)
        {
            report.SongSheet = finalPath;
            return;
        }

        string problem;
        try
        {
            var sheet = songBook.Make(settings.Sheets, SongTitleOf(report, song));
            problem = new PartWriter(settings, usedPaths, ownedPaths, noteWritten, writeFile: writeFile).WriteSongSheet(finalPath, sheet);
        }
        catch (Exception error) when (PartWriter.IsOnlyTheSheetsProblem(error))
        {
            problem = ErrorText.Reason(error, ErrorText.TryAgainOrSupport);
        }
        catch (Exception error) when (ErrorText.IsFullDiskOrMissingDrive(error))
        {
            problem = ErrorText.Reason(error, ErrorText.TryAgainOrChooseFolder);
            StopTheRun(error);
        }

        if (problem.Length > 0)
        {
            report.Warnings.Add($"The PDF for the whole song was not made: {problem}");
            return;
        }

        report.SongSheet = finalPath;
    }

    /// <summary>The song's PDF: "Song name - sheets.pdf" in the song's folder (the save folder when there is no folder per song).</summary>
    private string PlannedSongSheetPath(FileReport report)
    {
        string songName = SongNameOf(report.SourcePath, report.RelativePath);
        string folder = OutputFolderFor(report.RelativePath, songName, "", "");
        string fileName = FileNamer.FitFileName(folder, FileNamer.SafeName(songName), SongSheetBook.NameEnding + Sheets.SheetWriter.Extension);
        string path = Path.Combine(folder, fileName + SongSheetBook.NameEnding + Sheets.SheetWriter.Extension);
        CheckPathLength(path);
        return path;
    }

    /// <summary>.NET writes longer paths without an error, but other programs and the Recycle Bin cannot take them.</summary>
    private static void CheckPathLength(string path)
    {
        if (DragMidi.IsTooLong(path))
        {
            throw new PlanException(TooDeepFolderReason);
        }
    }

    /// <summary>Every name of every part is looked at before the first file is written, so a song that fails for one writes nothing.</summary>
    private void CheckPathLengths(FileReport report, List<PlannedJob> jobs)
    {
        foreach (var (song, job) in jobs)
        {
            foreach (var part in job.Parts.Where(part => !part.IsDropped))
            {
                PlanOutputs(report, song, job, part, DescribePart(song, job, part));
            }
        }
    }

    /// <summary>
    /// Every N beats: each track group is cut on its own copy (so only its own notes can stop a cut), then planned and
    /// written before the next copy is loaded, so only one cut copy is in memory at a time.
    /// </summary>
    private void CutAndWriteGroupByGroup(
        FileReport report, LoadedSong song, IReadOnlyList<TrackGroup> groups, Action<double> reportProgress, SongSheetBook? songBook,
        CancellationToken token)
    {
        if (groups.Count > 1)
        {
            // Later copies come from the snapshot, which must be made before the first cut changes the song.
            _ = song.Source.Bytes;
        }

        for (int index = 0; index < groups.Count; index++)
        {
            var score = index == 0 ? song.Score : song.Source.LoadFresh();
            // A fresh copy has no marks of the tracks chosen in the song as it was loaded.
            KeptTracks.CopyMarks(song.Score, score);
            var groupSong = CutIntoBeats(report, song, score, groups[index], groups.Count > 1);
            var job = SongPlanner.Plan(groupSong.Score, groupSong.Pool, groups[index], settings, groupSong.ComparingMusic);
            PrepareSourceIfBarsRepeat(groupSong, [job]);
            ApplyLaterChanges(groupSong, job);
            int groupIndex = index;
            WriteJobs(report, [new PlannedJob(groupSong, job)], fraction => reportProgress((groupIndex + fraction) / groups.Count), songBook, token);
        }
    }

    private sealed record PlannedJob(LoadedSong Song, SongJob Job);

    /// <summary>
    /// A bar used twice needs a second copy, which must be exported before building moves bars away. A "repeat the
    /// previous bar" sign can use the bar before it once more.
    /// </summary>
    private static void PrepareSourceIfBarsRepeat(LoadedSong song, List<SongJob> jobs)
    {
        var usedBars = new HashSet<int>();
        bool repeats = jobs.SelectMany(job => job.Parts).Where(part => !part.IsDropped)
            .SelectMany(part => part.Bars).Any(bar => !usedBars.Add(bar));
        bool hasRepeatBarSigns = jobs.Any(job => song.Pool.HasRepeatBarSigns(job.Group.TrackIndexes));
        if (repeats || hasRepeatBarSigns || jobs.Count > 1)
        {
            song.Pool.PrepareMoreCopies();
        }
    }

    private LoadedSong? LoadSong(FileReport report)
    {
        LoadedSong song;
        try
        {
            // Only the check entry of the file is read here, so a song waiting to be checked costs almost nothing to leave out.
            string needsChecking = AudioCheckFile.SkipReason(report.SourcePath);
            if (needsChecking.Length > 0)
            {
                Skip(report, needsChecking);
                return null;
            }

            song = ReadSong(report);
        }
        catch (Exception error)
        {
            Fail(report, ReadFailures.DescribeAndLog(error, report.SourcePath, report.RelativePath));
            AddRawText(report, error, report.Reason);
            report.CouldNotBeReadNow = ReadFailures.IsCannotReadNow(error);
            return null;
        }

        report.Facts = SongFacts.Read(song.Score);
        string filteredOut = filter.Check(report.Facts);
        if (filteredOut.Length > 0)
        {
            Skip(report, filteredOut);
            return null;
        }

        string? sameMusicAs = sameMusic?.Claim(report.Facts.MusicFingerprint, sameMusicOrder, report.RelativePath, report.SourcePath);
        if (sameMusicAs != null)
        {
            report.SameMusicAs = sameMusicAs;
            Skip(report, LibraryChecks.SameMusicReason(sameMusicAs, ""));
            return null;
        }

        if (settings.Output.Format == OutputFormat.CatalogOnly)
        {
            report.Status = FileStatus.Success;
            report.Reason = previewOnly ? PlannedCatalogReason : CatalogOnlyReason;
            return null;
        }

        // Parts are built from the bars and tracks only, so a recording inside the song stays behind.
        if (song.Score.BackingTrack?.RawAudioFile != null)
        {
            report.Warnings.Add("The parts do not hold the song's audio track.");
        }

        if (OutputFormats.ExtensionsFor(settings.Output.Format).Contains(GuitarProWriter.Extension))
        {
            report.Warnings.AddRange(GuitarProLimits.WarningsFor(song.Score));
            // Said once here for the song; its parts round the same notes when their files are written.
            string loudness = NotePerformanceRounding.RunSentence(song.Score, isFromMidi, settings.Keep.Dynamics);
            if (loudness.Length > 0)
            {
                report.Warnings.Add(loudness);
            }
        }

        // Before the pitch step, which turns some natural harmonics into artificial ones.
        if (!settings.Keep.PlayingTechniques)
        {
            song = TakeOutHarmonics(report, song);
        }

        var changed = ChangePitch(report, song);
        if (changed == null)
        {
            return null;
        }

        song = changed;
        if (settings.Split.WriteOutRepeats)
        {
            var written = RepeatWriter.WriteOut(song.Pool);
            report.Warnings.AddRange(written.Warnings);
            song = new LoadedSong(written.Source, written.Score, written.OriginalBars);
        }

        // Here the tracks still have the names they were loaded with, which the Keep tracks rule names.
        report.Warnings.AddRange(KeptTracks.NotFoundNotes(song.Score, TrackRule.Parse(settings.Tracks.KeepTracks)));
        var prepared = ApplyBeforeSplitOperations(report, song);
        NoteUnmatchedSearchTracks(report, prepared);
        return prepared;
    }

    private void NoteUnmatchedSearchTracks(FileReport report, LoadedSong song)
    {
        bool isAsked = settings.Tracks.AnalysisMode == AnalysisTracksMode.TrackRule && settings.Split.Method != SplitMethod.WholeSong;
        if (isAsked && KeptTracks.SelectForSearch(song.Score, TrackRule.Parse(settings.Tracks.AnalysisRule)).Count == 0)
        {
            report.Warnings.Add("No track matches \"These tracks\", so repeats were looked for in the saved tracks.");
        }
    }

    /// <summary>The song without harmonics and trills (see OptionalContentFilter), saved and opened again when that changed it.</summary>
    private static LoadedSong TakeOutHarmonics(FileReport report, LoadedSong song)
    {
        if (!OptionalContentFilter.TakeOutHarmonicsAndTrills(song.Score, report.Warnings))
        {
            return song;
        }

        ScoreCopier.ForgetSourceBytes(song.Score);
        byte[] bytes = ScoreCopier.SnapshotBytes(song.Score);
        var changed = ScoreCopier.LoadBytes(bytes);
        ScoreCopier.RememberSourceBytes(changed, bytes);
        return new LoadedSong(new ScoreSource(bytes), changed, song.OriginalBars);
    }

    /// <summary>
    /// Transposes, moves to a key or retunes the song (spec "Pitch"), then saves and re-opens it and checks every note
    /// against the plan, so a song is only written when each pitch is exactly right. Only the saved tracks have to fit. Null = the song stops here
    /// (failed, or waiting for a key choice).
    /// </summary>
    private LoadedSong? ChangePitch(FileReport report, LoadedSong song)
    {
        var key = report.Facts!.Key;
        var planned = PitchPlanner.Plan(song.Score, key, settings.Pitch, KeyChoiceFor(report), UnsavedTracks.Find(song.Score, settings.Tracks));
        report.Warnings.AddRange(planned.Warnings);
        if (planned.NeedsKeyChoice.Length > 0)
        {
            report.NeedsKeyChoice = true;
            Skip(report, planned.NeedsKeyChoice);
            return null;
        }

        var plan = planned.Plan;
        if (!plan.ChangesAnything)
        {
            return song;
        }

        var oldTunings = TuningNamesByStaff(song.Score);
        var verifier = PitchVerifier.Before(song.Score, plan);
        try
        {
            report.Warnings.AddRange(Repitcher.Apply(song.Score, plan));
        }
        catch (PitchException firstError) when (CanMoveTheOtherWay(plan))
        {
            // "Nearest" moves the shorter way; when a note does not fit that way, the song tries the other way to the
            // same key. A failed change leaves the song untouched, so it can simply be tried again.
            int firstSemitones = plan.Semitones;
            plan = OtherWay(plan, song.Score);
            verifier = PitchVerifier.Before(song.Score, plan);
            try
            {
                report.Warnings.AddRange(Repitcher.Apply(song.Score, plan));
            }
            catch (PitchException secondError)
            {
                throw new PitchException($"Neither way fits. Moving {MoveText(firstSemitones)}: {firstError.Message} " +
                    $"Moving {MoveText(plan.Semitones)}: {secondError.Message} {NothingWrittenText} Try another target key or tuning.");
            }

            report.Warnings.Add($"The shorter move did not fit ({firstError.Message.TrimEnd('.')}), so the song moved the other way.");
        }
        catch (PitchException error)
        {
            string nextStep = plan.Semitones == 0 ? "Try another tuning." : "Try a smaller move or the other direction.";
            throw new PitchException($"{error.Message} {NothingWrittenText} {nextStep}");
        }

        ScoreCopier.ForgetSourceBytes(song.Score);
        byte[] bytes = ScoreCopier.SnapshotBytes(song.Score);
        var changed = ScoreCopier.LoadBytes(bytes);
        string problem = verifier.Check(changed);
        if (problem.Length > 0)
        {
            Fail(report, problem);
            return null;
        }

        ScoreCopier.RememberSourceBytes(changed, bytes);
        DescribePitchChange(report, plan, changed, oldTunings);
        return new LoadedSong(new ScoreSource(bytes), changed, song.OriginalBars);
    }

    private bool CanMoveTheOtherWay(PitchPlan plan) =>
        settings.Pitch.Mode == TransposeMode.ToKey && settings.Pitch.Direction == TransposeDirection.Nearest && plan.Semitones != 0;

    /// <summary>The same move to the same key, the other way round; the tunings that move with the song follow the new direction.</summary>
    private PitchPlan OtherWay(PitchPlan plan, Score score)
    {
        int semitones = plan.Semitones > 0 ? plan.Semitones - MusicLimits.SemitonesPerOctave : plan.Semitones + MusicLimits.SemitonesPerOctave;
        var tunings = PitchPlanner.PlanRetune(score, settings.Pitch, semitones, plan.UnsavedTracks, []);
        return new PitchPlan
        {
            Semitones = semitones,
            NewTunings = tunings,
            UnsavedTracks = plan.UnsavedTracks,
            FromKey = plan.FromKey,
            ToKey = plan.ToKey,
            IsKeyAsked = plan.IsKeyAsked,
        };
    }

    private static Dictionary<(int Track, int Staff), string> TuningNamesByStaff(Score score)
    {
        var names = new Dictionary<(int Track, int Staff), string>();
        for (int trackIndex = 0; trackIndex < score.Tracks.Count; trackIndex++)
        {
            var track = score.Tracks[trackIndex];
            foreach (var (staff, staffIndex) in track.Staves.Select((staff, index) => (staff, index)).Where(entry => entry.staff.IsStringed))
            {
                names[(trackIndex, staffIndex)] = Tunings.NameOf(Tunings.LowToHigh(staff), Tunings.IsBass(track));
            }
        }

        return names;
    }

    private static void DescribePitchChange(FileReport report, PitchPlan plan, Score changed, Dictionary<(int Track, int Staff), string> oldTunings)
    {
        if (plan.Semitones != 0)
        {
            report.KeyAfter = plan.ToKey?.Text ?? "";
            report.KeyBefore = plan.FromKey?.Text ?? "";
            report.MovedWithUnclearKey = plan.ToKey == null && report.Facts?.Key.IsUnclear == true;
            report.Changes.Add($"Moved {MoveText(plan.Semitones)}");
        }

        // The strings of a piano or singer that go with the song are no retuning the musician asked for or has to do.
        var retuned = plan.NewTunings.Where(pair => !pair.Value.GoesWithSong).Select(pair => pair.Key).Order().ToList();
        if (retuned.Count > 0)
        {
            report.TuningsAfter = SongFacts.TuningTracks(changed).Select(SongFacts.TuningName).Distinct().ToList();
        }

        var lines = new List<string>();
        foreach (var place in retuned)
        {
            var track = changed.Tracks[place.Track];
            string newTuning = Tunings.NameOf(Tunings.LowToHigh(track.Staves[place.Staff]), Tunings.IsBass(track));
            if (newTuning != oldTunings[place])
            {
                // The buyer's own wording for the tuning ("Drop D" stays "Drop D" on a 7-string), not the name of its lowest string.
                string newTuningText = Tunings.RetuneName(plan.NewTunings[place].LowToHigh, Tunings.IsBass(track));
                lines.Add($"{ShownTrackNames.Of(track)}: {oldTunings[place]} → {newTuningText}");
            }
        }

        // Two staves of a track with the same tunings are one line.
        report.Changes.AddRange(lines.Distinct());
    }

    /// <summary>"up 1 semitone", "down 5 semitones".</summary>
    private static string MoveText(int semitones)
    {
        string unit = Math.Abs(semitones) == 1 ? "semitone" : "semitones";
        return $"{(semitones > 0 ? "up" : "down")} {Math.Abs(semitones)} {unit}";
    }

    /// <summary>The key picked for this song with Choose keys in the results, or "" (also when the song file changed since).</summary>
    private string KeyChoiceFor(FileReport report)
    {
        return KeyChoice.Find(settings.Input.KeyChoices, report.RelativePath, report.SourcePath)?.Key ?? "";
    }

    private LoadedSong ApplyBeforeSplitOperations(FileReport report, LoadedSong song)
    {
        bool hasBeforeSplit = settings.Tracks.Operations.Any(operation => operation.When == OperationTiming.BeforeSplit);
        if (!hasBeforeSplit)
        {
            return song;
        }

        // Keep tracks names tracks of the song as it was loaded: they are marked before the changes, which may rename or remove tracks.
        var changed = song.Source.LoadFresh();
        KeptTracks.Mark(changed, TrackRule.Parse(settings.Tracks.KeepTracks).Select(song.Score));
        if (settings.Tracks.AnalysisMode == AnalysisTracksMode.TrackRule)
        {
            KeptTracks.MarkForSearch(changed, TrackRule.Parse(settings.Tracks.AnalysisRule).Select(song.Score));
        }

        var songBars = song.OriginalBars.Select(bar => bar + 1).ToList();
        report.Warnings.AddRange(TrackOperationRunner.Apply(changed, settings.Tracks.Operations, OperationTiming.BeforeSplit, songBars));
        // The snapshot (a slow export) is only made when a bar is used twice; see PrepareSourceIfBarsRepeat.
        var changedSource = ScoreSource.SnapshotOf(changed);
        return new LoadedSong(changedSource, changed, song.OriginalBars);
    }

    /// <summary>Every N beats: each bar of this copy becomes short bars of N beats (see BeatChunker), which the splitter then parts.</summary>
    private LoadedSong CutIntoBeats(FileReport report, LoadedSong song, Score score, TrackGroup group, bool nameTheGroup)
    {
        // Read before the cut, which empties the tracks that are not written.
        var wholeBarMusic = SongPlanner.ReadComparingMusic(score, group, settings);
        var chunked = BeatChunker.Cut(score, settings.Split.BeatsPerPart, group.TrackIndexes);
        string prefix = nameTheGroup ? $"{group.Name}: " : "";
        report.Warnings.AddRange(chunked.Warnings.Select(warning => prefix + warning));
        ScoreCopier.ForgetSourceBytes(score);
        var originalBars = chunked.Chunks.Select(chunk => song.OriginalBars[chunk.OriginalBar]).ToList();
        var labels = chunked.Chunks.Select(chunk => chunk.Label).ToList();
        var meters = score.MasterBars.Select(bar => ((int)bar.TimeSignatureNumerator, (int)bar.TimeSignatureDenominator)).ToList();
        var comparingMusic = wholeBarMusic is null ? null : PieceMusic.ShareOut(wholeBarMusic, chunked.Chunks, meters);
        return new LoadedSong(ScoreSource.SnapshotOf(score), score, originalBars, labels) { ComparingMusic = comparingMusic };
    }

    private LoadedSong ReadSong(FileReport report)
    {
        byte[] bytes = ScoreReader.ReadSongFile(report.SourcePath);
        isFromMidi = MidiImporter.IsMidi(bytes);
        var score = ReadScore(bytes, report.Warnings, out bool changedOnLoad);
        // Only a run says this: the Editor, which reads with ReadScore too, marks these bars.
        report.Warnings.AddRange(OutputValidator.LongBarWarnings(score));
        if (!settings.Keep.Lyrics)
        {
            report.Warnings.Remove(OldSongWords.Warning);
        }

        if (changedOnLoad)
        {
            // A converted MIDI song or a song with fixed tempos differs from its file, so copies of bars must come
            // from the song itself; its Guitar Pro bytes (a slow export) are only made if a copy is needed.
            return new LoadedSong(ScoreSource.SnapshotOf(score), score, AllBars(score));
        }

        ScoreCopier.RememberSourceBytes(score, bytes);
        return new LoadedSong(new ScoreSource(bytes), score, AllBars(score));
    }

    /// <summary>
    /// Reads a song file the way every run does: MIDI files are converted, others are checked for safe nesting, and
    /// broken tempo marks are removed. changedOnLoad = the song no longer equals the file's bytes.
    /// </summary>
    /// <param name="warnsOfNoteRange">False leaves out the sentences about high frets and pitches: nothing is lost by them.</param>
    public static Score ReadScore(byte[] bytes, List<string> warnings, out bool changedOnLoad, bool warnsOfNoteRange = true)
    {
        if (MidiImporter.IsMidi(bytes))
        {
            changedOnLoad = true;
            var converted = MidiImporter.ToScore(bytes, warnings);
            if (warnsOfNoteRange)
            {
                warnings.AddRange(OutputValidator.NoteRangeWarnings(converted));
            }

            WarnAboutSharedSounds(converted, warnings);
            return converted;
        }

        NestingGuard.Check(bytes);
        var score = ScoreReader.Load(bytes, warnings);
        if (MusicXmlFile.EndsEarly(bytes))
        {
            warnings.Add(ReadFailures.MusicXmlEndsEarly);
        }

        var tempoWarnings = TempoFixer.RemoveBrokenTempos(score);
        warnings.AddRange(tempoWarnings);
        warnings.AddRange(OldLyricsFixer.WarningsFor(score));
        warnings.AddRange(DrumKitFixer.WarningsFor(score));
        if (OldSongWords.Of(bytes, OldTextCodePage.OfThisPc).Length > 0 || GpifSongWords.HasMovedWords(score))
        {
            warnings.Add(OldSongWords.Warning);
        }

        warnings.AddRange(MusicXmlSoundNameFixer.WarningsFor(score));
        warnings.AddRange(LaterPickupFixer.WarningsFor(score));
        warnings.AddRange(MusicXmlTrillFixer.WarningsFor(score));
        warnings.AddRange(MusicXmlBarLengthFixer.WarningsFor(score));
        warnings.AddRange(MixedDrumTrackSplitter.WarningsFor(score));
        warnings.AddRange(MissingStringsFixer.WarningsFor(score));
        warnings.AddRange(GuitarProFileLosses.PartialCapoWarnings(bytes));
        warnings.AddRange(HiddenNoteFixer.WarningsFor(score));
        warnings.AddRange(MusicXmlLostMarks.WarningsFor(bytes));
        warnings.AddRange(MusicXmlChordPlaceFixer.WarningsFor(score));
        if (warnsOfNoteRange)
        {
            warnings.AddRange(OutputValidator.NoteRangeWarnings(score));
        }

        WarnAboutSharedSounds(score, warnings);
        changedOnLoad = tempoWarnings.Count > 0;
        return score;
    }

    private static void WarnAboutSharedSounds(Score score, List<string> warnings)
    {
        if (ChannelFixer.SharesSound(score))
        {
            warnings.Add("This song has more tracks than MIDI has sound channels, so some tracks share the sound of another one in Play, WAV and MIDI files.");
        }
    }

    private static List<int> AllTracks(Score score) => Enumerable.Range(0, score.Tracks.Count).ToList();

    private static List<int> AllBars(Score score) => Enumerable.Range(0, score.MasterBars.Count).ToList();

    private void WriteJobs(FileReport report, List<PlannedJob> jobs, Action<double> reportProgress, SongSheetBook? songBook, CancellationToken token)
    {
        int totalParts = Math.Max(1, jobs.Sum(planned => planned.Job.Parts.Count));
        int partsDone = 0;
        CheckPathLengths(report, jobs);
        foreach (var (song, job) in jobs)
        {
            // With one file set per track or family, a warning names its group.
            bool namedGroups = settings.Tracks.OutputFiles != OutputFilesMode.AllTogether && job.Group.Name.Length > 0;
            string groupPrefix = namedGroups ? $"{job.Group.Name}: " : "";
            report.Warnings.AddRange(job.Warnings.Select(warning => groupPrefix + warning));
            ForgetOverwrittenRiffs(report, song, job);
            foreach (var part in job.Parts)
            {
                report.Parts.Add(WritePart(report, song, job, part, songBook, token));
                partsDone++;
                reportProgress(LoadShare + AnalyzeShare + WriteShare * partsDone / totalParts);
            }
        }

        LibraryChecks.NameKeptParts(report);
    }

    private PartReport WritePart(
        FileReport report, LoadedSong song, SongJob job, PartPlan part, SongSheetBook? songBook, CancellationToken token)
    {
        var timer = RunClock.StartTimer();
        var partReport = DescribePart(song, job, part);
        if (part.IsDropped)
        {
            partReport.Status = FileStatus.Skipped;
            partReport.Reason = LibraryChecks.SameMusicReason(part.SameAs, "");
            return partReport;
        }

        if (job.ChangeProblem.Length > 0)
        {
            partReport.Status = job.ChangesLeaveNoTracks ? FileStatus.Skipped : FileStatus.Failed;
            partReport.Reason = job.ChangeProblem;
            return partReport;
        }

        string? samePart = SamePartElsewhere(report, partReport, out string savedAs);
        if (samePart != null)
        {
            partReport.Status = FileStatus.Skipped;
            partReport.SkippedAcrossSongs = true;
            partReport.SameAs = samePart;
            partReport.Reason = LibraryChecks.SameMusicReason(samePart, savedAs);
            return partReport;
        }

        // Asked only here: a part that is left out anyway keeps its own reason after a Stop.
        if (token.IsCancellationRequested || isDiskGone)
        {
            return CancelledPart(partReport);
        }

        var variants = PlanOutputs(report, song, job, part, partReport);
        if (previewOnly)
        {
            PreviewOutputs(variants, partReport, NoTextTabReason(song.Score, job.Group));
            return partReport;
        }

        // A very large run pauses here to ask; "No" stops it like Cancel (see RunSizeGuard).
        if (RunSizeGuard.Current is { } guard && !MayWrite(guard, variants))
        {
            return CancelledPart(DescribePart(song, job, part));
        }

        try
        {
            var writer = new PartWriter(settings, usedPaths, ownedPaths, noteWritten, isUsersFile, writeFile, isOtherSongs, isFromMidi);
            var heading = SheetHeadingFor(report, song, job, part, partReport);
            songBook?.StartPart(heading.PartLine);
            var songBars = part.Bars.Select(bar => song.OriginalBars[bar] + 1).ToList();
            writer.Write(song.Pool, job.Group, part, variants, partReport, heading, job.TrackFamilies, songBook, songBars);
        }
        catch (TrackOperationException error) when (error.LeavesNoTracks)
        {
            // The same rule before splitting skips the song, so after splitting it skips the part.
            partReport.Status = FileStatus.Skipped;
            partReport.Reason = $"{error.Message} Nothing to save for this part.";
            songBook?.ForgetLastPart();
        }
        catch (TrackOperationException error)
        {
            partReport.Status = FileStatus.Failed;
            partReport.Reason = error.Message;
        }
        catch (InvalidDataException error)
        {
            partReport.Status = FileStatus.Failed;
            partReport.Reason = error.Message;
            AddRawText(report, error, partReport.Reason, $"Part {part.PartNumber}: ");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            partReport.Status = FileStatus.Failed;
            partReport.Reason = ErrorText.Describe(error, "This part could not be saved", ErrorText.TryAgainOrChooseFolder);
            AddRawText(report, error, partReport.Reason, $"Part {part.PartNumber}: ");
            if (ErrorText.IsFullDiskOrMissingDrive(error))
            {
                StopTheRun(error);
            }
        }
        catch (Exception error)
        {
            // One broken part fails the file but never hides the parts that were written fine.
            partReport.Status = FileStatus.Failed;
            partReport.Reason = ReadFailures.Unexpected(SaveProblemLog(error, $"{report.RelativePath}, part {part.PartNumber}"));
            AddRawText(report, error, partReport.Reason, $"Part {part.PartNumber}: ");
        }

        if (partReport.Status == FileStatus.Failed)
        {
            // A part that failed early still planned these names.
            partReport.PlannedFiles.AddRange(variants.SelectMany(variant => variant.Paths));
        }

        // Added at once, so a run that is cut off has the riffs it saved in the list.
        register?.AddNow(report.RelativePath, partReport);
        partReport.TimeTaken = timer();
        return partReport;
    }

    /// <summary>Asks the guard with the files that will really be written: files that are there already and skipped do not count.</summary>
    private bool MayWrite(RunSizeGuard guard, IReadOnlyList<OutputVariant> variants)
    {
        int newFiles = variants.Sum(variant =>
            FileNamer.CountToWrite(variant.Paths, settings.Output.IfFileExists, usedPaths, ownedPaths, isUsersFile, isOtherSongs));
        return newFiles == 0 || guard.MayWrite(newFiles);
    }

    /// <summary>No further file can be written, so this song's other parts and the rest of the run are not started.</summary>
    private void StopTheRun(Exception error)
    {
        isDiskGone = true;
        stopRun?.Invoke(error);
    }

    /// <summary>
    /// "Also across songs": the part that already has this music (kept by an earlier run into this save folder, or met
    /// earlier in this run), or null when this part is to be written. Decided here only for the usual choice (first
    /// copy, one copy), which saves writing files that would be deleted; the check after the run settles the rest.
    /// savedAs is the file an earlier run kept ("" when the owner is a part of this run, whose file the check after the run names).
    /// </summary>
    private string? SamePartElsewhere(FileReport report, PartReport partReport, out string savedAs)
    {
        savedAs = "";
        bool decidesNow = register != null && partReport.MusicKey.Length > 0
            && settings.Duplicates.Keep == KeepWhichCopies.First && settings.Duplicates.CopiesToKeep == 1;
        if (!decidesNow)
        {
            return null;
        }

        string description = PartRegister.Describe(report.RelativePath, partReport.Group, partReport.PartNumber);
        // Parts are added to the report one after another, so the part's place is the number of parts before it.
        var order = new PartOrder(songOrder, report.Parts.Count);
        string? earlierRunOwner = register!.EarlierRunOwner(partReport.InstrumentKey, partReport.MusicKey, report, description);
        if (earlierRunOwner != null)
        {
            savedAs = register.EarlierRunFileName(partReport.InstrumentKey, partReport.MusicKey);
            return earlierRunOwner;
        }

        return register.Claim(partReport.InstrumentKey, partReport.MusicKey, order, description);
    }

    /// <summary>
    /// "Also across songs": a file of an earlier run that this song writes over with other music no longer counts as that
    /// riff. This is looked at before the parts are decided, so a riff that moved to another file is written again.
    /// </summary>
    private void ForgetOverwrittenRiffs(FileReport report, LoadedSong song, SongJob job)
    {
        if (register == null)
        {
            return;
        }

        // The names are worked out on a copy of the taken ones, so none is taken before its part is written.
        var taken = CopyOfUsedPaths();
        foreach (var part in job.Parts.Where(part => !part.IsDropped && job.ChangeProblem.Length == 0))
        {
            var variants = PlanOutputs(report, song, job, part, DescribePart(song, job, part));
            var names = variants.SelectMany(variant =>
                FileNamer.NameOutputs(variant.Paths, settings.Output.IfFileExists, taken, ownedPaths, isUsersFile, isOtherSongs));
            foreach (var name in names.Where(name => !name.IsSkipped && File.Exists(name.Path)).ToList())
            {
                register.MarkOverwritten(name.Path, part.InstrumentKey, part.MusicKey);
            }
        }
    }

    private HashSet<string> CopyOfUsedPaths()
    {
        lock (usedPaths)
        {
            return new HashSet<string>(usedPaths, StringComparer.OrdinalIgnoreCase);
        }
    }

    /// <summary>
    /// Why the run would skip the text tab of this group, or "". Track operations after the split can still give a part strings, so nothing is said then.
    /// </summary>
    private string NoTextTabReason(Score song, TrackGroup group)
    {
        bool tracksChangeLater = settings.Tracks.Operations.Any(operation => operation.When == OperationTiming.AfterSplit);
        if (group.Name.Length == 0 || tracksChangeLater)
        {
            return "";
        }

        bool HasStrings(int trackIndex) => TextTabWriter.StringedStaff(song.Tracks[trackIndex]) is not null;
        bool onlyOtherTracksHaveStrings = Enumerable.Range(0, song.Tracks.Count).Any(HasStrings) && !group.TrackIndexes.Any(HasStrings);
        return onlyOtherTracksHaveStrings ? PartWriter.NoTextTabReason(group.Name) : "";
    }

    /// <summary>The names Process would use: numbered like in the run, and existing files skipped per "If file exists". <paramref name="noTextTabReason"/> = no text tab is made.</summary>
    private void PreviewOutputs(IReadOnlyList<OutputVariant> variants, PartReport partReport, string noTextTabReason)
    {
        bool lacksTextTab = noTextTabReason.Length > 0 && variants.SelectMany(variant => variant.Paths).Any(IsTextTab);
        bool anyToWrite = false;
        foreach (var variant in variants)
        {
            var paths = lacksTextTab ? variant.Paths.Where(path => !IsTextTab(path)).ToList() : variant.Paths;
            var names = FileNamer.NameOutputs(paths, settings.Output.IfFileExists, usedPaths, isOtherSongs: isOtherSongs);
            foreach (var name in names)
            {
                partReport.ReservedNames.Add(name.Path);
                string output = name.IsSkipped ? PartWriter.SkippedOutputText(name.Path) : name.Path;
                partReport.Outputs.Add(output);
                if (variant.NamedSpeed > 0)
                {
                    partReport.OutputSpeeds[output] = variant.NamedSpeed;
                }

                if (name.IsSkipped)
                {
                    partReport.ExistingFiles.Add(name.Path);
                }

                anyToWrite |= !name.IsSkipped;
            }
        }

        partReport.Status = anyToWrite ? FileStatus.Pending : FileStatus.Skipped;
        partReport.Reason = anyToWrite ? "" : PartWriter.ExistsReason;
        if (lacksTextTab)
        {
            partReport.Status = FileStatus.Skipped;
            partReport.Reason = noTextTabReason;
        }
    }

    private static PartReport DescribePart(LoadedSong song, SongJob job, PartPlan part)
    {
        var originalBars = part.Bars.Select(bar => song.OriginalBars[bar]).ToList();
        var removed = part.RemovedDuplicates.Concat(WholeSongRemovalsShownOn(job, part)).ToList();
        return new PartReport
        {
            PartNumber = part.PartNumber,
            Group = job.Group.Name,
            OriginalBars = BarRanges.Format(originalBars) + PickupLabel(part) + BeatsLabel(song, part),
            Section = part.SectionName,
            BoundaryReason = Analysis.BoundaryReasonNames.Of(part.StartReason),
            Patterns = string.Join(", ", part.PatternIds),
            RemovedDuplicates = string.Join("; ", RemovedRepeat.DescribeMerged(removed, bar => song.OriginalBars[bar], song.BarLabels)),
            LeftOutSummary = RemovedRepeat.Summarize(removed, bar => song.OriginalBars[bar], song.BarLabels),
            SameAs = part.SameAs,
            Tracks = job.ChangedLater is { } changed ? string.Join(", ", ShownTrackNames.Of(changed)) : TrackNames(song.Score, job.Group),
            InstrumentKey = part.InstrumentKey,
            MusicKey = part.MusicKey,
            Warnings = [.. part.Warnings],
        };
    }

    /// <summary>
    /// The heading of the part's printed sheet: the song title, "Part 2 of 5 · Chorus · bars 17-32" and the key the
    /// part is written in (after any key move).
    /// </summary>
    private static Sheets.SheetHeading SheetHeadingFor(FileReport report, LoadedSong song, SongJob job, PartPlan part, PartReport partReport)
    {
        string title = SongTitleOf(report, song);
        var writtenParts = job.Parts.Where(candidate => !candidate.IsDropped).ToList();
        var partLine = new List<string> { $"Part {writtenParts.IndexOf(part) + 1} of {writtenParts.Count}" };
        if (part.SectionName.Length > 0)
        {
            partLine.Add(part.SectionName);
        }

        if (partReport.OriginalBars.Length > 0)
        {
            partLine.Add(ReportWriter.BarsText(partReport.OriginalBars));
        }

        if (job.Group.Name.Length > 0)
        {
            partLine.Add(job.Group.Name);
        }

        // The song is already the moved score, so its signature has moved with the key.
        var keyNow = KeyNames.TryParse(report.KeyAfter, out MusicalKey movedKey) ? movedKey : report.Facts?.Key.Key;
        string details = Sheets.SheetKeyLine.For(song.Score, part.Bars, keyNow, song.KeysBySignature);
        return new Sheets.SheetHeading(title, string.Join(" · ", partLine), details);
    }

    private static string SongTitleOf(FileReport report, LoadedSong song) =>
        string.IsNullOrWhiteSpace(song.Score.Title) ? Path.GetFileNameWithoutExtension(report.SourcePath) : song.Score.Title.Trim();

    /// <summary>" (pickup + 8)" for a part that counts the song's short first bar together with its next bars, otherwise "".</summary>
    private static string PickupLabel(PartPlan part) => part.StartsWithPickup ? $" (pickup + {part.Bars.Count - 1})" : "";

    /// <summary>" (beats 3-4)" for a part that is a piece of one bar (Every N beats), otherwise "".</summary>
    private static string BeatsLabel(LoadedSong song, PartPlan part)
    {
        if (song.BarLabels is null || part.Bars.Count != 1)
        {
            return "";
        }

        string label = song.BarLabels[part.Bars[0]];
        return label.Length > 0 ? $" ({label})" : "";
    }

    /// <summary>
    /// Each whole-song removal is shown on exactly one part: the first part that ends at or after the removed bars
    /// (removed bars between parts show on the next part), or the last part when they come after every part.
    /// </summary>
    private static IEnumerable<RemovedRepeat> WholeSongRemovalsShownOn(SongJob job, PartPlan part)
    {
        var partsWithBars = job.Parts.Where(candidate => candidate.Bars.Count > 0).ToList();
        if (partsWithBars.Count == 0)
        {
            return [];
        }

        return job.WholeSongRemoved.Where(repeat =>
        {
            var shownOn = partsWithBars.FirstOrDefault(candidate => candidate.Bars[^1] >= repeat.Bars[0]) ?? partsWithBars[^1];
            return shownOn == part;
        });
    }

    private static string TrackNames(Score score, TrackGroup group)
    {
        if (group.Name.Length > 0)
        {
            return group.Name;
        }

        return string.Join(", ", group.TrackIndexes.Select(index => TrackNameWithRemark(score.Tracks[index])));
    }

    /// <summary>The track name, with "(guitar sound)" after it when the name and the instrument sound disagree.</summary>
    private static string TrackNameWithRemark(Track track)
    {
        string remark = InstrumentFamilies.SoundRemark(track);
        string name = ShownTrackNames.Of(track);
        return remark.Length == 0 ? name : $"{name} ({remark})";
    }

    /// <summary>One note per track whose name and sound disagree: families come from the sound.</summary>
    private static IEnumerable<string> SoundRemarkWarnings(Score score, TrackSettings tracks)
    {
        // When the family decides which tracks are kept or which file they go into, the note is one to check.
        bool familyDecides = tracks.OutputFiles == OutputFilesMode.OnePerFamily || TrackRule.Parse(tracks.KeepTracks).NamesFamily;
        string check = familyDecides ? " Check that this is what you want." : "";
        foreach (var track in score.Tracks)
        {
            string remark = InstrumentFamilies.SoundRemark(track);
            if (remark.Length > 0)
            {
                yield return $"\"{ShownTrackNames.Of(track)}\" has a {remark}, {InformationNote.CountsBySound}{check}";
            }
        }
    }

    /// <summary>The files of one part: one set per practice speed, and the speed-up file when it is on.</summary>
    private List<OutputVariant> PlanOutputs(FileReport report, LoadedSong song, SongJob job, PartPlan part, PartReport partReport)
    {
        var speeds = PracticeSpeeds.Read(settings.Practice.Speeds);
        var variants = speeds.Select(speed => new OutputVariant(speed, false, []) { HasOtherSpeeds = speeds.Count > 1 }).ToList();
        if (settings.Practice.SpeedUpFile && speeds.Count > 1)
        {
            variants.Add(new OutputVariant(PracticeSpeeds.FullSpeed, true, []));
        }

        // The speed-up file plays the part several times; a printed sheet of it would only repeat the part.
        var planned = variants.Select(variant => variant with { Paths = PlanOutputPaths(report, song, job, part, partReport, variant.NameSuffix, !variant.IsSpeedUp) }).ToList();
        if (!OutputExtensions().Contains(TextTabWriter.Extension))
        {
            return planned;
        }

        // A variant that is left with no file is not built and not counted.
        planned = planned.Select(variant => variant with { Paths = variant.Paths.Where(path => !IsTextTab(path)).ToList() })
            .Where(variant => variant.Paths.Count > 0).ToList();
        planned.Add(TextTabOnce(report, song, job, part, partReport, speeds));
        if (speeds.Count > 1)
        {
            partReport.Warnings.Add(InformationNote.TextTabOnce);
        }

        return planned;
    }

    /// <summary>The one text tab of a part: made at full speed when that is among the speeds, else at the first one.</summary>
    private OutputVariant TextTabOnce(FileReport report, LoadedSong song, SongJob job, PartPlan part, PartReport partReport, List<int> speeds)
    {
        int speed = speeds.Contains(PracticeSpeeds.FullSpeed) ? PracticeSpeeds.FullSpeed : speeds[0];
        var variant = new OutputVariant(speed, false, []) { HoldsNoTempo = true };
        var paths = PlanOutputPaths(report, song, job, part, partReport, variant.NameSuffix, includeSheet: false);
        return variant with { Paths = paths.Where(IsTextTab).ToList() };
    }

    private static bool IsTextTab(string path) => Path.GetExtension(path).Equals(TextTabWriter.Extension, StringComparison.OrdinalIgnoreCase);

    /// <summary>The song's markers in the part; "Part 02" when it has none and the song is written in several parts.</summary>
    private static string SectionNameForFile(PartPlan part, List<PartPlan> writtenParts)
    {
        if (part.SectionName.Length > 0 || writtenParts.Count < 2)
        {
            return part.SectionName;
        }

        return $"Part {writtenParts.IndexOf(part) + 1:00}";
    }

    private List<string> PlanOutputPaths(FileReport report, LoadedSong song, SongJob job, PartPlan part, PartReport partReport, string nameSuffix, bool includeSheet)
    {
        string songName = SongNameOf(report.SourcePath, report.RelativePath);
        var originalBars = part.Bars.Select(bar => song.OriginalBars[bar]).ToList();
        // {part} and {parts} count the files really written, so names never skip a number for a dropped part.
        var writtenParts = job.Parts.Where(candidate => !candidate.IsDropped).ToList();
        var values = new FileNameValues
        {
            Song = songName,
            // Many MIDI files and old tabs have no title: the file name then tells the files of two songs apart.
            Title = FileNamer.Shorten(string.IsNullOrWhiteSpace(song.Score.Title) ? songName : song.Score.Title, FileNamer.MaxSongNameLength),
            Part = writtenParts.IndexOf(part) + 1,
            Parts = writtenParts.Count,
            Section = SectionNameForFile(part, writtenParts),
            Start = originalBars.Count > 0 ? originalBars.Min() + 1 : 0,
            End = originalBars.Count > 0 ? originalBars.Max() + 1 : 0,
            Track = job.Group.Name,
            Pattern = part.PatternIds.FirstOrDefault() ?? "",
        };
        AddSongValues(values, report);
        // The name belongs to this part, so it says the tempo of the part.
        if (report.Facts is { } facts && settings.Split.Method != SplitMethod.WholeSong)
        {
            values.Bpm = facts.TempoOfBars(originalBars);
        }

        // The tracks of this file: of the copy when a change after the split made one.
        var fileScore = job.ChangedLater ?? song.Score;
        IReadOnlyList<int> fileTracks = job.ChangedLater is { } changed ? AllTracks(changed) : job.Group.TrackIndexes;
        values.Tuning = string.Join(", ", SongFacts.TuningNamesOf(fileScore, fileTracks));
        // Decided on the whole song: the parts built before this one may have taken out the words a singer is known by.
        var families = job.ChangedLater is { } copy ? copy.Tracks.Select(SongFamilies.Of) : job.TrackFamilies;
        string instrument = PartFingerprint.InstrumentKey(families);
        string folder = OutputFolderFor(report.RelativePath, songName, job.Group.Name, instrument);
        var extensions = OutputExtensions(includeSheet);
        string longestExtension = extensions.MaxBy(extension => extension.Length) ?? "";
        string template = SettingRules.FileTemplateFor(settings, job.Group.Name, instrument);
        string renderedName = FileNamer.Render(template, values);
        // The speed suffix is kept whole; only the name before it is shortened when the path is too long.
        string fittedName = FileNamer.FitName(folder, template, values, nameSuffix + longestExtension);
        bool songNameUsed = settings.Output.FolderPerSong || FileNamer.HasVariable(template, "song");
        bool titleUsed = FileNamer.HasVariable(template, "title") && FileNamer.NeedsShortening(song.Score.Title ?? "");
        bool songNameShortened = songNameUsed && FileNamer.NeedsShortening(Path.GetFileNameWithoutExtension(report.SourcePath));
        partReport.NameShortened |= songNameShortened || titleUsed || fittedName.Length < renderedName.Length;
        string baseName = fittedName + nameSuffix;
        var paths = extensions.Select(extension => Path.Combine(folder, baseName + extension)).ToList();
        paths.ForEach(CheckPathLength);
        return paths;
    }

    private bool UsesGroupFolder(string groupName) =>
        settings.Output.FolderPerTrack && settings.Tracks.OutputFiles != OutputFilesMode.AllTogether && groupName.Length > 0;

    /// <summary>Artist, album, key, tempo and level for the file name, from the song's facts.</summary>
    private static void AddSongValues(FileNameValues values, FileReport report)
    {
        var facts = report.Facts;
        if (facts == null)
        {
            return;
        }

        var keyNow = report.KeyAfter.Length > 0 && KeyNames.TryParse(report.KeyAfter, out MusicalKey moved) ? moved : facts.Key.Key;
        values.Artist = FileNamer.Shorten(facts.Artist, FileNamer.MaxSongNameLength);
        values.Album = FileNamer.Shorten(facts.Album, FileNamer.MaxSongNameLength);
        values.Key = keyNow?.FileNameText ?? "";
        values.Bpm = facts.MainTempo;
        values.Level = facts.Level;
    }

    /// <summary>
    /// The song's name for its folder and {song}. When the same folder also holds another song file with the same name
    /// (Song.gp and Song.gp5), the file type is added, so the two songs' outputs never mix. Every readable type counts, ticked or not,
    /// and a song that a report names keeps the name it had.
    /// </summary>
    internal string SongNameOf(string sourcePath, string relativePath = "")
    {
        string fullName = Path.GetFileNameWithoutExtension(sourcePath);
        string name = FileNamer.ShortenKeepingEnd(fullName, FileNamer.MaxSongNameLength);
        // Version 2.10.0 and older kept the first letters only. A song saved like that keeps the name, so it is not made a second time.
        string oldName = FileNamer.Shorten(fullName, FileNamer.MaxSongNameLength);
        if (oldName != name && earlierNames?.HoldsName(relativePath, oldName) == true)
        {
            name = oldName;
        }

        string extension = Path.GetExtension(sourcePath);
        string nameWithType = $"{name} ({extension.TrimStart('.')})";
        var twinTypes = InputFileTypes.All
            .Where(type => !type.Equals(extension, StringComparison.OrdinalIgnoreCase) && File.Exists(Path.ChangeExtension(sourcePath, type)))
            .Where(type => !IsPartMidiTwin(Path.ChangeExtension(sourcePath, type)))
            .ToList();
        if (earlierNames?.Of(relativePath, name, nameWithType) is not { } earlier)
        {
            return twinTypes.Count > 0 ? nameWithType : name;
        }

        // Two files can both have had the plain name (each was there without the other): their results must not share a folder.
        bool twinKeepsIt = earlier.Equals(name, StringComparison.OrdinalIgnoreCase) && twinTypes.Any(type => earlierNames.OtherKeepsPlainName(
            relativePath, Path.ChangeExtension(relativePath, type), name, $"{name} ({type.TrimStart('.')})"));
        return twinKeepsIt ? nameWithType : earlier;
    }

    /// <summary>The MIDI file of a part in a results folder is not read, so the Guitar Pro file beside it needs no file type in its name.</summary>
    private bool IsPartMidiTwin(string path) =>
        path.EndsWith(InputFileTypes.Midi, StringComparison.OrdinalIgnoreCase) && partMidiTwins.Value.Holds(path);

    /// <param name="instrument">The instrument families of the part's tracks, for example "Guitars".</param>
    private string OutputFolderFor(string relativePath, string songName, string groupName, string instrument)
    {
        string folder = settings.Output.OutputFolder;
        // A library sorted by instrument (for example all guitar riffs together): the instrument folder comes first.
        if (settings.Output.FolderPerInstrument && instrument.Length > 0)
        {
            folder = Path.Combine(folder, FileNamer.SafeName(instrument));
        }

        folder = Path.Combine(folder, Path.GetDirectoryName(relativePath) ?? "");
        if (settings.Output.FolderPerSong)
        {
            folder = Path.Combine(folder, FileNamer.SafeName(songName));
        }

        // With "Family folders (Guitars, Bass …)" a group folder named like the instrument (Bass\...\Bass) would only repeat it.
        bool instrumentRepeated = settings.Output.FolderPerInstrument && OutputFileGroups.InstrumentFolderNamesGroup(groupName, instrument, true);
        if (UsesGroupFolder(groupName) && !instrumentRepeated)
        {
            folder = Path.Combine(folder, FileNamer.SafeName(FileNamer.Shorten(groupName, FileNamer.MaxSongNameLength)));
        }

        return folder;
    }

    private List<string> OutputExtensions(bool includeSheet = true) =>
        OutputFormats.ExtensionsFor(settings.Output.Format, settings.Sheets.MakeSheets && includeSheet);

    /// <summary>A part the Stop left unwritten still says which bars and tracks it would have held.</summary>
    private static PartReport CancelledPart(PartReport described)
    {
        described.Status = FileStatus.Cancelled;
        described.Reason = "Stopped before this part was written.";
        return described;
    }

    private FileStatus OverallStatus(FileReport report)
    {
        var failed = report.Parts.FirstOrDefault(part => part.Status == FileStatus.Failed);
        if (failed != null)
        {
            string group = failed.Group.Length > 0 ? $" ({failed.Group})" : "";
            report.Reason = $"Part {failed.PartNumber}{group}: {failed.Reason}";
            return FileStatus.Failed;
        }

        // In Preview a part that would be written is Pending. The song's PDF belongs to no part, and it can be the only new file.
        bool wroteSomething = report.HasNewSongSheet || report.Parts.Any(part =>
            part.Status == FileStatus.Success || (previewOnly && part.Status == FileStatus.Pending));
        int cancelledParts = report.Parts.Count(part => part.Status == FileStatus.Cancelled);
        if (cancelledParts > 0)
        {
            // The finished parts are valid files, but the song is not complete, so it is "Stopped", not "Done".
            int writtenParts = report.Parts.Count(part => part.Status == FileStatus.Success || (previewOnly && part.Status == FileStatus.Pending));
            // Preview writes nothing: its parts are "ready", not "written".
            string state = previewOnly ? "ready" : "written";
            // Parts left out as repeats are no parts to write, so they are not counted.
            report.Reason = $"{writtenParts} of {writtenParts + cancelledParts} parts {state} before you stopped the run.";
            return FileStatus.Cancelled;
        }

        if (!wroteSomething)
        {
            // No parts at all means every bar was empty in the chosen tracks (for example a drum track with no notes).
            report.Reason = report.Parts.Count == 0
                ? NoPartsReason(report)
                : report.Parts.Select(part => part.Reason).FirstOrDefault(reason => reason.Length > 0) ?? "";
        }

        return wroteSomething ? FileStatus.Success : FileStatus.Skipped;
    }

    /// <summary>Why a song has no part at all, without the group name a warning may start with.</summary>
    private static string NoPartsReason(FileReport report)
    {
        foreach (string warning in report.Warnings)
        {
            int start = warning.IndexOf(SongPlanner.LeftOutAsRepeats, StringComparison.Ordinal);
            if (start >= 0)
            {
                return warning[start..];
            }
        }

        return "Nothing to save: the chosen tracks have no notes in this song.";
    }

    private static void Fail(FileReport report, string reason)
    {
        report.Status = FileStatus.Failed;
        report.Reason = reason;
    }

    private static void Skip(FileReport report, string reason)
    {
        report.Status = FileStatus.Skipped;
        report.Reason = reason;
    }

    private sealed class LoadedSong
    {
        public LoadedSong(ScoreSource source, Score score, IReadOnlyList<int> originalBars, IReadOnlyList<string>? barLabels = null)
        {
            Source = source;
            Score = score;
            OriginalBars = originalBars;
            BarLabels = barLabels;
            KeysBySignature = Sheets.SheetKeyLine.KeysOfOtherSignatures(score);
            Pool = new BarPool(source, score);
        }

        public ScoreSource Source { get; }
        public Score Score { get; }
        public BarPool Pool { get; }
        public Dictionary<int, MusicalKey?> KeysBySignature { get; }
        public IReadOnlyList<int> OriginalBars { get; }

        /// <summary>Which beats of the original bar each bar holds ("beats 1-2"; "" = whole bar); null = no beat cutting.</summary>
        public IReadOnlyList<string>? BarLabels { get; }

        /// <summary>Every N beats: the music "Look for repeats in" names, piece by piece; null = the song's own saved tracks.</summary>
        public SongMusic? ComparingMusic { get; init; }
    }
}
