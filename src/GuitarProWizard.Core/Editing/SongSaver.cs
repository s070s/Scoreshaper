using AlphaTab.Model;
using GuitarProWizard.Core.Audio;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Help;
using GuitarProWizard.Core.Library;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Validation;

namespace GuitarProWizard.Core.Editing;

/// <summary>What a save may do besides writing the song.</summary>
/// <param name="ConfirmedForGood">The musician agreed that the old file is replaced for good; needed only on a drive without a Recycle Bin.</param>
/// <param name="LeaveOutHiddenTracks">MIDI only: tracks that are hidden in the editor are not written.</param>
/// <param name="AudioCheck">The unsure notes of a song made from audio (what <c>AudioReview.Check</c> says now). A Guitar Pro file gets them as its check entry, so it keeps its place in the run rule; a MIDI save can only say how many there are.</param>
public sealed record SaveOptions(bool ConfirmedForGood = false, bool LeaveOutHiddenTracks = false, AudioCheck? AudioCheck = null);

/// <summary>
/// Saves the edited song as Guitar Pro (.gp) or MIDI (.mid): the bytes are written next to the target, reopened and checked, and only then
/// does the new file take the target's name; an old file there goes to the Recycle Bin. Every problem is one plain sentence, nothing half written.
/// The save never changes the song or the editor's file, so a copy and a new file are the same call with another path.
/// </summary>
/// <param name="moveToRecycleBin">The Recycle Bin move (returns "" or why not); tests pass a fake.</param>
/// <param name="hasRecycleBin">Whether the target's drive has a Recycle Bin; tests pass a fake.</param>
/// <param name="makeBytes">The file bytes of a song in a format; tests pass broken ones.</param>
/// <param name="isDemo">The Demo edition never saves.</param>
public sealed class SongSaver(Func<string, string>? moveToRecycleBin = null, Func<string, bool>? hasRecycleBin = null,
    Func<Score, bool, byte[]>? makeBytes = null, bool? isDemo = null)
{
    internal const string CheckingEnding = ".checking";
    private const string KeptCopyEnding = " (saved copy)";
    private const int MoveAttempts = 4;
    private static readonly TimeSpan MoveWait = TimeSpan.FromMilliseconds(100);
    private const int DiskFullCode = 0x70; // ERROR_DISK_FULL
    private const int HandleDiskFullCode = 0x27; // ERROR_HANDLE_DISK_FULL
    public const string DemoMessage = "The Demo does not save songs. The full version saves them as Guitar Pro or MIDI files.";
    internal static readonly string PathTooLongMessage = $"The path of the file would be longer than {DragMidi.LongestPath} characters. Choose a shorter folder or name.";
    private const string OnlyTheseTypes = "A song is saved as a Guitar Pro (.gp) or a MIDI (.mid) file. Choose a name that ends in .gp or .mid.";

    private readonly Func<string, string> moveOldFile = moveToRecycleBin ?? RecycleBin.Move;
    private readonly Func<string, bool> driveHasRecycleBin = hasRecycleBin ?? RecycleBin.HasRecycleBin;
    private readonly bool demo = isDemo ?? ProductInfo.IsDemo;

    /// <summary>True in the Demo edition, which never saves: a tool that would save asks this first, so it refuses before it asks for a file.</summary>
    public bool IsDemo => demo;

    /// <summary>Whether the old file at this path can go to the Recycle Bin when it is replaced.</summary>
    public bool HasRecycleBin(string targetPath) => driveHasRecycleBin(targetPath);

    /// <summary>
    /// A save over a song that was cut off after the old file went leaves only "Song.gp.checking": when that holds a good song it gets the song's
    /// name. Never over a file that is there. True when it did.
    /// </summary>
    public bool FinishCutSave(string path)
    {
        string checkedPath = path + CheckingEnding;
        if (demo || File.Exists(path) || !File.Exists(checkedPath) || !IsGoodSong(checkedPath, path))
        {
            return false;
        }

        try
        {
            File.Move(checkedPath, path);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    // The ending ".checking" says nothing, so the song's own ending tells how the bytes are tried.
    private static bool IsGoodSong(string checkedPath, string songPath)
    {
        bool isGuitarPro = Path.GetExtension(songPath).Equals(GuitarProWriter.Extension, StringComparison.OrdinalIgnoreCase);
        if (!isGuitarPro && !IsMidiPath(songPath))
        {
            return false;
        }

        try
        {
            byte[] bytes = File.ReadAllBytes(checkedPath);
            if (!isGuitarPro)
            {
                return OutputValidator.CheckMidi(bytes).Length == 0;
            }

            ScoreReader.Load(bytes);
            return FileSignatures.IsZip(bytes);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            // A half written file can fail to read in many ways; it then stays as it is.
            return false;
        }
    }

    /// <summary>"" when the song is saved as the file, otherwise why not (the target and any old file are then unchanged).</summary>
    public string Save(Score score, string targetPath, SaveOptions? options = null) => Save(score, targetPath, options, out _);

    /// <summary>
    /// As the other Save. <paramref name="warning"/> is one sentence when a Guitar Pro save rounded per-note MIDI values (velocity, wheel, offsets,
    /// sound length, keyswitch) to notation; for a MIDI save it names what the file does not hold (those values it keeps exact). Else "", also for a failed save.
    /// </summary>
    public string Save(Score score, string targetPath, SaveOptions? options, out string warning)
    {
        warning = "";
        options ??= new SaveOptions();
        string problem = demo ? DemoMessage : CheckTarget(targetPath);
        if (problem.Length > 0)
        {
            return problem;
        }

        bool isMidi = IsMidiPath(targetPath);
        // A MIDI file has no jumps; a Guitar Pro save refuses a jump the musician made unplayable, but a jump that was already broken in the opened file is only warned about.
        var jumpProblems = isMidi ? [] : JumpCheck.Problems(score);
        var newJumpProblem = jumpProblems.FirstOrDefault(jump => !JumpCheck.WasOpenedWith(score, jump));
        if (newJumpProblem is not null)
        {
            return $"Nothing was saved. {newJumpProblem.Text}";
        }

        byte[] bytes;
        Stage2Marks? marksWritten = null;
        var rounding = isMidi ? null : NotePerformanceRounding.Apply(score);
        try
        {
            marksWritten = isMidi ? null : Stage2Marks.Read(score); // as rounded for the file, before Restore
            bytes = (makeBytes ?? ((song, leaveOut) => BytesFor(song, isMidi, leaveOut))).Invoke(score, options.LeaveOutHiddenTracks);
            if (!isMidi && options.AudioCheck is not null)
            {
                bytes = AudioCheckFile.AddTo(bytes, options.AudioCheck);
            }
        }
        catch (Exception error)
        {
            return ErrorText.Describe(error, "The song could not be written");
        }
        finally
        {
            // The rounding changes the song only while its bytes are made; the editor keeps the exact values.
            rounding?.Restore();
        }

        Score? reopened = null;
        string check = isMidi ? OutputValidator.CheckMidi(bytes) : OutputValidator.CheckGuitarPro(bytes, ExpectedFor(score), out reopened);
        if (check.Length > 0)
        {
            return $"Nothing was saved. {check}";
        }

        if (marksWritten is not null && reopened is not null)
        {
            // The same reopened song serves the mark compare; it runs before anything is written.
            var marksBack = Stage2Marks.Read(reopened);
            string lost = marksWritten.LostSentence(marksBack);
            if (lost.Length > 0)
            {
                return lost;
            }

            rounding?.AddParts([.. marksWritten.RoundedParts(marksBack), .. SectionLetters.DuplicateParts(score), .. jumpProblems.Select(jump => jump.WarningPart), .. GuitarProSounds.ChangedParts(score, reopened)]);
        }

        bool replaces = File.Exists(targetPath);
        problem = replaces ? CheckOldFile(targetPath, options) : "";
        problem = problem.Length > 0 ? problem : WriteAndSwap(bytes, targetPath, replaces);
        string saidAfterwards = isMidi ? MidiWarning(score, options.AudioCheck) : rounding?.Warning ?? "";
        warning = problem.Length == 0 ? saidAfterwards : "";
        if (problem.Length == 0)
        {
            // The file cannot hold the tracks' pitch ranges, so they are kept beside it (see TrackRanges).
            TrackRanges.Store.Save(targetPath, score);
            SongParts.Store.Save(targetPath, score);
            TrackColours.Store.Save(targetPath, score);
        }

        return problem;
    }

    private static string MidiWarning(Score score, AudioCheck? check)
    {
        string[] sentences = [MidiSaveLosses.Sentence(score), UncheckedNotes.Sentence(UncheckedNotes.CountIn(check), "file")];
        return string.Join(" ", sentences.Where(sentence => sentence.Length > 0));
    }

    /// <summary>The song as it now is in a file at this path, for a save as: the editor goes on with the new file.</summary>
    public static EditorSong MovedTo(EditorSong song, string path, string songsFolder, string saveFolder) =>
        song with { FilePath = path, Place = EditorSongs.PlaceOf(path, songsFolder, saveFolder) };

    /// <summary>
    /// The song after a write to this path: when it is the song's own file (also a copy saved onto it), the next save compares with what was
    /// written now.
    /// </summary>
    public static EditorSong StampedAfterWrite(EditorSong song, string path) =>
        song.FilePath.Length > 0 && SongFiles.SamePath(song.FilePath, path) ? song with { Stamp = FileStamp.Of(path) } : song;

    private static bool IsMidiPath(string path) => Path.GetExtension(path).Equals(MidiWriter.Extension, StringComparison.OrdinalIgnoreCase);

    private static ExpectedContent ExpectedFor(Score score) => new(score.MasterBars.Count, score.Tracks.Count, ScoreFacts.CountNotes(score));

    private static string CheckTarget(string targetPath)
    {
        string extension = Path.GetExtension(targetPath);
        bool isGuitarPro = extension.Equals(GuitarProWriter.Extension, StringComparison.OrdinalIgnoreCase);
        if (!isGuitarPro && !IsMidiPath(targetPath))
        {
            return OnlyTheseTypes;
        }

        // Only the file's own path counts: .NET writes the longer temporary names without trouble.
        if (DragMidi.IsTooLong(targetPath))
        {
            return PathTooLongMessage;
        }

        string? folder = Path.GetDirectoryName(Path.GetFullPath(targetPath));
        return folder != null && Directory.Exists(folder) ? "" : "The folder is not there. Choose a folder that exists.";
    }

    /// <summary>The old file must be free to replace, and a drive without a Recycle Bin needs the musician's "for good".</summary>
    private string CheckOldFile(string targetPath, SaveOptions options)
    {
        if (!driveHasRecycleBin(targetPath) && !options.ConfirmedForGood)
        {
            return "This drive has no Recycle Bin, so the old file would be gone for good. Nothing was saved.";
        }

        return IsFree(targetPath)
            ? ""
            : $"The file \"{Path.GetFileName(targetPath)}\" cannot be replaced: it is read-only or open in another program. Nothing was saved.";
    }

    /// <summary>Whether the file can be changed now: opening it for writing finds a read-only file and a file open in another program before anything is touched.</summary>
    internal static bool IsFree(string path)
    {
        try
        {
            using var probe = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private string WriteAndSwap(byte[] bytes, string targetPath, bool replaces)
    {
        string checkedPath = targetPath + CheckingEnding;
        bool isOldFileInTheBin = false;
        try
        {
            SafeFile.WriteAllBytes(checkedPath, bytes);
            if (replaces)
            {
                bool goesToTheBin = driveHasRecycleBin(targetPath);
                string moved = goesToTheBin ? moveOldFile(targetPath) : "";
                if (moved.Length > 0)
                {
                    File.Delete(checkedPath);
                    return $"The old file could not be moved to the Recycle Bin, so nothing was saved: {moved}";
                }

                isOldFileInTheBin = goesToTheBin;
            }

            MoveWithRetries(checkedPath, targetPath);
            return "";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            if (isOldFileInTheBin)
            {
                return KeepNewFile(checkedPath, targetPath);
            }

            RemoveQuietly(checkedPath);
            return WriteProblem(error, targetPath);
        }
    }

    /// <summary>A virus scanner or a sync program often holds a new file for a moment, so the move is tried a few times.</summary>
    internal static void MoveWithRetries(string from, string to)
    {
        for (int attempt = 1; attempt < MoveAttempts; attempt++)
        {
            try
            {
                File.Move(from, to, overwrite: true);
                return;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(MoveWait);
            }
        }

        File.Move(from, to, overwrite: true);
    }

    /// <summary>
    /// The old file is gone already, so the checked new one stays. It gets a free name of its own that the Editor can open,
    /// where no later save writes over it.
    /// </summary>
    private static string KeepNewFile(string checkedPath, string targetPath)
    {
        string name = Path.GetFileName(targetPath);
        string copyName = Path.GetFileNameWithoutExtension(targetPath) + KeptCopyEnding + Path.GetExtension(targetPath);
        string copyPath = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(targetPath)) ?? "", copyName);
        string keptPath = FileNamer.ResolveConflict(copyPath, ExistingFileMode.AddNumber, new HashSet<string>()) ?? copyPath;
        try
        {
            File.Move(checkedPath, keptPath);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            keptPath = checkedPath;
        }

        return $"The new version could not be given the name \"{name}\". It is kept as \"{Path.GetFileName(keptPath)}\" in the same folder, "
            + "and the old version is in the Recycle Bin.";
    }

    internal static string WriteProblem(Exception error, string targetPath)
    {
        int code = error.HResult & 0xFFFF;
        if (code is DiskFullCode or HandleDiskFullCode)
        {
            return "The disk is full, so nothing was saved. Free up some space and save again.";
        }

        string name = Path.GetFileName(targetPath);
        return error is UnauthorizedAccessException
            ? $"The file \"{name}\" cannot be written: the folder or the file is read-only or open in another program. Nothing was saved."
            : ErrorText.Describe(error, $"The file \"{name}\" could not be saved");
    }

    private static void RemoveQuietly(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The first problem is the one to tell; a leftover ".checking" file is named by it.
        }
    }

    private static byte[] BytesFor(Score score, bool isMidi, bool leaveOutHiddenTracks)
    {
        if (!isMidi)
        {
            return EmptySpaceFile.Write(score, () => GuitarProWriter.ToBytes(score));
        }

        if (!leaveOutHiddenTracks)
        {
            return MidiWriter.ToBytes(score);
        }

        if (!score.Tracks.Any(track => track.IsVisibleOnMultiTrack))
        {
            throw new InvalidOperationException("every track is hidden.");
        }

        return MidiWriter.ToBytesOfShownTracks(score);
    }
}
