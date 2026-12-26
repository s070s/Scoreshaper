using System.IO;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Help;
using GuitarProWizard.Core.Settings;
using MeltySynth;

namespace GuitarProWizard.App.Sound;

/// <summary>One file of the export: where it goes and what plays in it. <paramref name="IsOneTrack"/> is true for the file of a single track (Each track in its own file).</summary>
public sealed record AudioExportItem(string Path, PlayStart Start, bool IsOneTrack = false);

/// <summary>
/// What the export did: the files made, the plain sentence of why not (the files listed are the ones put in place before it, usually none),
/// or that the person stopped it (then no file is left).
/// </summary>
public sealed record AudioExportResult(IReadOnlyList<string> Files, string Problem, bool WasStopped);

/// <summary>
/// Makes the audio files of an export (File menu, Export as audio…) with the sampled engine; it needs no window, so it runs on a pool thread and the tests run it
/// directly. Each file is rendered and written under a temporary name; only when every file is made are they moved to their names, so a stop or a failure leaves
/// no file behind and an old file with the name is never lost half way.
/// </summary>
public static class AudioExportJob
{
    public const string BuiltInMissingSentence = "ScoreShaper's own sound bank is missing. Put the Sounds folder back next to ScoreShaper.exe, or unzip ScoreShaper again (right-click the zip, Extract All).";

    public const string NothingToHearSentence = "There is no sound to export: every track is muted or has no notes there.";

    public const string StoppedSentence = "Export stopped. No file was made.";

    public const string LoadingLine = "Loading the sounds…";

    public const string TooLongSentence = "This song is too long to make in one go. Export selected bars instead.";

    /// <summary>"" when the sound bank in use can be read, else the plain sentence of why not (checked before the window opens). The bank is the one chosen in Settings, else the one that comes with the app.</summary>
    public static string BankProblem(SoundSettings choice, string builtInPath)
    {
        string problem = SoundBankFile.Problem(BankPathOf(choice, builtInPath));
        return problem.Length > 0 && choice.UsesBuiltInBank ? BuiltInMissingSentence : problem;
    }

    public static string BankPathOf(SoundSettings choice, string builtInPath) => choice.UsesBuiltInBank ? builtInPath : choice.BankPath;

    /// <summary>The progress line: "Making the sound… 40%", or "Making file 2 of 5… 40%" for an export of several files.</summary>
    public static string ProgressLine(int fileNumber, int fileCount, int percent) =>
        fileCount > 1 ? $"Making file {fileNumber} of {fileCount}… {percent}%" : $"Making the sound… {percent}%";

    /// <summary>Reads the bank at <paramref name="bankPath"/> and makes the files; <paramref name="progress"/> gets the line to show (any thread).</summary>
    public static AudioExportResult Run(string bankPath, IReadOnlyList<AudioExportItem> items, Action<string>? progress, CancellationToken cancel)
    {
        string problem = SoundBankFile.Problem(bankPath);
        if (problem.Length > 0)
        {
            return new AudioExportResult([], problem, false);
        }

        progress?.Invoke(LoadingLine);
        SoundFont bank;
        try
        {
            bank = SampledSynth.LoadBank(bankPath);
        }
        catch (Exception)
        {
            // The loader throws a different exception for each kind of damage; they all mean the same to the person.
            return new AudioExportResult([], SoundBankFile.NotABankSentence, false);
        }

        return Run(bank, items, progress, cancel);
    }

    /// <summary>Makes the files with a bank that is read already. A file with no notes in it is not made; when none has, the sentence says so.</summary>
    public static AudioExportResult Run(SoundFont bank, IReadOnlyList<AudioExportItem> items, Action<string>? progress, CancellationToken cancel)
    {
        var temporary = new List<(string Temporary, string Path)>();
        var moved = new List<string>();
        try
        {
            var made = items.Where(item => AudioRender.HasNotes(item.Start, item.IsOneTrack)).ToList();
            if (made.Count == 0)
            {
                return new AudioExportResult([], NothingToHearSentence, false);
            }

            temporary.AddRange(made.Select(item => (item.Path + SafeFile.TemporaryEnding, item.Path)));
            WriteAll(bank, made, progress, cancel);
            cancel.ThrowIfCancellationRequested();
            foreach (var (temporaryPath, path) in temporary)
            {
                File.Move(temporaryPath, path, overwrite: true);
                moved.Add(path);
            }

            return new AudioExportResult(moved, "", false);
        }
        catch (OperationCanceledException)
        {
            RemoveAll(temporary);
            return new AudioExportResult([], StoppedSentence, true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            RemoveAll(temporary);
            return new AudioExportResult(moved, $"{ErrorText.Describe(error, "The audio file could not be written")} {MadeSentence(moved.Count, temporary.Count)}", false);
        }
        catch (OutOfMemoryException)
        {
            // The whole sound of a file is held in memory, so a very long song can be too much for the PC.
            RemoveAll(temporary);
            return new AudioExportResult(moved, TooLongSentence, false);
        }
    }

    /// <summary>
    /// Writes every file under its temporary name. When a sound of one of them is too loud for a file, the others are written again quieter by
    /// the same amount, so together they still give the song's mix. They are rendered again for that: keeping them all would take too much memory.
    /// </summary>
    private static void WriteAll(SoundFont bank, List<AudioExportItem> items, Action<string>? progress, CancellationToken cancel)
    {
        float WriteOne(int index, float? gain)
        {
            var item = items[index];
            var sound = AudioRender.Render(bank, AudioRender.MessagesOf(item.Start), AudioRender.SongMillisecondsOf(item.Start),
                percent => progress?.Invoke(ProgressLine(index + 1, items.Count, percent)), cancel);
            using var stream = new FileStream(item.Path + SafeFile.TemporaryEnding, FileMode.Create, FileAccess.Write);
            float used = gain ?? WavFile.GainOf(sound);
            WavFile.Write(stream, sound, used);
            return used;
        }

        var gains = Enumerable.Range(0, items.Count).Select(index => WriteOne(index, null)).ToList();
        float smallest = gains.Min();
        for (int index = 0; index < items.Count; index++)
        {
            if (gains[index] > smallest)
            {
                WriteOne(index, smallest);
            }
        }
    }

    private static string MadeSentence(int madeCount, int fileCount) => madeCount switch
    {
        0 => "No file was made.",
        1 => $"1 of {fileCount} files was made.",
        _ => $"{madeCount} of {fileCount} files were made.",
    };

    private static void RemoveAll(IEnumerable<(string Temporary, string Path)> files)
    {
        foreach (var (temporaryPath, _) in files)
        {
            try
            {
                File.Delete(temporaryPath);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // The sentence of the first problem is the one to tell.
            }
        }
    }
}
