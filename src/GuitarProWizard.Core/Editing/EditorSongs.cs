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
public enum SongPlace { New, SongsFolder, SaveFolder, Elsewhere }

/// <summary>
/// A song in the editor: its file ("" for a new song), its place, what the opening warned about and the bars whose length is wrong (shown, never changed).
/// <paramref name="Notice"/> is the sentence the Editor shows once the song is open ("" for none): what the opening warned about, or that a text tab's rhythm is a guess.
/// <paramref name="Information"/> is a sentence that is only good to know, shown once after opening ("" for none).
/// <paramref name="Stamp"/> is what the file looked like when it was read or last written (null for a new song).
/// </summary>
public sealed record EditorSong(Score Score, string FilePath, SongPlace Place, IReadOnlyList<string> Warnings, IReadOnlyList<BarLengthProblem> LengthProblems,
    AudioCheck? AudioCheck = null, string Notice = "", string Information = "", FileStamp? Stamp = null);

/// <summary>The opened or new song, or the plain sentence of why there is none.</summary>
public sealed record EditorSongResult(EditorSong? Song, string Message);

/// <summary>Starts an empty song or opens a song file for editing, and adds the tracks of a MIDI file to the open song.</summary>
public static class EditorSongs
{
    private const int AcousticGuitar = 25;
    private const int DefaultBeats = 4;
    private const int DefaultUnit = 4;
    public const double DefaultTempo = 120;
    private const string NotMidi = "This is not a MIDI file. Choose a .mid file.";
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

        foreach (var step in steps)
        {
            var result = step.Apply(score);
            if (!result.Success)
            {
                return new EditorSongResult(null, result.Message);
            }

            // Numbered again after every step, so the next track always finds a free channel.
            ChannelFixer.Number(score);
        }

        return new EditorSongResult(new EditorSong(score, "", SongPlace.New, [], []), "");
    }

    /// <summary>The start text of a new song (the New song settings), cut to the length the Song information window allows.</summary>
    private static string Shortened(string text) => text.Length > SongInformation.MostCharacters ? text[..SongInformation.MostCharacters] : text;

    /// <summary>Opens any song file the batch run reads, the way the run reads it; a reading problem gives the plain sentence.</summary>
    public static EditorSongResult Open(string path, string songsFolder, string saveFolder)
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
                    return new EditorSongResult(null, tab.Message);
                }

                score = tab.Score;
                notice = TextTabNotice(tab.IgnoredLines, SongCheck.Run(score).Count, tab.RowsWithoutNumbers, tab.TracksOfThoseRows);
            }
            else
            {
                isMidi = MidiImporter.IsMidi(bytes);
                // High frets lose nothing and Check song lists them, so the opening does not warn about them.
                score = SongProcessor.ReadScore(bytes, warnings, out _, warnsOfNoteRange: false);
                information = SimplifiedCurves.Sentence(bytes);
            }
        }
        catch (Exception error)
        {
            return new EditorSongResult(null, ReadFailures.Describe(error, path));
        }

        var place = IsInside(path, saveFolder) ? SongPlace.SaveFolder : IsInside(path, songsFolder) ? SongPlace.SongsFolder : SongPlace.Elsewhere;
        JumpCheck.RememberOpened(score);
        // Read before the notice is made: a check list that cannot be read adds a warning of its own.
        var audioCheck = ReadAudioCheck(path, warnings);
        notice = NoticeOf(notice, warnings, isMidi);
        return new EditorSongResult(new EditorSong(score, path, place, warnings, BarRules.FindLengthProblems(score), audioCheck, notice, information, stamp), "");
    }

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
    public static string TextTabNotice(int ignoredLines, int checkProblems, int rowsWithoutNumbers = 0, int tracksOfThoseRows = 0)
    {
        var sentences = new List<string> { "Opened as a text tab. Check the rhythm: every note's length comes from the spacing, rounded to the nearest eighth." };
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

    /// <summary>Adds the tracks of a MIDI file after the tracks of the song, as one undo step.</summary>
    public static EditResult AddMidiTracks(EditHistory history, string midiPath)
    {
        Score midi;
        try
        {
            byte[] bytes = ScoreReader.ReadSongFile(midiPath);
            if (!MidiImporter.IsMidi(bytes))
            {
                return EditResult.Refused(NotMidi);
            }

            midi = MidiImporter.ToScore(bytes, []);
        }
        catch (Exception error)
        {
            return EditResult.Refused(ReadFailures.Describe(error, midiPath));
        }

        return history.Do(new AddMidiTracksCommand(midi));
    }

    internal static SongPlace PlaceOf(string path, string songsFolder, string saveFolder)
    {
        if (IsInside(path, saveFolder))
        {
            return SongPlace.SaveFolder;
        }

        return IsInside(path, songsFolder) ? SongPlace.SongsFolder : SongPlace.Elsewhere;
    }

    private static bool IsInside(string path, string folder) => SourceScanner.IsSameOrInside(path, folder);
}

/// <summary>
/// Adds the tracks of a MIDI file (read as a song) after the song's tracks, from bar 1. The shorter side gets empty bars.
/// Refused when the time signatures or tempos of the two differ, because the new tracks would not line up with the song.
/// </summary>
public sealed class AddMidiTracksCommand(Score midi) : IEditCommand
{
    private const string NoChannels = "There are too many tracks for one MIDI file (16 at most): delete a track first.";

    private List<Track> added = [];
    private InsertBarsCommand? insertedBars;

    public string Description => "Add MIDI tracks";

    public EditResult Apply(Score score)
    {
        string problem = Mismatch(score);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        added = [];
        insertedBars = null;
        int missing = midi.MasterBars.Count - score.MasterBars.Count;
        if (missing != 0)
        {
            // The shorter side gets empty bars with the time signature of its last bar, which Mismatch proved is the right one.
            var shorter = missing > 0 ? score : midi;
            var inserting = new InsertBarsCommand(shorter.MasterBars.Count, Math.Abs(missing));
            var result = inserting.Apply(shorter);
            if (!result.Success)
            {
                return result;
            }

            insertedBars = missing > 0 ? inserting : null;
        }

        NumberIdsAfter(score);
        foreach (var track in midi.Tracks.ToList())
        {
            bool isDrums = track.Staves.Any(staff => staff.IsPercussion);
            var channels = TrackLayout.FreeChannels(score);
            if (!isDrums && channels is null)
            {
                Undo(score);
                return EditResult.Refused(NoChannels);
            }

            if (!isDrums)
            {
                track.PlaybackInfo.PrimaryChannel = channels!.Value.Primary;
                track.PlaybackInfo.SecondaryChannel = channels.Value.Secondary;
            }

            score.AddTrack(track);
            added.Add(track);
        }

        BarLayout.Relink(score);
        BarRules.Finish(added.SelectMany(track => track.Staves).SelectMany(staff => staff.Bars));
        return EditResult.Done(Enumerable.Range(0, score.MasterBars.Count).ToList());
    }

    public void Undo(Score score)
    {
        // The tracks go first: taking bars away from the song would take them from the new tracks too.
        TrackLayout.SetOrder(score, score.Tracks.Where(track => !added.Contains(track)));
        insertedBars?.Undo(score);
    }

    /// <summary>"" when the time signatures and tempos agree; the longer side's extra bars are compared with the shorter side's last bar.</summary>
    private string Mismatch(Score song)
    {
        for (int index = 0; index < Math.Max(song.MasterBars.Count, midi.MasterBars.Count); index++)
        {
            var songBar = song.MasterBars[Math.Min(index, song.MasterBars.Count - 1)];
            var midiBar = midi.MasterBars[Math.Min(index, midi.MasterBars.Count - 1)];
            if (songBar.TimeSignatureNumerator != midiBar.TimeSignatureNumerator || songBar.TimeSignatureDenominator != midiBar.TimeSignatureDenominator)
            {
                return $"Bar {index + 1} is {songBar.TimeSignatureNumerator}/{songBar.TimeSignatureDenominator} in the song but {midiBar.TimeSignatureNumerator}/{midiBar.TimeSignatureDenominator} in the MIDI file. Make them the same first.";
            }
        }

        int shared = Math.Min(song.MasterBars.Count, midi.MasterBars.Count);
        var songTempos = TempoMarks(song);
        var midiTempos = TempoMarks(midi);
        bool sameTempos = songTempos.Where(mark => mark.Bar < shared).SequenceEqual(midiTempos.Where(mark => mark.Bar < shared));
        // Tempo marks of the MIDI file's extra bars would be lost, so they must say what the song's last tempo already says.
        bool extraMarksAgree = midiTempos.Where(mark => mark.Bar >= shared).All(mark => mark.Value == songTempos[^1].Value);
        return sameTempos && extraMarksAgree ? "" : "The tempo of the MIDI file is not the tempo of the song. Make them the same first.";
    }

    /// <summary>Every tempo mark as (bar, place in the bar, beats per minute); the song's start tempo stands for a first bar without a mark.</summary>
    private static List<(int Bar, double Ratio, double Value)> TempoMarks(Score score)
    {
        var marks = score.MasterBars
            .SelectMany(masterBar => masterBar.TempoAutomations.Select(mark => (Bar: (int)masterBar.Index, Ratio: Math.Round(mark.RatioPosition, 4), mark.Value))).ToList();
        if (!marks.Any(mark => mark.Bar == 0 && mark.Ratio == 0))
        {
            marks.Insert(0, (0, 0, score.Tempo));
        }

        return marks;
    }

    /// <summary>The new tracks' bars, voices, beats and notes get the ids after the song's own (the saved file needs every id once).</summary>
    private void NumberIdsAfter(Score score)
    {
        double nextBar = ScoreFacts.AllBars(score).Select(bar => bar.Id).DefaultIfEmpty(-1).Max() + 1;
        double nextVoice = ScoreFacts.AllBars(score).SelectMany(bar => bar.Voices).Select(voice => voice.Id).DefaultIfEmpty(-1).Max() + 1;
        double nextBeat = ScoreFacts.AllBeats(score).Select(beat => beat.Id).DefaultIfEmpty(-1).Max() + 1;
        double nextNote = ScoreFacts.AllNotes(score).Select(note => note.Id).DefaultIfEmpty(-1).Max() + 1;
        foreach (var bar in midi.Tracks.SelectMany(track => track.Staves).SelectMany(staff => staff.Bars))
        {
            bar.Id = nextBar++;
            foreach (var voice in bar.Voices)
            {
                voice.Id = nextVoice++;
                foreach (var beat in voice.Beats)
                {
                    beat.Id = nextBeat++;
                    beat.Notes.ToList().ForEach(note => note.Id = nextNote++);
                }
            }
        }
    }
}
