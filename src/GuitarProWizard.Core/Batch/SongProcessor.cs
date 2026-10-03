using System.Diagnostics;
using System.Text.RegularExpressions;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Midi;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;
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

    public SongProcessor(WizardSettings settings, bool previewOnly, ISet<string> usedPaths)
    {
        this.settings = settings;
        this.previewOnly = previewOnly;
        this.usedPaths = usedPaths;
    }

    public FileReport Process(string sourcePath, string relativePath, Action<double> reportProgress, CancellationToken token)
    {
        var report = new FileReport { SourcePath = sourcePath, RelativePath = relativePath, Status = FileStatus.Processing };
        var watch = Stopwatch.StartNew();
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
        catch (InvalidDataException error)
        {
            // A clear reason from our own checks or writers (for example a note the Guitar Pro writer cannot save).
            Fail(report, error.Message);
            report.Details.Add(error.ToString());
        }
        catch (Exception error)
        {
            Fail(report, $"Unexpected problem: {error.Message}");
            report.Details.Add(error.ToString());
        }

        report.TimeTaken = watch.Elapsed;
        return report;
    }

    private void ProcessSong(FileReport report, Action<double> reportProgress, CancellationToken token)
    {
        var song = LoadSong(report);
        if (song == null)
        {
            return;
        }

        reportProgress(LoadShare);
        var outputTracks = TrackRule.Parse(settings.Tracks.KeepTracks).Select(song.Score);
        if (outputTracks.Count == 0)
        {
            // For example "Drums only" on a song without drums: nothing to save, which is not an error.
            Skip(report, "No track matches the \"Keep tracks\" rule, so there is nothing to save.");
            return;
        }

        var groups = OutputFileGroups.Build(song.Score, outputTracks, settings.Tracks.OutputFiles);
        var jobs = groups.Select(group => SongPlanner.Plan(song.Score, song.Pool, group, settings)).ToList();
        reportProgress(LoadShare + AnalyzeShare);
        PrepareSourceIfBarsRepeat(song, jobs);
        WriteJobs(report, song, jobs, reportProgress, token);
        report.Status = OverallStatus(report);
    }

    /// <summary>A bar used twice needs a second copy, which must be exported before building moves bars away.</summary>
    private void PrepareSourceIfBarsRepeat(LoadedSong song, List<SongJob> jobs)
    {
        var usedBars = new HashSet<int>();
        bool repeats = jobs.SelectMany(job => job.Parts).Where(part => !part.IsDropped)
            .SelectMany(part => part.Bars).Any(bar => !usedBars.Add(bar));
        if (repeats || jobs.Count > 1)
        {
            _ = song.Source.Bytes;
        }
    }

    private LoadedSong? LoadSong(FileReport report)
    {
        LoadedSong song;
        try
        {
            song = ReadSong(report);
        }
        catch (Exception error)
        {
            Fail(report, $"Could not read this file: {error.Message}");
            report.Details.Add(error.ToString());
            return null;
        }

        if (settings.Split.WriteOutRepeats)
        {
            var written = RepeatWriter.WriteOut(song.Pool);
            report.Warnings.AddRange(written.Warnings);
            song = new LoadedSong(written.Source, written.Source.LoadFresh(), written.OriginalBars);
        }

        bool hasBeforeSplit = settings.Tracks.Operations.Any(operation => operation.When == OperationTiming.BeforeSplit);
        if (!hasBeforeSplit)
        {
            return song;
        }

        var changed = song.Source.LoadFresh();
        report.Warnings.AddRange(TrackOperationRunner.Apply(changed, settings.Tracks.Operations, OperationTiming.BeforeSplit));
        // The snapshot (a slow export) is only made when a bar is used twice; see PrepareSourceIfBarsRepeat.
        var changedSource = new ScoreSource(() => AlphaTabBytes.ExportGuitarPro(changed));
        return new LoadedSong(changedSource, changed, song.OriginalBars);
    }

    private static LoadedSong ReadSong(FileReport report)
    {
        byte[] bytes = File.ReadAllBytes(report.SourcePath);
        if (MidiImporter.IsMidi(bytes))
        {
            // The converted MIDI song is used as it is; its Guitar Pro bytes (a slow export) are only made if a copy is needed.
            var midiScore = MidiImporter.ToScore(bytes, report.Warnings);
            return new LoadedSong(new ScoreSource(() => GuitarProWriter.ToBytes(midiScore)), midiScore, AllBars(midiScore));
        }

        var source = new ScoreSource(bytes);
        var score = source.LoadFresh();
        return new LoadedSong(source, score, AllBars(score));
    }

    private static List<int> AllBars(Score score) => Enumerable.Range(0, score.MasterBars.Count).ToList();

    private void WriteJobs(FileReport report, LoadedSong song, List<SongJob> jobs, Action<double> reportProgress, CancellationToken token)
    {
        int totalParts = Math.Max(1, jobs.Sum(job => job.Parts.Count));
        int partsDone = 0;
        foreach (var job in jobs)
        {
            report.Warnings.AddRange(job.Warnings);
            foreach (var part in job.Parts)
            {
                var partReport = token.IsCancellationRequested
                    ? CancelledPart(part)
                    : WritePart(report, song, job, part);
                report.Parts.Add(partReport);
                partsDone++;
                reportProgress(LoadShare + AnalyzeShare + WriteShare * partsDone / totalParts);
            }
        }
    }

    private PartReport WritePart(FileReport report, LoadedSong song, SongJob job, PartPlan part)
    {
        var watch = Stopwatch.StartNew();
        var partReport = DescribePart(song, job, part);
        if (part.IsDropped)
        {
            partReport.Status = FileStatus.Skipped;
            partReport.Reason = $"Same music as {part.SameAs}.";
            return partReport;
        }

        var paths = PlanOutputPaths(report, song, job, part);
        if (previewOnly)
        {
            partReport.Outputs = paths;
            partReport.Status = FileStatus.Pending;
            return partReport;
        }

        try
        {
            var writer = new PartWriter(settings, usedPaths);
            writer.Write(song.Pool, job.Group, part, paths, partReport);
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
            report.Details.Add($"Part {part.PartNumber}: {error}");
        }
        catch (Exception error)
        {
            // One broken part fails the file but never hides the parts that were written fine.
            partReport.Status = FileStatus.Failed;
            partReport.Reason = $"Unexpected problem: {error.Message}";
            report.Details.Add($"Part {part.PartNumber}: {error}");
        }

        partReport.TimeTaken = watch.Elapsed;
        return partReport;
    }

    private PartReport DescribePart(LoadedSong song, SongJob job, PartPlan part)
    {
        var originalBars = part.Bars.Select(bar => song.OriginalBars[bar]).ToList();
        var removed = part.RemovedDuplicates.Concat(WholeSongRemovalsInside(job, part));
        return new PartReport
        {
            PartNumber = part.PartNumber,
            OriginalBars = BarRanges.Format(originalBars),
            Section = part.SectionName,
            BoundaryReason = part.StartReason.ToString(),
            Patterns = string.Join(", ", part.PatternIds),
            RemovedDuplicates = string.Join("; ", removed),
            SameAs = part.SameAs,
            Tracks = TrackNames(song.Score, job.Group),
            Warnings = [.. part.Warnings],
        };
    }

    /// <summary>Whole-song removals are shown on the part that covers the removed bars.</summary>
    private static IEnumerable<string> WholeSongRemovalsInside(SongJob job, PartPlan part)
    {
        if (part.Bars.Count == 0)
        {
            return [];
        }

        int first = part.Bars[0] + 1;
        int last = part.Bars[^1] + 1;
        return job.WholeSongRemoved.Where(text =>
        {
            var match = FirstNumber().Match(text);
            return match.Success && int.Parse(match.Value) >= first && int.Parse(match.Value) <= last;
        });
    }

    [GeneratedRegex(@"\d+")]
    private static partial Regex FirstNumber();

    private static string TrackNames(Score score, TrackGroup group)
    {
        if (group.Name.Length > 0)
        {
            return group.Name;
        }

        return string.Join(", ", group.TrackIndexes.Select(index => score.Tracks[index].Name));
    }

    private List<string> PlanOutputPaths(FileReport report, LoadedSong song, SongJob job, PartPlan part)
    {
        string songName = FileNamer.Shorten(Path.GetFileNameWithoutExtension(report.SourcePath), FileNamer.MaxSongNameLength);
        var originalBars = part.Bars.Select(bar => song.OriginalBars[bar]).ToList();
        var values = new FileNameValues
        {
            Song = songName,
            Title = FileNamer.Shorten(song.Score.Title ?? "", FileNamer.MaxSongNameLength),
            Part = part.PartNumber,
            Parts = job.Parts.Count,
            Section = part.SectionName,
            Start = originalBars.Count > 0 ? originalBars.Min() + 1 : 0,
            End = originalBars.Count > 0 ? originalBars.Max() + 1 : 0,
            Track = job.Group.Name,
            Pattern = part.PatternIds.FirstOrDefault() ?? "",
        };
        string folder = OutputFolderFor(report.RelativePath, songName, job.Group.Name);
        var extensions = OutputExtensions();
        string longestExtension = extensions.MaxBy(extension => extension.Length) ?? "";
        string baseName = FileNamer.FitFileName(folder, FileNamer.Render(settings.Output.FileNameTemplate, values), longestExtension);
        return extensions.Select(extension => Path.Combine(folder, baseName + extension)).ToList();
    }

    private string OutputFolderFor(string relativePath, string songName, string groupName)
    {
        string folder = Path.Combine(settings.Output.OutputFolder, Path.GetDirectoryName(relativePath) ?? "");
        if (settings.Output.FolderPerSong)
        {
            folder = Path.Combine(folder, FileNamer.ReplaceInvalidCharacters(songName));
        }

        bool perGroup = settings.Output.FolderPerTrack && settings.Tracks.OutputFiles != OutputFilesMode.AllTogether;
        if (perGroup && groupName.Length > 0)
        {
            folder = Path.Combine(folder, FileNamer.ReplaceInvalidCharacters(FileNamer.Shorten(groupName, FileNamer.MaxSongNameLength)));
        }

        return folder;
    }

    private List<string> OutputExtensions()
    {
        var extensions = new List<string>();
        if (settings.Output.Format != OutputFormat.Midi)
        {
            extensions.Add(GuitarProWriter.Extension);
        }

        if (settings.Output.Format != OutputFormat.GuitarPro)
        {
            extensions.Add(MidiWriter.Extension);
        }

        return extensions;
    }

    private static PartReport CancelledPart(PartPlan part) => new()
    {
        PartNumber = part.PartNumber,
        Status = FileStatus.Cancelled,
        Reason = "Cancelled before this part was written.",
    };

    private FileStatus OverallStatus(FileReport report)
    {
        var failed = report.Parts.FirstOrDefault(part => part.Status == FileStatus.Failed);
        if (failed != null)
        {
            report.Reason = $"Part {failed.PartNumber}: {failed.Reason}";
            return FileStatus.Failed;
        }

        if (report.Parts.Any(part => part.Status == FileStatus.Cancelled))
        {
            return FileStatus.Cancelled;
        }

        if (previewOnly)
        {
            return FileStatus.Success;
        }

        bool wroteSomething = report.Parts.Any(part => part.Status == FileStatus.Success);
        if (!wroteSomething)
        {
            // No parts at all means every bar was empty in the chosen tracks (for example a drum track with no notes).
            report.Reason = report.Parts.Count == 0
                ? "Nothing to save: the chosen tracks have no notes in this song."
                : "All outputs already exist or were the same as earlier parts.";
        }

        return wroteSomething ? FileStatus.Success : FileStatus.Skipped;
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
        public LoadedSong(ScoreSource source, Score score, IReadOnlyList<int> originalBars)
        {
            Source = source;
            Score = score;
            OriginalBars = originalBars;
            Pool = new BarPool(source, score);
        }

        public ScoreSource Source { get; }
        public Score Score { get; }
        public BarPool Pool { get; }
        public IReadOnlyList<int> OriginalBars { get; }
    }
}

/// <summary>Formats 0-based bar lists as 1-based ranges: "1-8, 13-16".</summary>
public static class BarRanges
{
    public static string Format(IReadOnlyList<int> bars)
    {
        var ranges = new List<string>();
        int index = 0;
        while (index < bars.Count)
        {
            int start = bars[index];
            int end = start;
            while (index + 1 < bars.Count && bars[index + 1] == end + 1)
            {
                index++;
                end++;
            }

            ranges.Add(start == end ? $"{start + 1}" : $"{start + 1}-{end + 1}");
            index++;
        }

        return string.Join(", ", ranges);
    }
}
