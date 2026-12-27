using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Midi;
using GuitarProWizard.Tests.Midi;
using Melanchall.DryWetMidi.Core;

namespace GuitarProWizard.Tests.Editing;

public class SongSaverTests
{
    private const string OneTrack = "\\title \"T\" . \\track \"A\" :4 0.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 | ";
    private const string TwoTracks = OneTrack + "\\track \"B\" :4 7.6 7.6 7.6 7.6 | 9.6 9.6 9.6 9.6 | ";
    private const string OldText = "old song";

    private static Score Song(string alphaTex = OneTrack) => TestSongs.FromAlphaTex(alphaTex);

    // The Recycle Bin is faked: the old file is deleted and remembered.
    private static SongSaver Saver(List<string> moved, bool hasRecycleBin = true, bool isDemo = false, Func<Score, bool, byte[]>? makeBytes = null) =>
        new(path => { moved.Add(path); File.Delete(path); return ""; }, _ => hasRecycleBin, makeBytes, isDemo);

    private static string OldFile(TempFolder folder, string name)
    {
        string path = Path.Combine(folder.Path, name);
        File.WriteAllText(path, OldText);
        return path;
    }

    private static void AssertNoTemporaryFile(TempFolder folder) =>
        Assert.DoesNotContain(Directory.GetFiles(folder.Path), file => file.EndsWith(".saving", StringComparison.Ordinal) || file.EndsWith(".checking", StringComparison.Ordinal));

    [Fact]
    public void Save_GuitarProOverAnOldFileMovesTheOldOneAndWritesTheCheckedSong()
    {
        using var folder = new TempFolder("save");
        string target = OldFile(folder, "song.gp");
        var moved = new List<string>();

        string message = Saver(moved).Save(Song(), target);

        Assert.Equal("", message);
        Assert.Equal([target], moved);
        Assert.Equal(8, ScoreFacts.CountNotes(ScoreReader.LoadFile(target)));
        AssertNoTemporaryFile(folder);
    }

    [Fact]
    public void Save_GuitarProOverAnOldFileThatIsNoProperXml_IsNotBlocked()
    {
        using var folder = new TempFolder("save");
        // ScoreShaper up to 2.10.0 wrote control characters of a text into the file as they were.
        string target = GuitarProFiles.Write(folder, "song.gp", "<Beats><Beat><FreeText>\u0011</FreeText></Beat></Beats>");

        Assert.Equal("", GuitarProFileLosses.Sentence(target));
        Assert.Equal("", Saver([]).Save(Song(), target));
    }

    [Fact]
    public void Save_MidiOverAnOldFileMovesTheOldOneAndWritesAMidiFile()
    {
        using var folder = new TempFolder("save");
        string target = OldFile(folder, "song.mid");
        var moved = new List<string>();

        Assert.Equal("", Saver(moved).Save(Song(), target));

        Assert.Equal([target], moved);
        Assert.NotEmpty(MidiFile.Read(target).GetTrackChunks());
        AssertNoTemporaryFile(folder);
    }

    [Fact]
    public void Save_ANewNameMovesNothingAndTheSongStaysAsItWas()
    {
        using var folder = new TempFolder("save");
        var moved = new List<string>();
        var score = Song();
        var song = new EditorSong(score, "", SongPlace.New, [], []);
        string target = Path.Combine(folder.Path, "new.gp");

        Assert.Equal("", Saver(moved).Save(score, target));

        Assert.Empty(moved);
        Assert.True(File.Exists(target));
        Assert.Equal("", song.FilePath);
        Assert.Equal(8, ScoreFacts.CountNotes(score));
        var saved = SongSaver.MovedTo(song, target, folder.Path, "");
        Assert.Equal((target, SongPlace.SongsFolder), (saved.FilePath, saved.Place));
    }

    [Fact]
    public void Save_WithoutARecycleBinNeedsTheForGoodAnswer()
    {
        using var folder = new TempFolder("save");
        string target = OldFile(folder, "song.gp");
        var moved = new List<string>();
        var saver = Saver(moved, hasRecycleBin: false);

        string refused = saver.Save(Song(), target);

        Assert.Contains("no Recycle Bin", refused);
        Assert.Equal(OldText, File.ReadAllText(target));
        Assert.Equal("", saver.Save(Song(), target, new SaveOptions(ConfirmedForGood: true)));
        Assert.Empty(moved);
        Assert.Equal(8, ScoreFacts.CountNotes(ScoreReader.LoadFile(target)));
        AssertNoTemporaryFile(folder);
    }

    [Fact]
    public void Save_ATargetOpenInAnotherProgramIsLeftAlone()
    {
        using var folder = new TempFolder("save");
        string target = OldFile(folder, "song.gp");
        var moved = new List<string>();

        using (new FileStream(target, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.Contains("open in another program", Saver(moved).Save(Song(), target));
        }

        Assert.Empty(moved);
        Assert.Equal(OldText, File.ReadAllText(target));
        AssertNoTemporaryFile(folder);
    }

    [Fact]
    public void Save_AReadOnlyFileIsLeftAlone()
    {
        using var folder = new TempFolder("save");
        string target = OldFile(folder, "song.gp");
        File.SetAttributes(target, FileAttributes.ReadOnly);
        try
        {
            Assert.Contains("read-only", Saver([]).Save(Song(), target));
            Assert.Equal(OldText, File.ReadAllText(target));
            AssertNoTemporaryFile(folder);
        }
        finally
        {
            File.SetAttributes(target, FileAttributes.Normal);
        }
    }

    [Fact]
    [SupportedOSPlatform("windows")]
    public void Save_AFolderThatDeniesNewFilesGivesOneSentenceAndLeavesNothing()
    {
        using var folder = new TempFolder("save");
        var directory = new DirectoryInfo(folder.Path);
        var denyRule = new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!, FileSystemRights.CreateFiles, AccessControlType.Deny);
        directory.SetAccessControl(AddRule(directory, denyRule));
        try
        {
            string message = Saver([]).Save(Song(), Path.Combine(folder.Path, "new.gp"));

            Assert.Contains("read-only or open in another program", message);
            Assert.Empty(Directory.GetFiles(folder.Path));
        }
        finally
        {
            var allowed = directory.GetAccessControl();
            allowed.RemoveAccessRule(denyRule);
            directory.SetAccessControl(allowed);
        }
    }

    [SupportedOSPlatform("windows")]
    private static DirectorySecurity AddRule(DirectoryInfo directory, FileSystemAccessRule rule)
    {
        var security = directory.GetAccessControl();
        security.AddAccessRule(rule);
        return security;
    }

    [Fact]
    public void Save_AMissingFolderIsOneSentence()
    {
        using var folder = new TempFolder("save");

        string message = Saver([]).Save(Song(), Path.Combine(folder.Path, "nowhere", "song.gp"));

        Assert.Contains("folder is not there", message);
    }

    [Fact]
    public void Save_APathThatIsTooLongIsOneSentence()
    {
        using var folder = new TempFolder("save");

        string message = Saver([]).Save(Song(), Path.Combine(folder.Path, new string('a', 260) + ".gp"));

        Assert.Contains("longer than", message);
    }

    [Fact]
    public void Save_AFileThatReadsBackWithANoteLess_WritesNothingAndSaysBothNumbers()
    {
        using var folder = new TempFolder("save");
        string target = OldFile(folder, "song.gp");
        var moved = new List<string>();
        var fewer = Song("\\title \"T\" . \\track \"A\" :4 0.6 2.6 3.6 0.6 | 5.6 5.6 5.6 r | ");
        var saver = Saver(moved, makeBytes: (_, _) => TestSongs.ToGuitarProBytes(fewer));

        string message = saver.Save(Song(), target);

        Assert.Equal("Nothing was saved. The reopened Guitar Pro file has 7 notes instead of 8.", message);
        Assert.Empty(moved);
        Assert.Equal(OldText, File.ReadAllText(target));
        AssertNoTemporaryFile(folder);
    }

    [Fact]
    public void Save_AFailedReopenCheckWritesNothingAndLeavesTheOldFile()
    {
        using var folder = new TempFolder("save");
        string target = OldFile(folder, "song.gp");
        var moved = new List<string>();
        var saver = Saver(moved, makeBytes: (_, _) => [1, 2, 3, 4]);

        string message = saver.Save(Song(), target);

        Assert.Contains("Nothing was saved", message);
        Assert.Empty(moved);
        Assert.Equal(OldText, File.ReadAllText(target));
        AssertNoTemporaryFile(folder);
        Assert.Contains("MIDI", saver.Save(Song(), Path.Combine(folder.Path, "bad.mid")));
        Assert.False(File.Exists(Path.Combine(folder.Path, "bad.mid")));
    }

    [Fact]
    public void Save_AnOldFileThatCannotGoToTheRecycleBinStaysAndTheNewFileIsRemoved()
    {
        using var folder = new TempFolder("save");
        string target = OldFile(folder, "song.gp");
        var saver = new SongSaver(_ => "Windows said no.", _ => true, null, false);

        string message = saver.Save(Song(), target);

        Assert.Contains("Windows said no.", message);
        Assert.Equal(OldText, File.ReadAllText(target));
        AssertNoTemporaryFile(folder);
        Assert.Single(Directory.GetFiles(folder.Path));
    }

    [Fact]
    public void Save_TheDemoAndOtherFileTypesNeverSave()
    {
        using var folder = new TempFolder("save");

        Assert.Contains("Demo", Saver([], isDemo: true).Save(Song(), Path.Combine(folder.Path, "song.gp")));
        Assert.Contains(".gp or .mid", Saver([]).Save(Song(), Path.Combine(folder.Path, "song.txt")));
        Assert.Empty(Directory.GetFiles(folder.Path));
    }

    [Fact]
    public void Save_MidiCanLeaveOutHiddenTracksWithoutChangingTheSong()
    {
        using var folder = new TempFolder("save");
        var score = Song(TwoTracks);
        score.Tracks[1].IsVisibleOnMultiTrack = false;
        string all = Path.Combine(folder.Path, "all.mid");
        string shown = Path.Combine(folder.Path, "shown.mid");

        Assert.Equal("", Saver([]).Save(score, all));
        Assert.Equal("", Saver([]).Save(score, shown, new SaveOptions(LeaveOutHiddenTracks: true)));

        Assert.Equal(1, MidiFile.Read(all).GetTrackChunks().Count() - MidiFile.Read(shown).GetTrackChunks().Count());
        Assert.Equal(2, score.Tracks.Count);
    }

    private const int QuietVelocity = 40;

    // Four quarter notes with every kind of value: velocity + offset + bend, vibrato, longer sound, keyswitch.
    private static Score ValuedSong(string alphaTex = OneTrack)
    {
        var score = Song(alphaTex);
        var notes = ScoreFacts.AllNotes(score).Take(4).ToList();
        NotePerformances.Set(notes[0], new NotePerformance(Velocity: QuietVelocity, OffsetTicks: 12, PitchWheel: [new PitchWheelPoint(0, 0), new PitchWheelPoint(480, 2560)]));
        NotePerformances.Set(notes[1], new NotePerformance(PitchWheel: [new PitchWheelPoint(0, 0), new PitchWheelPoint(120, 300), new PitchWheelPoint(240, -300), new PitchWheelPoint(360, 300)]));
        NotePerformances.Set(notes[2], new NotePerformance(LengthTicks: 3000));
        NotePerformances.Set(notes[3], new NotePerformance(Keyswitch: 20));
        return score;
    }

    private static List<int> MidiVelocities(string path) =>
        [.. MidiFile.Read(path).GetTrackChunks().SelectMany(chunk => chunk.Events).OfType<NoteOnEvent>().Select(noteOn => (int)noteOn.Velocity)];

    [Fact]
    public void Save_GuitarProRoundsTheMidiValuesToNotation_AndTheEditorKeepsTheExactOnes()
    {
        using var folder = new TempFolder("save");
        var score = ValuedSong();
        var before = ScoreFacts.AllBeats(score).First().Dynamics;
        string target = Path.Combine(folder.Path, "valued.gp");

        string message = Saver([]).Save(score, target, null, out string warning);

        Assert.Equal("", message);
        var reopened = ScoreFacts.AllBeats(ScoreReader.LoadFile(target)).Take(4).ToList();
        Assert.Equal(DynamicValue.P, reopened[0].Dynamics);
        Assert.Equal(10, reopened[0].Notes[0].BendPoints!.Max(point => point.Value));
        Assert.Equal(VibratoType.Slight, reopened[1].Notes[0].Vibrato);
        Assert.True(reopened[2].Notes[0].IsLetRing);
        Assert.False(reopened[3].Notes[0].IsLetRing);

        var notes = ScoreFacts.AllNotes(score).Take(4).ToList();
        Assert.Equal(before, notes[0].Beat.Dynamics);
        Assert.False(notes[0].HasBend);
        Assert.False(notes[2].IsLetRing);
        Assert.Equal(QuietVelocity, NotePerformances.Get(notes[0])!.Velocity);
        Assert.Equal(12, NotePerformances.Get(notes[0])!.OffsetTicks);
        Assert.Equal(3000, NotePerformances.Get(notes[2])!.LengthTicks);
        Assert.Equal(20, NotePerformances.Get(notes[3])!.Keyswitch);
        Assert.Contains("velocity became dynamics (1 note)", warning, StringComparison.Ordinal);
        Assert.Contains("pitch wheel became bend or vibrato (2 notes)", warning, StringComparison.Ordinal);
        Assert.Contains("longer sound became let ring (1 note)", warning, StringComparison.Ordinal);
        Assert.Contains("timing offset dropped (1 note)", warning, StringComparison.Ordinal);
        Assert.Contains("keyswitch dropped (1 note)", warning, StringComparison.Ordinal);
    }

    [Fact]
    public void Save_WithoutMidiValues_OrToMidi_GivesNoWarning()
    {
        using var folder = new TempFolder("save");

        Assert.Equal("", Saver([]).Save(Song(), Path.Combine(folder.Path, "plain.gp"), null, out string plainWarning));
        Assert.Equal("", plainWarning);
        Assert.Equal("", Saver([]).Save(ValuedSong(), Path.Combine(folder.Path, "valued.mid"), null, out string midiWarning));
        Assert.Equal("", midiWarning);
        Assert.Contains(QuietVelocity, MidiVelocities(Path.Combine(folder.Path, "valued.mid")));
    }

    [Fact]
    public void Save_MidiOfASongWithMarksNamesWhatTheFileDoesNotHold()
    {
        using var folder = new TempFolder("save");
        var score = Song();
        score.MasterBars[0].Section = new Section { Text = "Intro", Marker = "" };
        ScoreFacts.AllNotes(score).First().IsPalmMute = true;

        string problem = Saver([]).Save(score, Path.Combine(folder.Path, "marks.mid"), null, out string warning);

        Assert.Equal("", problem);
        Assert.Equal("A MIDI file does not hold: section names (1), palm mute (1). Use Save as with Guitar Pro (.gp) to keep them.", warning);
    }

    [Fact]
    public void Save_AnOpenedMidiFileWithoutEditsBackToMidiGivesNoWarning()
    {
        using var folder = new TempFolder("save");
        var guitar = MidiTestFiles.Chunk(MidiTestFiles.NoteEvents(0, MidiTestFiles.Quarter, 52).Concat(MidiTestFiles.NoteEvents(MidiTestFiles.Quarter, MidiTestFiles.Bar, 55)));
        var drums = MidiTestFiles.Chunk(MidiTestFiles.NoteEvents(0, MidiTestFiles.Quarter, 36, channel: 9).Concat(MidiTestFiles.NoteEvents(MidiTestFiles.Quarter, MidiTestFiles.Quarter * 2, 42, channel: 9)));
        var score = MidiImporter.ToScore(MidiTestFiles.BytesOf(guitar, drums), []);

        string problem = Saver([]).Save(score, Path.Combine(folder.Path, "again.mid"), null, out string warning);

        Assert.Equal("", problem);
        Assert.Equal("", warning);
    }

    [Fact]
    public void Save_MidiThatLeavesOutHiddenTracksKeepsTheExactValues()
    {
        using var folder = new TempFolder("save");
        var score = ValuedSong(TwoTracks);
        score.Tracks[1].IsVisibleOnMultiTrack = false;
        string target = Path.Combine(folder.Path, "shown.mid");

        Assert.Equal("", Saver([]).Save(score, target, new SaveOptions(LeaveOutHiddenTracks: true)));

        Assert.Contains(QuietVelocity, MidiVelocities(target));
    }

    /// <summary>The events of one track of a MIDI file, each with its time since the one before; the channel is left out.</summary>
    private static List<string> EventsOfTrack(string path, int chunk)
    {
        var events = MidiFile.Read(path).GetTrackChunks().ElementAt(chunk).Events.ToList();
        events.OfType<ChannelEvent>().ToList().ForEach(channelEvent => channelEvent.Channel = default);
        return [.. events.Select(midiEvent => $"{midiEvent.DeltaTime} {midiEvent}")];
    }

    [Fact]
    public void Save_MidiThatLeavesOutHiddenTracksKeepsTheShownTracksSoundChangesAndTrillSpeed()
    {
        using var folder = new TempFolder("save");
        var score = Song(TwoTracks);
        var beats = score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats;
        beats[0].Automations.Add(new Automation { Type = AutomationType.Volume, Value = 4, RatioPosition = 0 });
        beats[1].Automations.Add(new Automation { Type = AutomationType.Balance, Value = 14, RatioPosition = 0 });
        var trill = beats[2].Notes[0];
        trill.TrillValue = trill.RealValue + 2;
        trill.TrillSpeed = Duration.SixtyFourth;
        score.Tracks[1].IsVisibleOnMultiTrack = false;
        string all = Path.Combine(folder.Path, "all.mid");
        string shown = Path.Combine(folder.Path, "shown.mid");

        Assert.Equal("", Saver([]).Save(score, all));
        Assert.Equal("", Saver([]).Save(score, shown, new SaveOptions(LeaveOutHiddenTracks: true)));

        // Chunk 0 holds the tempo and the time signature; chunk 1 is the shown track.
        Assert.Equal(EventsOfTrack(all, 1), EventsOfTrack(shown, 1));
    }

    [Theory]
    [InlineData(250)]
    [InlineData(259)]
    public void Save_ALongPathIsSaved_AlsoOverAnExistingFile(int length)
    {
        using var folder = new TempFolder("save");
        string target = Path.Combine(LongPaths.FolderOfLength(folder.Path, length - "\\song.gp".Length), "song.gp");
        var moved = new List<string>();

        Assert.Equal("", Saver(moved).Save(Song(), target));
        Assert.Equal("", Saver(moved).Save(Song(), target));

        Assert.Equal(length, target.Length);
        Assert.Equal([target], moved);
        Assert.Equal(8, ScoreFacts.CountNotes(ScoreReader.LoadFile(target)));
    }

    [Fact]
    public void Save_APathOf260LettersIsRefusedWithTheSentence()
    {
        using var folder = new TempFolder("save");
        string target = Path.Combine(LongPaths.FolderOfLength(folder.Path, 260 - "\\song.gp".Length), "song.gp");

        Assert.Equal("The path of the file would be longer than 259 characters. Choose a shorter folder or name.", Saver([]).Save(Song(), target));
        Assert.False(File.Exists(target));
    }

    [Fact]
    public void Save_WhenTheNewFileCannotTakeTheName_KeepsItAndSaysWhereBothAre()
    {
        using var folder = new TempFolder("save");
        string target = OldFile(folder, "song.gp");
        string bin = Path.Combine(folder.Path, "bin.gp");
        FileStream? locked = null;
        // The old file leaves for the bin, and another program then holds a file at its place.
        var saver = new SongSaver(path =>
        {
            File.Move(path, bin);
            locked = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            return "";
        }, _ => true, isDemo: false);

        string message = saver.Save(Song(), target);
        locked!.Dispose();

        Assert.Contains("Recycle Bin", message);
        Assert.Contains("song (saved copy).gp", message);
        Assert.Equal(8, ScoreFacts.CountNotes(ScoreReader.LoadFile(Path.Combine(folder.Path, "song (saved copy).gp"))));
        Assert.Equal(OldText, File.ReadAllText(bin));
    }
    private static string CutOffSave(TempFolder folder, string name)
    {
        string path = Path.Combine(folder.Path, name);
        Assert.Equal("", Saver([]).Save(Song(), path));
        File.Move(path, path + ".checking");
        return path;
    }

    [Theory]
    [InlineData("Egypt.gp")]
    [InlineData("Egypt.mid")]
    public void FinishCutSave_GivesTheCheckedFileTheSongsName(string name)
    {
        using var folder = new TempFolder("cut");
        string path = CutOffSave(folder, name);

        Assert.True(Saver([]).FinishCutSave(path));

        Assert.True(File.Exists(path));
        Assert.False(File.Exists(path + ".checking"));
    }

    [Fact]
    public void FinishCutSave_ASongThatIsThere_AndAFileThatIsNoSong_StayAsTheyAre()
    {
        using var folder = new TempFolder("cut");
        string there = OldFile(folder, "there.gp");
        File.WriteAllText(there + ".checking", "other");
        string broken = Path.Combine(folder.Path, "broken.gp");
        File.WriteAllBytes(broken + ".checking", [0x50, 0x4B, 1, 2, 3]);

        Assert.False(Saver([]).FinishCutSave(there));
        Assert.False(Saver([]).FinishCutSave(broken));

        Assert.Equal(OldText, File.ReadAllText(there));
        Assert.True(File.Exists(there + ".checking"));
        Assert.True(File.Exists(broken + ".checking"));
        Assert.False(File.Exists(broken));
    }

    [Fact]
    public void CutSaves_LeaveASongOutsideThePcAlone()
    {
        using var folder = new TempFolder("cut");
        string path = CutOffSave(folder, "Egypt.gp");
        var editor = new GuitarProWizard.Core.Settings.EditorSettings();
        RecentSongs.Add(editor, path);
        var backups = new EditorBackups(Path.Combine(folder.Path, "backups"), isDemo: false);

        string line = CutSaves.Finish(editor, Saver([]), backups, _ => false);

        Assert.Equal("", line);
        Assert.False(File.Exists(path));
        Assert.True(File.Exists(path + ".checking"));
        Assert.False(CutSaves.IsOnFixedDrive(@"\\server\songs\a.gp"));
    }

    [Fact]
    public void CutSaves_RemovesOnlyTheCopiesOlderThanTheSavedFile_AndSaysWhichSongCameBack()
    {
        using var folder = new TempFolder("cut");
        string path = CutOffSave(folder, "Egypt.gp");
        var written = DateTime.UtcNow.AddHours(-1);
        File.SetLastWriteTimeUtc(path + ".checking", written);
        string backupFolder = Path.Combine(folder.Path, "backups");
        var backups = new EditorBackups(backupFolder, isDemo: false);
        var info = new BackupInfo(path, "", "Egypt.gp");
        backups.Write(info, Song());
        backups.Write(info, Song());
        var copies = Directory.GetFiles(backupFolder, "*.gp").Order().ToList();
        File.SetLastWriteTimeUtc(copies[0], written.AddMinutes(-5));
        File.SetLastWriteTimeUtc(copies[1], written.AddMinutes(5));
        var editor = new GuitarProWizard.Core.Settings.EditorSettings();
        RecentSongs.Add(editor, path);

        string line = CutSaves.Finish(editor, Saver([]), backups);

        Assert.Equal("The last save of Egypt.gp was cut off; the saved song was put back in its place.", line);
        Assert.Equal([copies[1]], Directory.GetFiles(backupFolder, "*.gp"));
        Assert.Equal("", CutSaves.Finish(editor, Saver([]), backups));
    }

}
