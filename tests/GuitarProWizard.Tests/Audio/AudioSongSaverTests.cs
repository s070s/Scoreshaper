using GuitarProWizard.Core.Audio;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Tests.Audio;

/// <summary>SS-AU-SAVE: songs made from audio are saved in "From audio" with their check entry.</summary>
public sealed class AudioSongSaverTests : IDisposable
{
    private const string AudioFolderName = "From audio";
    private const int UnsureNoteCount = 2;

    private readonly TempFolder temp = new("audio-save");

    public void Dispose() => temp.Dispose();

    private string AudioFolder => Path.Combine(temp.Path, AudioFolderName);

    private static NoteMark Mark(int bar, bool sure) =>
        new(Track: 0, bar, TickInBar: 960, Pitch: 40 + bar, String: 3, sure, HeardAsPitch: 52 + bar, AfterBend: false);

    private static AudioSong SongWithUnsureNotes(int unsureNotes) => new(
        TestSongs.FromBarFrets(0, 1, 2),
        [Mark(0, sure: true), .. Enumerable.Range(1, unsureNotes).Select(bar => Mark(bar, sure: false))],
        KeyResult.NoNotes);

    [Fact]
    public void Save_LongNamesThatDifferAtTheirEnd_KeepTheirWholeNames()
    {
        string name = new('a', 60);
        var saver = new AudioSongSaver();

        var first = saver.Save(SongWithUnsureNotes(0), $"C:\\music\\{name}1.wav", temp.Path);
        var second = saver.Save(SongWithUnsureNotes(0), $"C:\\music\\{name}2.wav", temp.Path);

        Assert.Equal($"{name}1.gp", Path.GetFileName(first.Path));
        Assert.Equal($"{name}2.gp", Path.GetFileName(second.Path));
    }

    [Fact]
    public void SaveLine_NamesTheFileThatSaveWrites()
    {
        string songs = LongPaths.FolderOfLength(temp.Path, 200);
        string sound = $"C:\\music\\{new string('b', 90)}.wav";

        var result = new AudioSongSaver().Save(SongWithUnsureNotes(0), sound, songs);

        List<double> beats = [0, 0.5, 1, 1.5];
        var job = new AudioJobResult([new FoundNote(52, 0, 0.4, Sure: true, 52, AfterBend: false)], beats, 120,
            new TempoChoice(60, beats), new TempoChoice(240, beats));
        string line = new AudioResultScreen(job, AudioKind.Guitar, sound).SaveLineFor(songs);
        Assert.Contains($" as {Path.GetFileName(result.Path)} (", line, StringComparison.Ordinal);
    }

    [Fact]
    public void Save_MakesTheFolderAndNamesTheSongAfterTheSoundFile()
    {
        var result = new AudioSongSaver().Save(SongWithUnsureNotes(0), "C:\\music\\My Riff.wav", temp.Path);

        Assert.True(result.Saved);
        Assert.Equal(Path.Combine(AudioFolder, "My Riff.gp"), result.Path);
        Assert.True(File.Exists(result.Path));
    }

    [Fact]
    public void Save_ASongsFolderThatIsFromAudio_WritesDirectlyIntoIt()
    {
        string folder = Path.Combine(temp.Path, "From audio");

        var result = new AudioSongSaver().Save(SongWithUnsureNotes(0), "riff.wav", folder + "\\");

        Assert.Equal(Path.Combine(folder, "riff.gp"), result.Path);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Songs")]
    public void Save_NoFullSongsFolder_SavesNothingAndAsksForTheFolder(string songsFolder)
    {
        var result = new AudioSongSaver().Save(SongWithUnsureNotes(0), "riff.wav", songsFolder);

        Assert.False(result.Saved);
        Assert.Equal(AudioChoice.NoSongsFolder, result.Problem);
        Assert.False(Directory.Exists(AudioFolderName));
        Assert.False(Directory.Exists(Path.Combine(songsFolder.Trim(), AudioFolderName)));
    }

    [Fact]
    public void Save_SameNameTwice_AddsANumber()
    {
        var saver = new AudioSongSaver();
        var first = saver.Save(SongWithUnsureNotes(0), "riff.wav", temp.Path);
        var second = saver.Save(SongWithUnsureNotes(0), "riff.mp3", temp.Path);
        var later = new AudioSongSaver().Save(SongWithUnsureNotes(0), "riff.wav", temp.Path);

        Assert.Equal(Path.Combine(AudioFolder, "riff.gp"), first.Path);
        Assert.Equal(Path.Combine(AudioFolder, "riff (2).gp"), second.Path);
        Assert.Equal(Path.Combine(AudioFolder, "riff (3).gp"), later.Path);
    }

    [Fact]
    public void Save_ReservedWindowsName_IsMadeSafe()
    {
        var result = new AudioSongSaver().Save(SongWithUnsureNotes(0), "NUL.wav", temp.Path);

        Assert.True(result.Saved);
        Assert.Equal("_NUL.gp", Path.GetFileName(result.Path));
    }

    [Fact]
    public void Save_UnsureNotes_AreInTheCheckEntryAndTheRunRuleSkipsTheSong()
    {
        var result = new AudioSongSaver().Save(SongWithUnsureNotes(UnsureNoteCount), "riff.wav", temp.Path);

        var check = AudioCheckFile.Read(result.Path);
        Assert.NotNull(check);
        Assert.False(check.Checked);
        Assert.Equal(UnsureNoteCount, check.UnsureNotes.Count);
        Assert.Equal($"{AudioCheckFile.NeedsCheckingStart}{UnsureNoteCount} notes", AudioCheckFile.SkipReason(result.Path));
    }

    [Fact]
    public void Save_NoUnsureNotes_IsCheckedAndEntersRuns()
    {
        var result = new AudioSongSaver().Save(SongWithUnsureNotes(0), "riff.wav", temp.Path);

        Assert.True(AudioCheckFile.Read(result.Path)?.Checked);
        Assert.Equal("", AudioCheckFile.SkipReason(result.Path));
    }

    [Fact]
    public void Save_CannotWrite_GivesOneSentenceAndLeavesNoHalfFile()
    {
        // A folder where the temporary file belongs: Windows refuses to write there, as it does for a read-only folder.
        Directory.CreateDirectory(Path.Combine(AudioFolder, "riff.gp" + SafeFile.TemporaryEnding));

        var result = new AudioSongSaver().Save(SongWithUnsureNotes(0), "riff.wav", temp.Path);

        Assert.False(result.Saved);
        Assert.Contains("Nothing was saved", result.Problem);
        Assert.False(File.Exists(Path.Combine(AudioFolder, "riff.gp")));
    }

    [Fact]
    public void Save_FolderNameTakenByAFile_GivesOneSentence()
    {
        File.WriteAllText(AudioFolder, "not a folder");

        var result = new AudioSongSaver().Save(SongWithUnsureNotes(0), "riff.wav", temp.Path);

        Assert.False(result.Saved);
        Assert.Contains("could not be saved", result.Problem);
    }

    [Fact]
    public void Save_PathTooLong_GivesTheSharedSentence()
    {
        string deepFolder = Path.Combine(temp.Path, new string('a', 120), new string('b', 120));

        var result = new AudioSongSaver().Save(SongWithUnsureNotes(0), "riff.wav", deepFolder);

        Assert.False(result.Saved);
        Assert.Contains("longer than", result.Problem);
        Assert.False(Directory.Exists(deepFolder));
    }

    [Fact]
    public void Save_APathOf255LettersIsSaved()
    {
        const int Length = 255;
        string songs = LongPaths.FolderOfLength(temp.Path, Length - "\\From audio\\riff.gp".Length);

        var result = new AudioSongSaver().Save(SongWithUnsureNotes(0), "riff.wav", songs);

        Assert.Equal("", result.Problem);
        Assert.Equal(Length, result.Path.Length);
        Assert.True(File.Exists(result.Path));
    }
}
