using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Help;
using GuitarProWizard.Core.Playback;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Validation;

namespace GuitarProWizard.Core.Export;

/// <summary>The run the dragged rows come from: its settings (the whole song is made with them), its save folder and when it started.</summary>
public sealed record DragJob(WizardSettings Settings, string SaveFolder, DateTime RunStartedUtc);

/// <summary>
/// The MIDI files to drag for a selection of rows. A song row gives one file of the whole song with the run's changes; the part
/// rows together give one file with the parts one after another (a single part stays its own file). Files are made in the
/// "MIDI for dragging" folder inside the save folder; nothing is written anywhere else and nothing is deleted.
/// </summary>
public static class DragSelection
{
    private const string SongProblemStart = "This song cannot be dragged: ";
    private const string PartsProblemStart = "These parts cannot be joined: ";
    private const int MostSameNames = 99;

    /// <summary>The most rows whose files are made before a drag or a copy asks for them: a song row reads its whole song.</summary>
    public const int MostRowsPreparedAhead = 20;

    public const string PreparingText = "Preparing the MIDI files…";
    public const string PreparingForDragText = "Preparing the MIDI files… Drag again when this line says they are ready.";
    public const string ReadyToDragText = "The MIDI files are ready. Drag the selected rows again.";

    public static bool IsPreparedAhead(int rowCount) => rowCount <= MostRowsPreparedAhead;

    /// <summary>Whole-song files first, then the joined file of the selected parts, each once; one sentence about the rows left out. <paramref name="stop"/> is looked at before each row.</summary>
    public static DragList Collect(IEnumerable<DragRow> rows, DragJob job, IProgress<int>? rowStarted = null, CancellationToken stop = default)
    {
        var paths = new List<string>();
        var reasons = new List<string>();
        var parts = new List<(DragRow Row, string MidiPath)>();
        var songsSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var rowList = rows.ToList();
        // Noted before any file is made, so a song saved while the list is being made counts as changed.
        var sourceTimes = WriteTimesOfSources(rowList);
        int started = 0;
        foreach (var row in rowList)
        {
            stop.ThrowIfCancellationRequested();
            rowStarted?.Report(++started);
            if (row.IsSong)
            {
                if (songsSeen.Add(row.SourcePath))
                {
                    AddSong(row, job, paths, reasons);
                }

                continue;
            }

            string reason = DragMidi.FindReason(row, job.SaveFolder, out string? midiPath);
            if (reason.Length > 0)
            {
                reasons.Add(reason);
            }
            else if (!parts.Any(part => part.MidiPath.Equals(midiPath, StringComparison.OrdinalIgnoreCase)))
            {
                parts.Add((row, midiPath!));
            }
        }

        stop.ThrowIfCancellationRequested();
        AddParts(parts, job, paths, reasons);
        return new DragList { Paths = paths, LeftOutCount = reasons.Count, LeftOutText = DragMidi.LeftOutSentence(reasons), SourceTimes = sourceTimes };
    }

    /// <summary>A song row is made from its song; a part row from any of its music files, whichever is the newest then.</summary>
    private static Dictionary<string, DateTime> WriteTimesOfSources(IEnumerable<DragRow> rows) => rows
        .SelectMany(row => row.IsSong ? [row.SourcePath] : row.Outputs.Where(PartPlayback.IsMusicFile))
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToDictionary(path => path, File.GetLastWriteTimeUtc, StringComparer.OrdinalIgnoreCase);

    private static void AddSong(DragRow song, DragJob job, List<string> paths, List<string> reasons)
    {
        if (TryGetWholeSong(song, job, out string? path, out string problem))
        {
            paths.Add(path!);
        }
        else
        {
            reasons.Add(problem);
        }
    }

    private static void AddParts(List<(DragRow Row, string MidiPath)> parts, DragJob job, List<string> paths, List<string> reasons)
    {
        if (parts.Count == 0)
        {
            return;
        }

        if (parts.Count == 1)
        {
            paths.Add(parts[0].MidiPath);
            return;
        }

        if (TryGetJoined(parts, job, out string? path, out string problem))
        {
            paths.Add(path!);
        }
        else
        {
            reasons.AddRange(parts.Select(_ => problem));
        }
    }

    /// <summary>The MIDI of the whole song with the run's changes, in the mirrored subfolder of the drag folder; an earlier one that is not older than the song and the run is reused.</summary>
    public static bool TryGetWholeSong(DragRow song, DragJob job, out string? midiPath, out string problem)
    {
        midiPath = null;
        problem = WhySongNotDraggable(song.Status);
        if (problem.Length == 0 && !Directory.Exists(job.SaveFolder))
        {
            problem = "the save folder is not there.";
        }

        if (problem.Length > 0)
        {
            problem = SongProblemStart + problem;
            return false;
        }

        try
        {
            var processor = new SongProcessor(job.Settings, false, new HashSet<string>());
            string folder = MirroredFolder(job.SaveFolder, song.RelativePath);
            string name = FileNamer.FitFileName(folder, processor.WholeSongName(song.SourcePath), MidiWriter.Extension + SafeFile.TemporaryEnding);
            string target = Path.Combine(folder, name + MidiWriter.Extension);
            if ((target + SafeFile.TemporaryEnding).Length > DragMidi.LongestPath)
            {
                problem = SongProblemStart + $"the path of its MIDI file would be longer than {DragMidi.LongestPath} characters.";
                return false;
            }

            if (IsNotOlderThanSongAndRun(target, song.SourcePath, job))
            {
                midiPath = target;
                return true;
            }

            if (!processor.TryMakeWholeSongMidi(song.SourcePath, song.RelativePath, out byte[] midi, out string madeProblem))
            {
                problem = SongProblemStart + madeProblem;
                return false;
            }

            Directory.CreateDirectory(folder);
            SafeFile.WriteAllBytes(target, midi);
            midiPath = target;
            return true;
        }
        catch (Exception error)
        {
            // Any reader, writer or disk failure means this one song cannot be dragged; the window shows the sentence, never a crash.
            problem = SongProblemStart + ErrorText.Reason(error, ErrorText.TryAgainOrSupport);
            return false;
        }
    }

    private static bool IsNotOlderThanSongAndRun(string target, string sourcePath, DragJob job)
    {
        if (!File.Exists(target))
        {
            return false;
        }

        var newest = new[] { File.GetLastWriteTimeUtc(sourcePath), job.RunStartedUtc }.Max();
        return File.GetLastWriteTimeUtc(target) >= newest;
    }

    private static string WhySongNotDraggable(FileStatus status) => status switch
    {
        FileStatus.Pending => "it is only planned, so there is no file yet.",
        FileStatus.Processing => "it is still being made.",
        FileStatus.Failed => "it failed, so there is no file to drag.",
        FileStatus.Skipped => "it was skipped, so there is no file to drag.",
        FileStatus.Cancelled => "it was stopped before its files were written.",
        _ => "",
    };

    private static string MirroredFolder(string saveFolder, string relativePath) =>
        Path.GetFullPath(Path.Combine(saveFolder, DragMidi.FolderName, Path.GetDirectoryName(relativePath) ?? ""));

    /// <summary>One file with the parts one after another in the given (table) order, gap bars from the settings between them.</summary>
    private static bool TryGetJoined(List<(DragRow Row, string MidiPath)> parts, DragJob job, out string? midiPath, out string problem)
    {
        midiPath = null;
        problem = "";
        try
        {
            var partFiles = parts.Select(part => File.ReadAllBytes(part.MidiPath)).ToList();
            byte[] joined = MidiJoiner.Join(partFiles, job.Settings.Output.DragGapBars);
            string check = OutputValidator.CheckMidi(joined);
            if (check.Length > 0)
            {
                problem = PartsProblemStart + check;
                return false;
            }

            var rows = parts.Select(part => part.Row).ToList();
            bool sameSong = rows.Select(row => row.SourcePath).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 1;
            string folder = MirroredFolder(job.SaveFolder, sameSong ? rows[0].RelativePath : "");
            midiPath = WriteUnusedName(folder, JoinedName(rows), joined, out problem);
            problem = problem.Length > 0 ? PartsProblemStart + problem : "";
            return midiPath != null;
        }
        catch (Exception error)
        {
            problem = PartsProblemStart + ErrorText.Reason(error, ErrorText.TryAgainOrSupport);
            return false;
        }
    }

    /// <summary>"Song parts 1-4" (the numbers are listed when they are not in a row), "5 parts from 2 songs" across songs.</summary>
    internal static string JoinedName(IReadOnlyList<DragRow> rows)
    {
        var songs = rows.Select(row => row.SourcePath).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (songs.Count > 1)
        {
            return $"{rows.Count} parts from {songs.Count} songs";
        }

        string song = FileNamer.SafeName(FileNamer.Shorten(Path.GetFileNameWithoutExtension(songs[0]), FileNamer.MaxSongNameLength));
        var numbers = rows.Select(row => row.PartNumber).ToList();
        bool inARow = numbers.Zip(numbers.Skip(1), (before, after) => after == before + 1).All(isNext => isNext);
        string numberText = inARow ? $"{numbers[0]}-{numbers[^1]}" : string.Join(",", numbers);
        return $"{song} parts {numberText}";
    }

    /// <summary>
    /// Writes the file under the name, or "name (2)", "name (3)" and so on when a file of that name holds other music, so a file that a
    /// music program still uses is never written over. A file of that name with exactly this music is used as it is.
    /// </summary>
    private static string? WriteUnusedName(string folder, string name, byte[] bytes, out string problem)
    {
        problem = "";
        string fittedName = FileNamer.FitFileName(folder, name, $" ({MostSameNames}){MidiWriter.Extension}{SafeFile.TemporaryEnding}");
        for (int number = 1; number <= MostSameNames; number++)
        {
            string numberText = number == 1 ? "" : $" ({number})";
            string path = Path.Combine(folder, fittedName + numberText + MidiWriter.Extension);
            if ((path + SafeFile.TemporaryEnding).Length > DragMidi.LongestPath)
            {
                problem = $"the path of its MIDI file would be longer than {DragMidi.LongestPath} characters.";
                return null;
            }

            if (!File.Exists(path))
            {
                Directory.CreateDirectory(folder);
                SafeFile.WriteAllBytes(path, bytes);
                return path;
            }

            if (HasSameBytes(path, bytes))
            {
                return path;
            }
        }

        problem = "too many files with this name are in the drag folder.";
        return null;
    }

    private static bool HasSameBytes(string path, byte[] bytes)
    {
        try
        {
            return File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes);
        }
        catch (IOException)
        {
            // Open in another program: it counts as in use, so the music goes to another name.
            return false;
        }
    }
}
