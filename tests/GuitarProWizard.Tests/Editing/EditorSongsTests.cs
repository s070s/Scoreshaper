using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Tests.Midi;
using GuitarProWizard.Tests.Tracks;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Tests.Editing;

public class EditorSongsTests
{
    private const string Header = "\\title \"T\" . ";
    private const string SongBars = "\\track \"A\" :4 0.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 | ";
    private const int ElectricBass = 33;

    private const string MusicXml = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><score-partwise version=\"3.1\"><part-list><score-part id=\"P1\"><part-name>Piano</part-name></score-part></part-list>" +
        "<part id=\"P1\"><measure number=\"1\"><attributes><divisions>1</divisions><key><fifths>0</fifths></key><time><beats>4</beats><beat-type>4</beat-type></time><clef><sign>G</sign><line>2</line></clef></attributes>" +
        "<note><pitch><step>C</step><octave>4</octave></pitch><duration>4</duration><type>whole</type></note></measure></part></score-partwise>";

    private static Score Reopened(Score score) => ScoreReader.Load(GuitarProWriter.ToBytes(score));

    private static string Write(TempFolder folder, string name, byte[] bytes)
    {
        string path = Path.Combine(folder.Path, name);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    private static EditorSong Created(EditorSongResult result)
    {
        Assert.Equal("", result.Message);
        return result.Song!;
    }

    [Fact]
    public void CreateEmpty_ATemplateWithEightPitchedTracksAndDrums_GivesEveryTrackItsOwnChannel()
    {
        var tracks = Enumerable.Range(1, 8).Select(number => new TemplateTrack($"Piano {number}", InstrumentFamily.Keys, 0))
            .Append(new TemplateTrack("Drums", InstrumentFamily.Drums, 0)).ToList();

        var reopened = Reopened(Created(EditorSongs.CreateEmpty("Big", template: new SongTemplate("Big", tracks))).Score);

        Assert.Equal(9, reopened.Tracks.Count);
        var used = reopened.Tracks.SelectMany(track => new[] { (int)track.PlaybackInfo.PrimaryChannel, (int)track.PlaybackInfo.SecondaryChannel }.Distinct()).ToList();
        Assert.All(used, channel => Assert.InRange(channel, 0, 15));
        Assert.Equal(used.Distinct(), used);
        Assert.Equal(9, (int)reopened.Tracks[8].PlaybackInfo.PrimaryChannel);
    }

    [Fact]
    public void CreateEmpty_DefaultsAreAGuitarInCAmFourFourAt120WithOneBar()
    {
        var song = Created(EditorSongs.CreateEmpty("Idea"));
        var reopened = Reopened(song.Score);

        Assert.Equal(SongPlace.New, song.Place);
        Assert.Equal("", song.FilePath);
        Assert.Equal("Idea", reopened.Title);
        Assert.Single(reopened.MasterBars);
        var track = Assert.Single(reopened.Tracks);
        Assert.Equal(new double[] { 40, 45, 50, 55, 59, 64 }, track.Staves[0].Tuning.OrderBy(value => value));
        Assert.True(track.Staves[0].ShowTablature);
        Assert.True(track.Staves[0].ShowStandardNotation);
        Assert.Equal((4, 4), ((int)reopened.MasterBars[0].TimeSignatureNumerator, (int)reopened.MasterBars[0].TimeSignatureDenominator));
        Assert.Equal(120, reopened.Tempo);
        Assert.Equal(0, (int)reopened.MasterBars[0].KeySignature);
        Assert.Equal(0, ScoreFacts.CountNotes(reopened));
        Assert.Empty(song.LengthProblems);
    }

    [Fact]
    public void CreateEmpty_TakesTheChosenInstrumentKeyTimeAndTempo()
    {
        var song = Created(EditorSongs.CreateEmpty("Bassline", InstrumentFamily.Bass, ElectricBass, new MusicalKey(7, 1), false, 3, 4, 90));
        var reopened = Reopened(song.Score);

        Assert.Equal(ElectricBass, (int)reopened.Tracks[0].PlaybackInfo.Program);
        Assert.Equal(4, reopened.Tracks[0].Staves[0].Tuning.Count);
        Assert.Equal(1, (int)reopened.MasterBars[0].KeySignature);
        Assert.Equal((3, 4), ((int)reopened.MasterBars[0].TimeSignatureNumerator, (int)reopened.MasterBars[0].TimeSignatureDenominator));
        Assert.Equal(90, reopened.Tempo);
        Assert.Empty(BarRules.FindLengthProblems(reopened));
    }

    [Fact]
    public void CreateEmpty_AMinorKeyShowsTheMinorSide()
    {
        var song = Created(EditorSongs.CreateEmpty("Minor", key: new MusicalKey(9, 0), isMinor: true));

        Assert.Equal(KeySignatureType.Minor, Reopened(song.Score).MasterBars[0].KeySignatureType);
    }

    [Fact]
    public void CreateEmpty_RefusesATempoOutsideTheRangeWithAPlainSentence()
    {
        var result = EditorSongs.CreateEmpty("Idea", tempo: 5);

        Assert.Null(result.Song);
        Assert.Equal("A tempo goes from 20 to 400 beats per minute.", result.Message);
    }

    [Fact]
    public void CreateEmpty_EnteringPastTheLastBarAddsBars()
    {
        var song = Created(EditorSongs.CreateEmpty("Idea"));
        var history = new EditHistory(song.Score);

        Assert.True(history.Do(new InsertBarsCommand(1, 2)).Success);

        Assert.Equal(3, Reopened(song.Score).MasterBars.Count);
    }

    [Fact]
    public void Open_ReadsGuitarProMidiMusicXmlAndAlphaTex()
    {
        using var folder = new TempFolder("open");
        var source = TestSongs.FromAlphaTex(Header + SongBars);
        string[] paths =
        [
            Write(folder, "song.gp", GuitarProWriter.ToBytes(source)),
            Write(folder, "song.mid", MidiWriter.ToBytes(source)),
            Write(folder, "song.musicxml", System.Text.Encoding.UTF8.GetBytes(MusicXml)),
            Write(folder, "song.alphatex", System.Text.Encoding.UTF8.GetBytes(Header + SongBars)),
        ];

        foreach (string path in paths)
        {
            var song = Created(EditorSongs.Open(path, "", ""));
            Assert.True(song.Score.Tracks.Count >= 1, path);
            Assert.True(ScoreFacts.CountNotes(song.Score) >= 1, path);
            Assert.Equal(path, song.FilePath);
        }
    }

    [Fact]
    public void Open_ShowsABarThatIsTooShortAndChangesNothing()
    {
        using var folder = new TempFolder("short");
        string path = Write(folder, "short.alphatex", System.Text.Encoding.UTF8.GetBytes(Header + "\\track \"A\" :4 0.6 2.6 3.6 | 5.6 5.6 5.6 5.6 |"));

        var song = Created(EditorSongs.Open(path, "", ""));

        var problem = Assert.Single(song.LengthProblems);
        Assert.Equal(0, problem.BarIndex);
        Assert.False(problem.IsTooLong);
        Assert.Equal(3, song.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Count);
    }

    [Fact]
    public void Open_GivesThePlainSentenceForAnEmptyFile()
    {
        using var folder = new TempFolder("empty");
        string path = Write(folder, "empty.gp", []);

        var result = EditorSongs.Open(path, "", "");

        Assert.Null(result.Song);
        Assert.Equal("empty.gp: " + ReadFailures.Empty, result.Message);
    }

    [Fact]
    public void Open_RemembersWhereTheFileIs()
    {
        using var folder = new TempFolder("place");
        string songs = Directory.CreateDirectory(Path.Combine(folder.Path, "songs")).FullName;
        string saves = Directory.CreateDirectory(Path.Combine(folder.Path, "saves")).FullName;
        string other = Directory.CreateDirectory(Path.Combine(folder.Path, "other")).FullName;
        byte[] bytes = GuitarProWriter.ToBytes(TestSongs.FromAlphaTex(Header + SongBars));

        Assert.Equal(SongPlace.SongsFolder, EditorSongs.Open(Write(folder, "songs/a.gp", bytes), songs, saves).Song!.Place);
        Assert.Equal(SongPlace.SaveFolder, EditorSongs.Open(Write(folder, "saves/a.gp", bytes), songs, saves).Song!.Place);
        // The test folders lie below the temporary folder, so no folder counts as temporary here.
        Assert.Equal(SongPlace.Elsewhere, EditorSongs.Open(Write(folder, "other/a.gp", bytes), songs, saves, []).Song!.Place);
        Assert.Equal(SongPlace.Elsewhere, EditorSongs.Open(Write(folder, "other/b.gp", bytes), "", "", []).Song!.Place);
        Assert.Equal(other, Path.GetDirectoryName(EditorSongs.Open(Write(folder, "other/c.gp", bytes), songs, saves).Song!.FilePath));
    }

    private const string SaveUnderAnotherName = " Save it under another name to keep the original file.";

    private static byte[] CutOffMidi()
    {
        var notes = Enumerable.Range(0, 16).SelectMany(index => MidiTestFiles.NoteEvents(index * MidiTestFiles.Quarter, (index + 1) * MidiTestFiles.Quarter, 60));
        // With an instrument set, or a warning would say that the file names none.
        byte[] whole = MidiTestFiles.BytesOf(MidiTestFiles.Chunk([MidiTestFiles.ProgramAt(0, 0), .. notes]));
        return whole[..^30];
    }

    private static Score SongWithTempoZero(params int[] bars)
    {
        var score = TestSongs.FromBarFrets(0, 2, 3, 5, 7);
        foreach (int bar in bars)
        {
            score.MasterBars[bar].TempoAutomations.Add(new Automation { Type = AutomationType.Tempo, Value = 0 });
        }

        return score;
    }

    private static string NoticeOf(string name, byte[] bytes)
    {
        using var folder = new TempFolder("notice");
        return Created(EditorSongs.Open(Write(folder, name, bytes), "", "")).Notice;
    }

    [Fact]
    public void Open_ACutOffMidiFile_SaysSoInTheNotice()
    {
        string notice = NoticeOf("cut.mid", CutOffMidi());

        Assert.StartsWith("This MIDI file ends early (", notice, StringComparison.Ordinal);
        Assert.EndsWith("may be missing." + SaveUnderAnotherName, notice, StringComparison.Ordinal);
    }

    [Fact]
    public void Open_AMidiDrumSoundThatCannotBeWritten_SaysSoInTheNotice()
    {
        const int DrumChannel = 9;
        var kick = MidiTestFiles.NoteEvents(0, MidiTestFiles.Quarter, 36, DrumChannel);
        var unknown = MidiTestFiles.NoteEvents(MidiTestFiles.Quarter, 2 * MidiTestFiles.Quarter, 82, DrumChannel);

        string notice = NoticeOf("drums.mid", MidiTestFiles.BytesOf(MidiTestFiles.Chunk(kick.Concat(unknown))));

        Assert.Contains("1 note could not be written", notice, StringComparison.Ordinal);
        Assert.EndsWith(SaveUnderAnotherName, notice, StringComparison.Ordinal);
    }

    [Fact]
    public void Open_ASongWithATempoOfZero_SaysSoInTheNotice()
    {
        string notice = NoticeOf("zero.gp", TestSongs.ToGuitarProBytes(SongWithTempoZero(1)));

        Assert.Equal("Bar 2: a tempo of 0 BPM was ignored.", notice);
    }

    [Fact]
    public void Open_MoreThanThreeWarnings_NamesThreeAndCountsTheRest()
    {
        string notice = NoticeOf("zeros.gp", TestSongs.ToGuitarProBytes(SongWithTempoZero(1, 2, 3, 4)));

        Assert.Equal("Bar 2: a tempo of 0 BPM was ignored. Bar 3: a tempo of 0 BPM was ignored. Bar 4: a tempo of 0 BPM was ignored. And 1 more.", notice);
    }

    [Fact]
    public void Open_ACheckListWithAnEmptyNote_OpensTheSongWithTheSameWarning()
    {
        using var folder = new TempFolder("holelist");
        string path = Write(folder, "audio.gp", TestSongs.ToGuitarProBytes(TestSongs.FromBarFrets(0)));
        using (var zip = System.IO.Compression.ZipFile.Open(path, System.IO.Compression.ZipArchiveMode.Update))
        {
            using var entry = zip.CreateEntry(Core.Audio.AudioCheckFile.EntryName).Open();
            entry.Write("{\"checked\":false,\"unsureNotes\":[null]}"u8);
        }

        var song = Created(EditorSongs.Open(path, "", ""));

        Assert.Equal("The list of notes to check in this file cannot be read, so the song opens as an ordinary song.", song.Notice);
    }

    [Fact]
    public void Open_ACheckListThatCannotBeRead_SaysSoInTheNotice()
    {
        using var folder = new TempFolder("badlist");
        string path = Write(folder, "audio.gp", TestSongs.ToGuitarProBytes(TestSongs.FromBarFrets(0)));
        using (var zip = System.IO.Compression.ZipFile.Open(path, System.IO.Compression.ZipArchiveMode.Update))
        {
            using var entry = zip.CreateEntry(Core.Audio.AudioCheckFile.EntryName).Open();
            entry.Write("{"u8);
        }

        var song = Created(EditorSongs.Open(path, "", ""));

        Assert.Equal("The list of notes to check in this file cannot be read, so the song opens as an ordinary song.", song.Notice);
    }

    [Theory]
    [InlineData("\\track \"A\" :4 27.1 0.6 0.6 0.6 |")]
    [InlineData(SongBars)]
    public void Open_AHighFretOrACleanSong_HasNoNotice(string bars)
    {
        string notice = NoticeOf("fine.gp", TestSongs.ToGuitarProBytes(TestSongs.FromAlphaTex(Header + bars)));

        Assert.Equal("", notice);
    }

    [Fact]
    public void Restore_ABackupCopy_KeepsTheNoticeOfItsOpening()
    {
        using var folder = new TempFolder("restorenotice");
        var backups = new EditorBackups(Path.Combine(folder.Path, "backups"), isDemo: false);
        Assert.Equal("", backups.Write(new BackupInfo(Path.Combine(folder.Path, "song.gp"), "", "song.gp"), SongWithTempoZero(1)));

        var restored = Created(EditorBackups.Restore(backups.LeftOver().Single(), folder.Path, folder.Path));

        Assert.Equal("Bar 2: a tempo of 0 BPM was ignored.", restored.Notice);
    }

    [Fact]
    public void Roll_ACutOffMidiFile_SaysSoBehindTheAddedNotes()
    {
        using var folder = new TempFolder("rollcut");
        string path = Write(folder, "cut.mid", CutOffMidi());

        var read = RollMidiImport.Read(path);
        string line = RollMidiImport.AddedLine(3, path, read.Warning);

        Assert.NotNull(read.Song);
        Assert.StartsWith("This MIDI file ends early (", read.Warning, StringComparison.Ordinal);
        Assert.Equal($"Added 3 notes from cut.mid. {read.Warning}", line);
        Assert.Equal("Added 1 note from cut.mid.", RollMidiImport.AddedLine(1, path, ""));
    }
    private static readonly string[] TemporaryFolders = [@"C:\Temp", @"C:\Net"];

    [Theory]
    [InlineData(@"C:\Temp\phone\Song.gp", SongPlace.TemporaryCopy)]
    [InlineData(@"C:\Net\Content.IE5\Song.gp", SongPlace.TemporaryCopy)]
    [InlineData(@"C:\Temp\Songs\Song.gp", SongPlace.SongsFolder)]
    [InlineData(@"C:\Temp\Made\Song.gp", SongPlace.SaveFolder)]
    [InlineData(@"C:\Music\Song.gp", SongPlace.Elsewhere)]
    public void AnOpenedFileBelowATemporaryFolder_IsATemporaryCopy_UnlessItIsInTheSongsOrSaveFolder(string path, SongPlace expected)
    {
        var place = EditorSongs.OpenedPlaceOf(path, @"C:\Temp\Songs", @"C:\Temp\Made", TemporaryFolders);

        Assert.Equal(expected, place);
    }

    [Fact]
    public void ASongOpenedFromTheTempFolder_SaysThatItIsATemporaryCopy()
    {
        using var folder = new TempFolder("temporarycopy");
        string path = Path.Combine(folder.Path, "Song.gp");
        File.WriteAllBytes(path, TestSongs.ToGuitarProBytes(TestSongs.FromBarFrets(0, 2, 3, 5)));

        var song = Created(EditorSongs.Open(path, "", ""));

        Assert.Equal(SongPlace.TemporaryCopy, song.Place);
        Assert.StartsWith("This song is a temporary copy from a phone or another program. Save asks for a folder to keep it in.", EditorSongs.OpeningNotice(song));
    }
}
