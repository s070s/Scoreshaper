using System.IO;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Help;
using GuitarProWizard.Core.Settings;
using MeltySynth;

namespace GuitarProWizard.App.Sound;

/// <summary>One file of the export: where it goes and what plays in it.</summary>
public sealed record AudioExportItem(string Path, PlayStart Start);

/// <summary>What the export did: the files made, the plain sentence of why not (then no file is left), or that the person stopped it (then no file is left either).</summary>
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
        try
        {
            var made = items.Select(item => (Item: item, Messages: AudioRender.MessagesOf(item.Start))).Where(found => AudioRender.HasNotes(found.Messages)).ToList();
            if (made.Count == 0)
            {
                return new AudioExportResult([], NothingToHearSentence, false);
            }

            for (int index = 0; index < made.Count; index++)
            {
                int number = index + 1;
                var (item, messages) = made[index];
                var sound = AudioRender.Render(bank, messages, AudioRender.SongMillisecondsOf(item.Start), percent => progress?.Invoke(ProgressLine(number, made.Count, percent)), cancel);
                string temporaryPath = item.Path + SafeFile.TemporaryEnding;
                temporary.Add((temporaryPath, item.Path));
                using (var stream = new FileStream(temporaryPath, FileMode.Create, FileAccess.Write))
                {
                    WavFile.Write(stream, sound);
                }
            }

            cancel.ThrowIfCancellationRequested();
            foreach (var (temporaryPath, path) in temporary)
            {
                File.Move(temporaryPath, path, overwrite: true);
            }

            return new AudioExportResult([.. temporary.Select(file => file.Path)], "", false);
        }
        catch (OperationCanceledException)
        {
            RemoveAll(temporary);
            return new AudioExportResult([], StoppedSentence, true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            RemoveAll(temporary);
            return new AudioExportResult([], ErrorText.Describe(error, "The audio file could not be written") + " No file was made.", false);
        }
    }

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
