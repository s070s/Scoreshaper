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
    FileStatus? FinishedFileStatus = null);

/// <summary>One output part (one report.csv row; one preview row).</summary>
public sealed class PartReport
{
    public int PartNumber { get; set; }
    /// <summary>Track or family name when each track (or family) gets its own files, otherwise "".</summary>
    public string Group { get; set; } = "";
    public FileStatus Status { get; set; } = FileStatus.Pending;
    public List<string> Outputs { get; set; } = [];
    /// <summary>Original 1-based bar numbers, e.g. "1-16" or "1-8, 13-16".</summary>
    public string OriginalBars { get; set; } = "";
    public string Section { get; set; } = "";
    public string BoundaryReason { get; set; } = "";
    public string Patterns { get; set; } = "";
    public string RemovedDuplicates { get; set; } = "";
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
}

public sealed class FileReport
{
    public string SourcePath { get; set; } = "";
    public string RelativePath { get; set; } = "";
    public FileStatus Status { get; set; } = FileStatus.Pending;
    /// <summary>Why the file failed or was skipped.</summary>
    public string Reason { get; set; } = "";
    public List<PartReport> Parts { get; set; } = [];
    public List<string> Warnings { get; set; } = [];
    /// <summary>The file library's own error text, for the "details" column of report.csv (never shown in the table or log.txt).</summary>
    public List<string> Details { get; set; } = [];
    public TimeSpan TimeTaken { get; set; }

    /// <summary>Facts read from the original file (key, tunings, tempo, level); null when it could not be read.</summary>
    public Library.SongFacts? Facts { get; set; }

    /// <summary>The key after a pitch change ("" = unchanged).</summary>
    public string KeyAfter { get; set; } = "";

    /// <summary>What the pitch change did, such as "Guitar: Standard → Drop D".</summary>
    public List<string> Changes { get; set; } = [];

    /// <summary>True when "Move to key" waits for a key to be picked (several keys fit equally well).</summary>
    public bool NeedsKeyChoice { get; set; }

    /// <summary>The earlier song (path in the input folder) with exactly the same music, or "".</summary>
    public string SameMusicAs { get; set; } = "";

    /// <summary>The file this one is an exact copy of, or "".</summary>
    public string ExactCopyOf { get; set; } = "";

    /// <summary>The key the move started from when it is known (the picked key of a tied song), else "".</summary>
    public string KeyBefore { get; set; } = "";

    /// <summary>True when the song moved by semitones while its key was unclear, so no key can be named after the move.</summary>
    public bool MovedWithUnclearKey { get; set; }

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
}

public sealed class BatchResult
{
    public List<FileReport> Files { get; set; } = [];
    public int Successful { get; set; }
    public int Failed { get; set; }
    public int Skipped { get; set; }
    public int Cancelled { get; set; }
    public bool WasCancelled { get; set; }
    public TimeSpan Elapsed { get; set; }
    /// <summary>Folder with report.csv and log.txt ("" for Preview or when the report could not be saved).</summary>
    public string ReportFolder { get; set; } = "";
    /// <summary>Plain messages to show after the run, such as files skipped because they exist or a report that could not be saved.</summary>
    public List<string> Notices { get; set; } = [];

    /// <summary>Songs that wait for a key to be picked before "Move to key" can move them.</summary>
    public IEnumerable<FileReport> SongsNeedingKeyChoice => Files.Where(file => file.NeedsKeyChoice);
}
