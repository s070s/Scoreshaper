using AlphaTab.Model;
using GuitarProWizard.Core.Audio;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Midi;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Core.Validation;

namespace GuitarProWizard.Core.Editing;

/// <summary>Where a song's file is, so saving later can offer the right folder.</summary>
public enum SongPlace { New, SongsFolder, SaveFolder, Elsewhere, TemporaryCopy }

/// <summary>
/// A song in the editor: its file ("" for a new song), its place, what the opening warned about and the bars whose length is wrong (shown, never changed).
/// <paramref name="Notice"/> is the sentence the Editor shows once the song is open ("" for none): what the opening warned about, or that a text tab's rhythm is a guess.
/// <paramref name="Information"/> is a sentence that is only good to know, shown once after opening ("" for none).
/// <paramref name="Stamp"/> is what the file looked like when it was read or last written (null for a new song).
/// </summary>
public sealed record EditorSong(Score Score, string FilePath, SongPlace Place, IReadOnlyList<string> Warnings, IReadOnlyList<BarLengthProblem> LengthProblems,
    AudioCheck? AudioCheck = null, string Notice = "", string Information = "", FileStamp? Stamp = null, bool HasOwnMarks = false);

/// <summary>The opened or new song, or the plain sentence of why there is none.</summary>
public sealed record EditorSongResult(EditorSong? Song, string Message);

/// <summary>Starts an empty song or opens a song file for editing, and adds the tracks of a MIDI file to the open song.</summary>
public static class EditorSongs
{
    /// <summary>Whether the path names the open song's own file; never for a song that has no file yet.</summary>
    public static bool IsSameSong(string openPath, string path) => openPath.Length > 0 && SongFiles.SamePath(openPath, path);

    private const int AcousticGuitar = 25;
    private const int DefaultBeats = 4;
    private const int DefaultUnit = 4;
    public const double DefaultTempo = 120;
    private const int MostWarningsNamed = 3;
    private const string KeepTheMidiFile = "Save it under another name to keep the original file.";

    // A one-track song with one whole rest; its track is replaced by the one the musician chose.
    private const string StartSong = "\\title \"Untitled\" . \\track \"Start\" :1 r |";

    /// <summary>
    /// A song with one empty bar and one track (a guitar with staff and tab by default), in C/Am, 4/4 and 120 bpm by default; the Transcriber and Copyright are the New song settings;
    /// a pickup (in sixteenths, 0 for none) makes the first bar shorter. A <paramref name="template"/> gives the tracks instead (their names, sounds and tunings, in order); the key, time,
    /// pickup and tempo are still the ones asked for.
    /// </summary>
    public static EditorSongResult CreateEmpty(string title, InstrumentFamily family = InstrumentFamily.Guitars, int program = AcousticGuitar,
        MusicalKey? key = null, bool isMinor = false, int beats = DefaultBeats, int unit = DefaultUnit, double tempo = DefaultTempo,
        string transcriber = "", string copyright = "", int pickup = 0, SongTemplate? template = null)
    {
        var tracks = template?.Tracks ?? [new TemplateTrack(family == InstrumentFamily.Guitars ? "Guitar" : family.ToString(), family, program)];
        if (tracks.Count == 0)
        {
            return new EditorSongResult(null, "The template has no track.");
        }

        var score = ScoreReader.ImportAlphaTex(StartSong);
        score.Title = title;
        score.Stylesheet.BarNumberDisplay = BarNumberDisplay.FirstOfSystem; // the New song default: a small number on the first bar of each line
        score.Tab = Shortened(transcriber);
        score.Copyright = Shortened(copyright);
        // The start track goes right after the first track came, so it takes no channel away from the others.
        var steps = new List<IEditCommand>([.. tracks.Select(track => new AddTrackCommand(track.Family, track.Program, track.Name, track.Tuning))]);
        steps.Insert(1, new DeleteTrackCommand(0));
        if (beats != DefaultBeats || unit != DefaultUnit)
        {
            steps.Add(new TimeSignatureCommand(0, beats, unit));
        }

        if (pickup != 0)
        {
            steps.Add(new PickupBarCommand(pickup));
        }

        steps.Add(new TempoCommand(0, tempo));
        if (key is { Signature: not 0 } || isMinor)
        {
            steps.Add(new KeySignatureCommand(0, key ?? default, isMinor));
        }

        int addedTracks = 0;
        foreach (var step in steps)
        {
            var result = step.Apply(score);
            if (!result.Success)
            {
                return new EditorSongResult(null, result.Message);
            }

            if (step is AddTrackCommand)
            {
                GiveCapoAndSecondStaff(score, tracks[addedTracks++]);
            }

            // Numbered again after every step, so the next track always finds a free channel.
            ChannelFixer.Number(score);
        }

        return new EditorSongResult(new EditorSong(score, "", SongPlace.New, [], []), "");
    }

    /// <summary>What a template keeps beside the sound and tuning, for the track that was just added: the capo on its strings, or else an empty second staff.</summary>
    private static void GiveCapoAndSecondStaff(Score score, TemplateTrack kept)
    {
        var track = score.Tracks[^1];
        var first = track.Staves[0];
        if (first.IsStringed)
        {
            first.Capo = kept.Capo;
            return;
        }

        if (!kept.HasTwoStaves)
        {
            return;
        }

        var lower = SetStavesCommand.AddEmptyLowerStaff(score, track);
        InsertBarsCommand.FillWithRests(lower.Bars.ToList());
        BarRules.Finish(lower.Bars);
    }

    /// <summary>The start text of a new song (the New song settings), cut to the length the Song information window allows.</summary>
    private static string Shortened(string text) => TextCut.At(text, SongInformation.MostCharacters);

    /// <summary>
    /// Opens any song file the batch run reads, the way the run reads it; a reading problem gives the plain sentence.
    /// <paramref name="temporaryFolders"/> stands for Windows' own (<see cref="OpenedPlaceOf"/>).
    /// </summary>
    public static EditorSongResult Open(
        string path, string songsFolder, string saveFolder, string[]? temporaryFolders = null,
        Func<byte[], List<string>, Score>? readScore = null, Func<Exception, string, string>? writeLog = null)
    {
        var warnings = new List<string>();
        Score score;
        string notice = "";
        string information = "";
        bool isMidi = false;
        FileStamp? stamp = null;
        try
        {
            // The time is taken before the read: a change during the read then differs from the stamp and is compared by content.
            var lastWrite = File.GetLastWriteTimeUtc(path);
            byte[] bytes = ScoreReader.ReadSongFile(path);
            stamp = FileStamp.Of(bytes, lastWrite);
            if (TextTabReader.HasTextEnding(path))
            {
                var tab = TextTabReader.Read(bytes, Path.GetFileNameWithoutExtension(path));
                if (tab.Score is null)
                {
                    return new EditorSongResult(null, NoticeNames.About(path, tab.Message));
                }

                score = tab.Score;
                notice = $"{TextTabNotice(tab.IgnoredLines, SongCheck.Run(score).Count, tab.RowsWithoutNumbers, tab.TracksOfThoseRows, tab.UnusedSettingLine)} {tab.ReaderNotice}".TrimEnd();
            }
            else
            {
                isMidi = MidiImporter.IsMidi(bytes);
                // High frets lose nothing and Check song lists them, so the opening does not warn about them.
                score = readScore?.Invoke(bytes, warnings) ?? SongProcessor.ReadScore(bytes, warnings, out _, warnsOfNoteRange: false);
                information = SimplifiedCurves.Sentence(bytes);
            }
        }
        catch (Exception error)
        {
            return new EditorSongResult(null, NoticeNames.About(path, ReadFailures.DescribeAndLog(error, path, Path.GetFileName(path), writeLog)));
        }

        var place = OpenedPlaceOf(path, songsFolder, saveFolder, temporaryFolders);
        JumpCheck.RememberOpened(score);
        // Read before the notice is made: a check list that cannot be read adds a warning of its own.
        var audioCheck = ReadAudioCheck(path, warnings);
        notice = NoticeOf(notice, warnings, isMidi);
        return new EditorSongResult(new EditorSong(score, path, place, warnings, BarRules.FindLengthProblems(score), audioCheck, notice, information, stamp), "");
    }

    /// <summary>The message about a song that could not be read, with the song that stays on the screen ("" for none).</summary>
    public static string WithOpenSong(string message, string openSongName) =>
        openSongName.Length == 0 ? message : NoticeNames.WithName($"{message} {openSongName} is still open.", openSongName);

    /// <summary>The text tab's sentences and the first warnings of the opening; a MIDI file that lost something also says how to keep it.</summary>
    private static string NoticeOf(string textTabNotice, List<string> warnings, bool isMidi)
    {
        var sentences = new List<string>();
        if (textTabNotice.Length > 0)
        {
            sentences.Add(textTabNotice);
        }

        sentences.AddRange(warnings.Take(MostWarningsNamed));
        if (warnings.Count > MostWarningsNamed)
        {
            sentences.Add($"And {warnings.Count - MostWarningsNamed} more.");
        }

        if (isMidi && warnings.Count > 0)
        {
            sentences.Add(KeepTheMidiFile);
        }

        return string.Join(" ", sentences);
    }

    /// <summary>
    /// The notice after a text tab was opened: the rhythm came from the spacing, how rows without bar numbers were joined, the lines that were not part of a
    /// tab, and what the Song check found.
    /// </summary>
    public static string TextTabNotice(int ignoredLines, int checkProblems, int rowsWithoutNumbers = 0, int tracksOfThoseRows = 0, string unusedSettingLine = "")
    {
        var sentences = new List<string> { "Opened as a text tab. Check the rhythm: every note's length comes from the spacing, rounded to the nearest eighth; a bar with more notes than eighths is read in sixteenths." };
        // Only when rows were put together: two instruments without names cannot be told from two rows of one.
        if (rowsWithoutNumbers > tracksOfThoseRows)
        {
            string tracks = tracksOfThoseRows == 1 ? "one track" : $"{tracksOfThoseRows} tracks";
            sentences.Add($"{rowsWithoutNumbers} rows were read as {tracks}.");
        }

        if (ignoredLines > 0)
        {
            sentences.Add(ignoredLines == 1 ? "1 other line of the text was ignored." : $"{ignoredLines} other lines of the text were ignored.");
        }

        if (unusedSettingLine.Length > 0)
        {
            sentences.Add($"The line \"{unusedSettingLine}\" was not used: set the tuning and the capo in the Track menu, with Keep the frets.");
        }

        if (checkProblems > 0)
        {
            string count = checkProblems == 1 ? "1 problem" : $"{checkProblems} problems";
            sentences.Add($"The Song check found {count}: open Check song… in the Check menu.");
        }

        return string.Join(" ", sentences);
    }

    /// <summary>The song file's list of notes to check; a list that cannot be read opens the song as an ordinary one, and the warning says so.</summary>
    private static AudioCheck? ReadAudioCheck(string path, List<string> warnings)
    {
        try
        {
            return AudioCheckFile.Read(path);
        }
        catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            warnings.Add("The list of notes to check in this file cannot be read, so the song opens as an ordinary song.");
            return null;
        }
    }

    internal static SongPlace PlaceOf(string path, string songsFolder, string saveFolder)
    {
        if (IsInside(path, saveFolder))
        {
            return SongPlace.SaveFolder;
        }

        return IsInside(path, songsFolder) ? SongPlace.SongsFolder : SongPlace.Elsewhere;
    }

    /// <summary>
    /// The place of a file as it is opened. A phone or a zip program hands over a copy below a temporary folder of Windows, which is no
    /// lasting home; the songs and save folders are asked first. A file saved there on purpose keeps <see cref="PlaceOf"/>.
    /// </summary>
    public static SongPlace OpenedPlaceOf(string path, string songsFolder, string saveFolder, string[]? temporaryFolders = null)
    {
        var place = PlaceOf(path, songsFolder, saveFolder);
        if (place != SongPlace.Elsewhere)
        {
            return place;
        }

        temporaryFolders ??= [Path.GetTempPath(), Environment.GetFolderPath(Environment.SpecialFolder.InternetCache)];
        return temporaryFolders.Any(folder => folder.Length > 0 && IsInside(path, folder)) ? SongPlace.TemporaryCopy : place;
    }

    /// <summary>The sentences the Editor shows once a song is open: a temporary copy says so before what the opening warned about.</summary>
    public static string OpeningNotice(EditorSong song) =>
        song.Place == SongPlace.TemporaryCopy ? $"{TemporaryCopyNotice} {song.Notice}".TrimEnd() : song.Notice;

    private const string TemporaryCopyNotice = "This song is a temporary copy from a phone or another program. Save asks for a folder to keep it in.";

    private static bool IsInside(string path, string folder) => SourceScanner.IsSameOrInside(path, folder);
}
