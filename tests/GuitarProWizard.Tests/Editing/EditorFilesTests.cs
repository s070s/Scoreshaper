using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Tests.Editing;

public class EditorFilesTests
{
    private static string Touch(string folder, string name)
    {
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, name);
        File.WriteAllText(path, "x");
        return path;
    }

    [Theory]
    [InlineData("From audio", "")]
    [InlineData("from AUDIO", "\\")]
    public void Scan_ASongsFolderThatIsFromAudio_ShowsItsSongsAsMadeFromAudio(string name, string end)
    {
        using var temp = new TempFolder("files-audio");
        string folder = Path.Combine(temp.Path, name);
        string take = Touch(folder, "Take.gp");
        string deeper = Touch(Path.Combine(folder, EditorFiles.FromAudioFolder), "Old.gp");

        var lists = EditorFiles.Scan(folder + end, "");

        Assert.Empty(lists.YourSongs);
        Assert.Equal([deeper, take], lists.FromAudio);
        Assert.Equal(folder + end, EditorFiles.AudioFolderOf(folder + end));
        Assert.Equal(Path.Combine(temp.Path, EditorFiles.FromAudioFolder), EditorFiles.AudioFolderOf(temp.Path));
    }

    [Fact]
    public void Scan_SplitsYourSongsFromAudioAndTheSaveFolder_AndSkipsOtherFiles()
    {
        using var temp = new TempFolder("files-panel");
        string songs = Path.Combine(temp.Path, "songs");
        string save = Path.Combine(songs, "Made");
        string mine = Touch(songs, "Mine.gp");
        string sub = Touch(Path.Combine(songs, "Rock"), "Riff.mid");
        string audio = Touch(Path.Combine(songs, EditorFiles.FromAudioFolder), "Take.gp");
        string made = Touch(Path.Combine(save, "Mine"), "Mine - 01.gp");
        Touch(songs, "notes.txt");

        var lists = EditorFiles.Scan(songs, save);

        Assert.Equal([mine, sub], lists.YourSongs);
        Assert.Equal([audio], lists.FromAudio);
        Assert.Equal([made], lists.MadeByScoreShaper);
    }

    [Fact]
    public void Scan_AMissingOrBrokenFolderGivesEmptyLists()
    {
        Assert.Empty(EditorFiles.Scan(Path.Combine(Path.GetTempPath(), "gpw-no-such-folder"), "").YourSongs);
        Assert.Empty(EditorFiles.Scan("", "").MadeByScoreShaper);
        Assert.Empty(EditorFiles.Scan("<>|", "<>|").YourSongs);
    }

    [Fact]
    public void Filter_KeepsTheFilesWhoseNameHasTheTextInAnyCase_NotTheFolderNames()
    {
        string[] paths = [@"C:\Riffs\Blue Song.gp", @"C:\Riffs\red.mid", @"C:\Blue\other.gp"];

        Assert.Equal([paths[0]], EditorFiles.Filter(paths, "  BLUE "));
        Assert.Equal(paths, EditorFiles.Filter(paths, ""));
    }

    [Fact]
    public void NewSongChoices_StartWithTheDefaultsOfCreateEmpty_AndEveryInstrumentOpens()
    {
        var firstKey = NewSongChoices.Keys[0];
        Assert.Equal("C/Am", firstKey.Text);
        Assert.Equal(15, NewSongChoices.Keys.Count);
        Assert.Equal((4, 4), NewSongChoices.TimeSignatures[0]);
        Assert.Equal(NewSongChoices.TimeSignatures.Count, NewSongChoices.TimeSignatures.Distinct().Count());
        Assert.Equal(("Acoustic guitar", InstrumentFamily.Guitars), (NewSongChoices.Instruments[0].Name, NewSongChoices.Instruments[0].Family));
        foreach (var instrument in NewSongChoices.Instruments)
        {
            var result = EditorSongs.CreateEmpty("Test", instrument.Family, instrument.Program, NewSongChoices.Keys[1], true, 3, 4, 90);
            Assert.True(result.Song is not null, instrument.Name + ": " + result.Message);
            Assert.Equal(instrument.Family == InstrumentFamily.Drums, result.Song!.Score.Tracks[0].Staves[0].IsPercussion);
        }
    }
}
