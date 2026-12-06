using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;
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
}
