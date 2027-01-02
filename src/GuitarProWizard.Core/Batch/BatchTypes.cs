using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Batch;

public enum FileStatus { Pending, Processing, Success, Skipped, Failed, Cancelled }

/// <summary>Progress snapshot sent about once a second and on every file change.</summary>
public sealed record BatchProgress(
    int FilesDone,
    int FilesTotal,
    string CurrentFile,
    int Successful,
    int Failed,
    int Skipped,
    double Fraction,
    TimeSpan Elapsed,
    string TimeLeftText,
    string? LogLine,
    bool IsStopping,
    FileStatus? FinishedFileStatus = null,
    FileReport? FinishedFile = null,
    TimeSpan? TimeLeft = null,
    int? DemoSongs = null);

/// <summary>One output part (one report.csv row; one preview row).</summary>
public sealed class PartReport
{
    public int PartNumber { get; set; }
    /// <summary>Track or family name when each track (or family) gets its own files, otherwise "".</summary>
    public string Group { get; set; } = "";
    public FileStatus Status { get; set; } = FileStatus.Pending;
    public List<string> Outputs { get; set; } = [];
    /// <summary>The practice speed of each entry of Outputs whose name got a speed ending; an entry not listed got none.</summary>
    public Dictionary<string, int> OutputSpeeds { get; } = [];
    /// <summary>Full paths of the files that were there already, so this part left them alone.</summary>
    public List<string> ExistingFiles { get; } = [];
    /// <summary>Those of <see cref="ExistingFiles"/> that an earlier run wrote with other bars than this part has.</summary>
    public List<string> ExistingFilesWithOtherBars { get; } = [];
    /// <summary>Full paths the run planned for this part, written or not, so files of earlier runs can be told apart.</summary>
    public List<string> PlannedFiles { get; } = [];
    /// <summary>The names this part took in the run, written or skipped; a song processed a second time gives them back.</summary>
    internal List<string> ReservedNames { get; } = [];
    /// <summary>Original 1-based bar numbers, e.g. "1-16" or "1-8, 13-16".</summary>
    public string OriginalBars { get; set; } = "";
    public string Section { get; set; } = "";
    public string BoundaryReason { get; set; } = "";
    public string Patterns { get; set; } = "";
    public string RemovedDuplicates { get; set; } = "";
    /// <summary>One short sentence about the bars left out, like "20 bars left out: 5 repeats of bars 1-4"; "" when none.</summary>
    public string LeftOutSummary { get; set; } = "";
    public string SameAs { get; set; } = "";
    public string Tracks { get; set; } = "";
    /// <summary>Set when duplicates are removed across songs: the part's instrument families and music.</summary>
    public string InstrumentKey { get; set; } = "";
    public string MusicKey { get; set; } = "";
    /// <summary>True when the part was not written because another song (or an earlier run) has the same music.</summary>
    public bool SkippedAcrossSongs { get; set; }
    public List<string> Warnings { get; set; } = [];
    public string Reason { get; set; } = "";
    public TimeSpan TimeTaken { get; set; }

    /// <summary>PDF sheets that were asked for but could not be made for this part (the part's other files are written).</summary>
    public int SheetsMissing { get; set; }

    /// <summary>True when a file of this part was already there and was written over (a changed song while watching).</summary>
    public bool ReplacedFiles { get; set; }

    /// <summary>True when the song's name or the path was too long, so the file name was shortened (the row says so).</summary>
    public bool NameShortened { get; set; }
}

/// <summary>How a part or song that is "Done" really ended; the screen adds it to the word: "Done, check".</summary>
public enum DoneKind { Plain, Check, Unchanged, SheetMissing }

/// <summary>The one button a notice shows in the window (ShowFailed lists the failed songs, ChooseKeys opens the key choices).</summary>
public enum NoticeAction { None, ShowFailed, RunAgainAndReplace, Buy, ChooseKeys }

/// <summary>The plain status words shown in the table and the log: "Ready", "Done", "Done, check", "Failed", "Skipped", "Stopped".</summary>
public static class StatusWords
{
    public static string Of(FileStatus status, DoneKind doneKind = DoneKind.Plain) => status switch
    {
        FileStatus.Pending => WithKind("Ready", doneKind),
        FileStatus.Processing => "Working",
        FileStatus.Success => WithKind("Done", doneKind),
        FileStatus.Cancelled => "Stopped",
        _ => status.ToString(),
    };

    /// <summary>The word of a song's row: a Preview made nothing, so its songs are "Ready".</summary>
    public static string OfSong(FileReport report) =>
        Of(report.IsPlan && report.Status == FileStatus.Success ? FileStatus.Pending : report.Status, report.DoneKind);

    private static string WithKind(string word, DoneKind doneKind) => doneKind switch
    {
        DoneKind.Check => $"{word}, check",
        DoneKind.Unchanged => $"{word}, unchanged",
        DoneKind.SheetMissing => $"{word}, sheet missing",
        _ => word,
    };
}

/// <summary>Notes that only tell what a step did: there is nothing to check, and they say nothing about whether the song changed.</summary>
public static class InformationNote
{
    public const string RepeatCut = "This part is cut inside a repeat, so the repeat sign was taken off.";
    public const string RepeatBarsLeftOut = "Bars inside a repeat were left out, so the repeat sign was taken off.";

    /// <summary>The endings of the two notes about a jump, after "D.C. at bar 16 ".</summary>
    public const string JumpLeftOut = "left out: its place is not in this part.";

    public const string TextTabOnce = "A text tab holds no tempo, so it is written once for the part, not once for each speed.";

    public const string JumpNotInSpeedUp = "left out of the speed-up file: it would go back to the slowest round.";

    /// <summary>The ending of the note about a track whose name and sound disagree, when that decides nothing in the run.</summary>
    public const string CountsBySound = "so it counts by its sound, not by its name.";

    /// <summary>The start of the note about notes of a Guitar Pro song that took the loudness of their beat.</summary>
    public const string OwnLoudnessStart = "Guitar Pro has one loudness for all notes of a beat, so ";

    /// <summary>The ending of the note about pages of the song PDF whose parts have no file, because another part with their music is saved.</summary>
    public const string SavedWithAnotherPart = "because the same music is saved with another part.";

    public static bool Is(string note) =>
        note is RepeatCut or RepeatBarsLeftOut or TextTabOnce
        || note.EndsWith(SavedWithAnotherPart, StringComparison.Ordinal)
        || note.StartsWith(Splitting.Splitter.EmptyBarsOnlyAtEdges, StringComparison.Ordinal)
        || note.StartsWith(OwnLoudnessStart, StringComparison.Ordinal)
        || note.EndsWith(CountsBySound, StringComparison.Ordinal)
        || note.EndsWith(JumpLeftOut, StringComparison.Ordinal) || note.EndsWith(JumpNotInSpeedUp, StringComparison.Ordinal);
}

/// <summary>Notes that say a step changed nothing; a song with only such notes (and no change) is "Done, unchanged".</summary>
public static class UnchangedNote
{
    public const string NothingChanged = "so nothing changed.";
    public const string NothingMerged = "so nothing was merged.";
    public const string LeftAsItIs = "left as it is";
    private const string AlreadyIn = "Already in ";

    public static bool Is(string note) =>
        note.EndsWith(NothingChanged, StringComparison.Ordinal) || note.EndsWith(NothingMerged, StringComparison.Ordinal)
        || note.Contains(LeftAsItIs, StringComparison.Ordinal) || note.StartsWith(AlreadyIn, StringComparison.Ordinal);

    /// <summary>
    /// Check when a note says more than "nothing changed"; Unchanged when all notes do, the song was not changed and it was
    /// written as one whole part (a song cut into parts is not "unchanged").
    /// </summary>
    public static DoneKind KindOf(IReadOnlyList<string> notes, bool somethingChanged, int partCount)
    {
        var deciding = notes.Where(note => !InformationNote.Is(note)).ToList();
        // A track that could not follow the others is worth a look; in a song where nothing changed it is not.
        bool wasLeftBehind = somethingChanged && deciding.Any(note => note.Contains(LeftAsItIs, StringComparison.Ordinal));
        if (wasLeftBehind || deciding.Any(note => !Is(note)))
        {
            return DoneKind.Check;
        }

        return deciding.Count > 0 && !somethingChanged && partCount <= 1 ? DoneKind.Unchanged : DoneKind.Plain;
    }
}

public sealed class FileReport
{
    public string SourcePath { get; set; } = "";
    public string RelativePath { get; set; } = "";
    /// <summary>True when the report comes from a Preview, which wrote nothing.</summary>
    public bool IsPlan { get; set; }
    /// <summary>The run that made the song, kept for dragging after a later run of other songs; null until the window notes it.</summary>
    public Export.DragJob? DragJob { get; set; }
    /// <summary>The name the song's PDF took in the run.</summary>
    internal List<string> ReservedNames { get; } = [];
    public FileStatus Status { get; set; } = FileStatus.Pending;
    /// <summary>Why the file failed or was skipped.</summary>
    public string Reason { get; set; } = "";
    public List<PartReport> Parts { get; set; } = [];
    public List<string> Warnings { get; set; } = [];
    /// <summary>The file library's own error text, for the "Details" column of report.csv (never shown in the table or log.txt).</summary>
    public List<string> Details { get; set; } = [];
    public TimeSpan TimeTaken { get; set; }

    /// <summary>Facts read from the original file (key, tunings, tempo, level); null when it could not be read.</summary>
    public Library.SongFacts? Facts { get; set; }

    /// <summary>The song's own PDF with every part ("One PDF per song"): its path, the "exists, skipped" note, or "" when there is none.</summary>
    public string SongSheet { get; set; } = "";

    /// <summary>The full path the run planned for the song's PDF, or "" when it makes none.</summary>
    public string PlannedSongSheet { get; set; } = "";

    /// <summary>
    /// The song's PDF is written by this run, or (Preview) will be by Process. A Preview names a PDF also when every part is left out as the same music, and
    /// Process then makes none, so at least one part must be written or be there already.
    /// </summary>
    public bool HasNewSongSheet => Path.IsPathRooted(SongSheet)
        && Parts.Any(part => part.Status is FileStatus.Success or FileStatus.Pending || part.Reason == PartWriter.ExistsReason);

    /// <summary>The key after a pitch change ("" = unchanged).</summary>
    public string KeyAfter { get; set; } = "";

    /// <summary>The tuning names of the song after a retune, for file names; empty when no tuning changed.</summary>
    public IReadOnlyList<string> TuningsAfter { get; set; } = [];

    /// <summary>What the pitch change did, such as "Guitar: Standard → Drop D".</summary>
    public List<string> Changes { get; set; } = [];

    /// <summary>True when "Move to key" waits for a key to be picked (several keys fit equally or almost equally well).</summary>
    public bool NeedsKeyChoice { get; set; }

    /// <summary>True when the song failed only because its file could not be read at that moment (in use, or not fetched from the cloud).</summary>
    public bool CouldNotBeReadNow { get; set; }

    /// <summary>True when a watch batch left files of this song alone because they are the user's own.</summary>
    public bool KeepsUsersFiles { get; set; }

    /// <summary>With one file set per track: the name of every track of the song, else empty.</summary>
    public IReadOnlyList<string> TrackNames { get; set; } = [];

    /// <summary>The earlier song (path in the input folder) with exactly the same music, or "".</summary>
    public string SameMusicAs { get; set; } = "";

    /// <summary>The file this one is an exact copy of, or "".</summary>
    public string ExactCopyOf { get; set; } = "";

    /// <summary>True when the Demo's limit left the song out of this run.</summary>
    public bool LeftOutByLimit { get; set; }

    /// <summary>True when the run was stopped before this song was begun.</summary>
    public bool NeverBegun { get; set; }

    /// <summary>True when the file is named like a copy of another song in its folder (see <see cref="SongOrder"/>).</summary>
    public bool IsNamedCopy { get; set; }

    /// <summary>True when an earlier run has saved files for this song and they are still there; of equal songs it stays.</summary>
    public bool HasEarlierResults { get; set; }

    /// <summary>The key the move started from when it is known (the picked key of a tied song), else "".</summary>
    public string KeyBefore { get; set; } = "";

    /// <summary>True when the song moved by semitones while its key was unclear, so no key can be named after the move.</summary>
    public bool MovedWithUnclearKey { get; set; }

    /// <summary>True when every part of the song was left out as a repeat of songs that are not in the folder any more.</summary>
    public bool RepeatsOnlyGoneSongs { get; set; }

    /// <summary>True when the run stopped itself (a full disk, a drive that is gone) before this song was done.</summary>
    public bool StoppedByDisk { get; set; }

    /// <summary>"C/Am", "E/C#m → C/Am" after a move, every fitting key when unclear, "(key unclear)" after a move of such a song, or "".</summary>
    public string KeyText
    {
        get
        {
            string before = KeyBefore.Length > 0 ? KeyBefore : Facts?.Key.Text ?? "";
            if (MovedWithUnclearKey)
            {
                return "(key unclear)";
            }

            return KeyAfter.Length > 0 && KeyAfter != before ? $"{before} → {KeyAfter}" : before;
        }
    }

    public string LevelText => Facts == null ? "" : Facts.Level.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>True when the run was stopped with some of this song's parts written, now or by an earlier run (the rest was not).</summary>
    public bool IsPartlyWritten => Status == FileStatus.Cancelled
        && Parts.Any(part => part.Status is FileStatus.Success or FileStatus.Pending || part.Reason == PartWriter.ExistsReason);

    /// <summary>PDF sheets asked for and not made, over all parts.</summary>
    public int SheetsMissing => Parts.Sum(part => part.SheetsMissing);

    /// <summary>True when files of this song from an earlier run were written over.</summary>
    public bool ReplacedFiles => Parts.Any(part => part.ReplacedFiles);

    /// <summary>How a "Done" song ended, over all its notes and parts (see <see cref="ReportRow.DoneKind"/> for one row).</summary>
    public DoneKind DoneKind
    {
        get
        {
            if (Status != FileStatus.Success)
            {
                return DoneKind.Plain;
            }

            // A missing sheet comes first: its own warning would otherwise only make the song "check".
            var notes = Warnings.Concat(Parts.SelectMany(part => part.Warnings)).ToList();
            return SheetsMissing > 0 ? DoneKind.SheetMissing : UnchangedNote.KindOf(notes, Changes.Count > 0, Parts.Count);
        }
    }
}

public sealed class BatchResult
{
    public List<FileReport> Files { get; set; } = [];
    /// <summary>Picked keys the run took over from moved copies, for the window to save.</summary>
    public List<KeyChoice> CarriedKeys { get; set; } = [];
    /// <summary>Folders of the songs folder that could not be opened.</summary>
    public List<string> UnreadableFolders { get; set; } = [];
    public int Successful { get; set; }
    public int Failed { get; set; }
    public int Skipped { get; set; }
    public int Cancelled { get; set; }
    public bool WasCancelled { get; set; }
    /// <summary>Why ScoreShaper stopped the run itself (a full disk, a drive that is gone); "" in every other run.</summary>
    public string StoppedBecause { get; set; } = "";
    public TimeSpan Elapsed { get; set; }
    /// <summary>Song work done per second in this run (see TimeEstimator.AverageSpeed); null when nothing was done.</summary>
    public double? WorkPerSecond { get; set; }
    /// <summary>Folder with report.csv and log.txt ("" for Preview or when the report could not be saved).</summary>
    public string ReportFolder { get; set; } = "";
    /// <summary>True when a run tried to save its report and could not.</summary>
    public bool IsReportUnsaved { get; set; }
    /// <summary>Plain messages to show after the run, such as files skipped because they exist or a report that could not be saved.</summary>
    public List<string> Notices { get; set; } = [];

    /// <summary>The button a notice gets in the window (the key is the notice text); a notice that is not in here has none.</summary>
    public Dictionary<string, NoticeAction> NoticeActions { get; } = [];

    /// <summary>The button of a notice of this result, or None.</summary>
    public NoticeAction ActionOf(string notice) => NoticeActions.GetValueOrDefault(notice);

    /// <summary>Adds a notice together with the button the window shows inside it.</summary>
    public void AddNotice(string notice, NoticeAction action)
    {
        Notices.Add(notice);
        NoticeActions[notice] = action;
    }

    /// <summary>"5 of 7 songs could not be made. ...", or "" when no song failed; built from the files, so it also fits a merged result.</summary>
    public string FailedNotice()
    {
        // A song with a saved part was made in part: it is told apart from a song without any file.
        int partly = Files.Count(file => file.Status == FileStatus.Failed && file.Parts.Any(part => part.Status == FileStatus.Success));
        int failed = Files.Count(file => file.Status == FileStatus.Failed) - partly;
        string[] sentences = [NotMadeSentences(failed), PartlyMadeSentence(partly)];
        return string.Join(" ", sentences.Where(sentence => sentence.Length > 0));
    }

    private string PartlyMadeSentence(int partly)
    {
        if (partly == 0)
        {
            return "";
        }

        string songs = Files.Count == 1 ? "song" : "songs";
        string were = partly == 1 ? "was" : "were";
        string their = partly == 1 ? "its" : "their";
        return $"{partly} of {Files.Count} {songs} {were} only partly made: some of {their} parts are saved, the others say why not.";
    }

    private string NotMadeSentences(int failed)
    {
        if (failed == 0)
        {
            return "";
        }

        string songs = Files.Count == 1 ? "song" : "songs";
        // An exact copy moved to the Recycle Bin is an original that did change, so the promise is only made for the failed songs then.
        bool movedCopies = Files.Any(file => file.ExactCopyOf.Length > 0 && file.Reason.EndsWith(LibraryChecks.MovedToRecycleBinEnding, StringComparison.Ordinal));
        string promise = movedCopies ? "The songs that could not be made were not changed." : "Your original songs were not changed.";
        return $"{failed} of {Files.Count} {songs} could not be made. {promise}";
    }

    /// <summary>Songs that are "Done" with notes to check (the chip next to Done).</summary>
    public int NeedingCheck => Files.Count(file => file.DoneKind == DoneKind.Check);

    /// <summary>Songs that are "Done" but changed nothing.</summary>
    public int Unchanged => Files.Count(file => file.DoneKind == DoneKind.Unchanged);

    /// <summary>PDF sheets that were asked for and could not be made, over all songs.</summary>
    public int SheetsMissing => Files.Sum(file => file.SheetsMissing);

    /// <summary>Songs the run was stopped in, after some of their parts were written.</summary>
    public int PartlyWritten => Files.Count(file => file.IsPartlyWritten);

    /// <summary>Songs that wait for a key to be picked before "Move to key" can move them.</summary>
    public IEnumerable<FileReport> SongsNeedingKeyChoice => Files.Where(file => file.NeedsKeyChoice);
}
