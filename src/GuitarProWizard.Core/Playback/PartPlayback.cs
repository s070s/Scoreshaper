using System.Text.RegularExpressions;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Help;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Midi;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Playback;

/// <summary>
/// Which file of a written part to play and how to read it. Listen-only: nothing is written anywhere; a Guitar Pro file
/// is turned into MIDI in memory, so a later run can overwrite the output while it plays.
/// </summary>
public static partial class PartPlayback
{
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
    /// The files a part's row can play, drag and open: those the run wrote and, for a finished part, those that were there already and hold
    /// the same bars. Only for reading: what the run may delete stays <see cref="PartReport.Outputs"/>.
    /// </summary>
    public static IReadOnlyList<string> FilesOf(PartReport part) => part.Status == FileStatus.Success
        ? [.. part.Outputs, .. part.ExistingFiles.Except(part.ExistingFilesWithOtherBars)]
        : [.. part.Outputs];

    /// <summary>
    /// The existing file to play: the one at full speed before practice-speed files and the speed-up file, and MIDI
    /// before Guitar Pro, unless the Guitar Pro file is newer than its MIDI (it was corrected since); null when no such
    /// file exists.
    /// </summary>
    public static string? ChooseFile(IReadOnlyList<string> outputs)
    {
        string? chosen = outputs
            .Where(output => IsMusicFile(output) && File.Exists(output))
            .OrderBy(SpeedRank)
            .ThenBy(output => IsMidi(output) ? 0 : 1)
            .FirstOrDefault();
        return chosen != null && IsMidi(chosen) ? NewerGuitarPro(chosen, outputs) ?? chosen : chosen;
    }

    /// <summary>When the file that Play and the strip read was written; null when there is none.</summary>
    public static DateTime? WriteTimeOf(IReadOnlyList<string> outputs) =>
        ChooseFile(outputs) is { } chosen ? File.GetLastWriteTimeUtc(chosen) : null;

    /// <summary>The strip's picture was made from another state of the file: it was written again, or it is gone.</summary>
    public static bool IsPictureOld(DateTime? atPicture, DateTime? now) => atPicture != now;

    /// <summary>The part's Guitar Pro file of the same name when it was written after this MIDI file, otherwise null.</summary>
    private static string? NewerGuitarPro(string midiPath, IReadOnlyList<string> outputs)
    {
        string guitarPro = Path.ChangeExtension(midiPath, GuitarProWriter.Extension);
        bool isNewer = outputs.Contains(guitarPro, StringComparer.OrdinalIgnoreCase) && File.Exists(guitarPro)
            && File.GetLastWriteTimeUtc(guitarPro) > File.GetLastWriteTimeUtc(midiPath);
        return isNewer ? guitarPro : null;
    }

    /// <summary>
    /// Reads the notes of the same file Play would play, for the preview strip. Nothing is written anywhere: a Guitar
    /// Pro file is converted in memory with the same writer. Problem is a short plain sentence when it cannot be read.
    /// </summary>
    public static bool TryReadSong(IReadOnlyList<string> outputs, out MidiSong? song, out string problem) =>
        TryReadSong(outputs, out song, out _, out problem);

    /// <summary>The same, and the bars in the order they are heard; empty when the file that is read does not tell them.</summary>
    public static bool TryReadSong(IReadOnlyList<string> outputs, out MidiSong? song, out IReadOnlyList<PlayedMasterBar> playedBars, out string problem)
    {
        song = null;
        playedBars = [];
        if (!TryChoose(outputs, out string? chosen, out problem))
        {
            return false;
        }

        try
        {
            byte[] bytes;
            if (IsMidi(chosen!))
            {
                bytes = File.ReadAllBytes(chosen!);
                playedBars = BarsOfTheSongBeside(chosen!);
            }
            else
            {
                bytes = MidiWriter.ToBytes(ScoreReader.LoadFile(chosen!), out playedBars);
            }

            song = MidiFileReader.Read(bytes);
            return true;
        }
        catch (Exception error)
        {
            // Any reader failure means this one part cannot be shown; the strip shows the sentence, never a crash.
            problem = ErrorText.Describe(error, "This part cannot be shown", ErrorText.TryAgainOrSupport);
            return false;
        }
    }

    // A MIDI file holds its repeats written out, so the bar numbers come from the Guitar Pro file of the same name.
    private static IReadOnlyList<PlayedMasterBar> BarsOfTheSongBeside(string midiPath)
    {
        string guitarPro = Path.ChangeExtension(midiPath, GuitarProWriter.Extension);
        if (!File.Exists(guitarPro))
        {
            return [];
        }

        try
        {
            MidiWriter.ToBytes(ScoreReader.LoadFile(guitarPro), out var playedBars);
            return playedBars;
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            // Only the bar numbers are missing then: the part plays and shows as before, without a message.
            return [];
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

    internal static int SpeedRank(string path)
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
