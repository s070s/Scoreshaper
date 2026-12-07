using System.Text.RegularExpressions;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Midi;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Playback;

/// <summary>The temporary MIDI copy to play for one part; Dispose deletes it and its folder.</summary>
public sealed class PlayableMidi : IDisposable
{
    private readonly string? temporaryFolder;

    public PlayableMidi(string path, string? temporaryFolder = null)
    {
        Path = path;
        this.temporaryFolder = temporaryFolder;
    }

    public string Path { get; }

    /// <summary>Removes the temporary MIDI file and its folder.</summary>
    public void Dispose()
    {
        if (temporaryFolder == null)
        {
            return;
        }

        try
        {
            Directory.Delete(temporaryFolder, true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // A temp file that is still in use is removed by the system's own temp clean-up later; playback must not fail on it.
        }
    }
}

/// <summary>
/// Which file of a written part to play and how to make it playable. Listen-only: nothing is written into the output
/// folder; every part plays from a temporary MIDI in the temp folder (a copy of its .mid, or one made from its Guitar
/// Pro file), so a later run can overwrite the output while it plays.
/// </summary>
public static partial class PartPlayback
{
    public const string TempFolderName = "ScoreShaper-play";

    private static readonly TimeSpan StaleAfter = TimeSpan.FromDays(1);

    private const string NoMusicFileText = "This part has no MIDI or Guitar Pro file to play.";

    // Files of a practice speed end in " (70%)" (the full-speed file next to other speeds in " (100%)"), the speed-up file in " (speed-up)"; "Add number" may append " (2)".
    [GeneratedRegex(@" \((\d+%|speed-up)\)( \(\d+\))?$")]
    internal static partial Regex SpeedEnding();

    /// <summary>"" when the part can be played, otherwise a plain sentence that says why not (shown as the Play tooltip).</summary>
    public static string WhyNotPlayable(FileStatus status, IReadOnlyList<string> outputs) => status switch
    {
        FileStatus.Pending => "Preview only shows the plan. Press Process, then play a part.",
        FileStatus.Processing => "This part is still being made.",
        FileStatus.Failed => "This part failed, so there is no file to play.",
        FileStatus.Skipped => "This part was skipped, so there is no new file to play.",
        FileStatus.Cancelled => "This part was stopped before its files were written.",
        _ => outputs.Any(IsMusicFile) ? "" : NoMusicFileText,
    };

    /// <summary>
    /// The existing file to play: the one at full speed before practice-speed files and the speed-up file, and MIDI
    /// before Guitar Pro; null when no such file exists.
    /// </summary>
    public static string? ChooseFile(IReadOnlyList<string> outputs) => outputs
        .Where(output => IsMusicFile(output) && File.Exists(output))
        .OrderBy(SpeedRank)
        .ThenBy(output => IsMidi(output) ? 0 : 1)
        .FirstOrDefault();

    /// <summary>Finds or makes the MIDI to play. Problem is a short plain sentence when the part cannot be played.</summary>
    public static bool TryPrepare(IReadOnlyList<string> outputs, out PlayableMidi? playable, out string problem, string? tempRoot = null)
    {
        playable = null;
        if (!TryChoose(outputs, out string? chosen, out problem))
        {
            return false;
        }

        string root = tempRoot ?? Path.Combine(Path.GetTempPath(), TempFolderName);
        if (IsMidi(chosen!))
        {
            return TryCopyMidi(chosen!, root, out playable, out problem);
        }

        return TryMakeTemporaryMidi(chosen!, root, out playable, out problem);
    }

    /// <summary>
    /// Reads the notes of the same file Play would play, for the preview strip. Nothing is written anywhere: a Guitar
    /// Pro file is converted in memory with the same writer. Problem is a short plain sentence when it cannot be read.
    /// </summary>
    public static bool TryReadSong(IReadOnlyList<string> outputs, out MidiSong? song, out string problem)
    {
        song = null;
        if (!TryChoose(outputs, out string? chosen, out problem))
        {
            return false;
        }

        try
        {
            song = MidiFileReader.Read(MidiBytesOf(chosen!));
            return true;
        }
        catch (Exception error)
        {
            // Any reader failure means this one part cannot be shown; the strip shows the sentence, never a crash.
            problem = $"This part cannot be shown: {error.Message}";
            return false;
        }
    }

    internal static bool TryChoose(IReadOnlyList<string> outputs, out string? chosen, out string problem)
    {
        chosen = null;
        problem = "";
        var musicFiles = outputs.Where(IsMusicFile).ToList();
        if (musicFiles.Count == 0)
        {
            problem = NoMusicFileText;
            return false;
        }

        chosen = ChooseFile(outputs);
        if (chosen == null)
        {
            problem = $"The file {Path.GetFileName(musicFiles[0])} is not there any more.";
            return false;
        }

        return true;
    }

    // The player keeps its file open for about a second after it stops, which would block a run that overwrites the
    // part, so even a .mid file is played from a copy.
    private static bool TryCopyMidi(string midiPath, string tempRoot, out PlayableMidi? playable, out string problem)
    {
        playable = null;
        problem = "";
        string folder = Path.Combine(tempRoot, Guid.NewGuid().ToString("N"));
        DeleteStaleFolders(tempRoot);
        try
        {
            Directory.CreateDirectory(folder);
            string copyPath = Path.Combine(folder, Path.GetFileName(midiPath));
            File.Copy(midiPath, copyPath);
            playable = new PlayableMidi(copyPath, folder);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            new PlayableMidi("", folder).Dispose();
            problem = $"This part cannot be played: {error.Message}";
            return false;
        }
    }

    private static bool TryMakeTemporaryMidi(string guitarProPath, string tempRoot, out PlayableMidi? playable, out string problem)
    {
        playable = null;
        problem = "";
        string folder = Path.Combine(tempRoot, Guid.NewGuid().ToString("N"));
        DeleteStaleFolders(tempRoot);
        try
        {
            byte[] midi = MidiWriter.ToBytes(ScoreReader.LoadFile(guitarProPath));
            Directory.CreateDirectory(folder);
            string midiPath = Path.Combine(folder, Path.GetFileNameWithoutExtension(guitarProPath) + MidiWriter.Extension);
            File.WriteAllBytes(midiPath, midi);
            playable = new PlayableMidi(midiPath, folder);
            return true;
        }
        catch (Exception error)
        {
            // Any reader or writer failure means this one part cannot be played; the window shows the sentence, never a crash.
            new PlayableMidi("", folder).Dispose();
            problem = $"This part cannot be played: {error.Message}";
            return false;
        }
    }

    /// <summary>A program that was killed or crashed while playing leaves its temp folder; folders of a day ago are removed.</summary>
    internal static void DeleteStaleFolders(string tempRoot)
    {
        if (!Directory.Exists(tempRoot))
        {
            return;
        }

        try
        {
            DateTime oldest = DateTime.UtcNow - StaleAfter;
            foreach (string folder in Directory.GetDirectories(tempRoot).Where(folder => Directory.GetLastWriteTimeUtc(folder) < oldest))
            {
                new PlayableMidi("", folder).Dispose();
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Best-effort clean-up: a folder that cannot be listed now is tried again on the next Play.
        }
    }

    private static int SpeedRank(string path)
    {
        var ending = SpeedEnding().Match(Path.GetFileNameWithoutExtension(path));
        if (!ending.Success)
        {
            return 0;
        }

        string label = ending.Groups[1].Value;
        if (label == OutputVariant.SpeedUpLabel)
        {
            return 2;
        }

        // Next to other speeds the full-speed file is named "(100%)".
        return label == $"{PracticeSpeeds.FullSpeed}%" ? 0 : 1;
    }

    /// <summary>The MIDI bytes of a part's file: the .mid as it is, a Guitar Pro file converted in memory. Can throw.</summary>
    internal static byte[] MidiBytesOf(string path) =>
        IsMidi(path) ? File.ReadAllBytes(path) : MidiWriter.ToBytes(ScoreReader.LoadFile(path));

    internal static bool IsMidi(string path) => Path.GetExtension(path).Equals(MidiWriter.Extension, StringComparison.OrdinalIgnoreCase);

    internal static bool IsMusicFile(string path) =>
        IsMidi(path) || Path.GetExtension(path).Equals(GuitarProWriter.Extension, StringComparison.OrdinalIgnoreCase);
}
