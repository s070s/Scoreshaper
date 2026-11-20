using System.Security.Cryptography;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Playback;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Tests.Playback;

public sealed class PartPlaybackTests : IDisposable
{
    private const string MidiHeader = "MThd";

    private readonly TempFolder temp = new("play");

    public void Dispose() => temp.Dispose();

    private string root => temp.Path;

    private string TempRoot => Path.Combine(root, "play-temp");

    private string Touch(string name, byte[]? bytes = null)
    {
        string path = Path.Combine(root, "out", name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes ?? [1, 2, 3]);
        return path;
    }

    private string GuitarProFile(string name) => Touch(name, TestSongs.ToGuitarProBytes(TestSongs.FromBarFrets(0, 2, 3, 5)));

    private static string Fingerprint(string folder) => string.Join("|", Directory.GetFiles(folder, "*", SearchOption.AllDirectories)
        .Order(StringComparer.Ordinal)
        .Select(path => Path.GetRelativePath(folder, path) + "=" + Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)))));

    [Fact]
    public void ChooseFile_PrefersTheFullSpeedFile_AndMidiOverGuitarPro()
    {
        var outputs = new[]
        {
            Touch("Song - 01 (70%).gp"), Touch("Song - 01 (70%).mid"), Touch("Song - 01.gp"), Touch("Song - 01.mid"),
            Touch("Song - 01.pdf"), Touch("Song - 01 (speed-up).mid"),
        };

        Assert.Equal(outputs[3], PartPlayback.ChooseFile(outputs));
        Assert.Equal(outputs[2], PartPlayback.ChooseFile([outputs[0], outputs[2], outputs[4]]));
    }

    [Fact]
    public void ChooseFile_TreatsAFileNamed100PercentAsTheFullSpeedFile()
    {
        string slow = Touch("Song - 01 (70%).mid");
        string full = Touch("Song - 01 (100%).mid");
        string fullNumbered = Touch("Song - 01 (100%) (2).mid");

        Assert.Equal(full, PartPlayback.ChooseFile([slow, full]));
        Assert.Equal(fullNumbered, PartPlayback.ChooseFile([slow, fullNumbered]));
    }

    [Fact]
    public void ChooseFile_WithoutAFullSpeedFile_UsesTheFirstPracticeSpeedAndTheSpeedUpFileLast()
    {
        string slow = Touch("Song (70%).mid");
        string fast = Touch("Song (85%).mid");
        string speedUp = Touch("Song (speed-up).mid");

        Assert.Equal(slow, PartPlayback.ChooseFile([slow, fast, speedUp]));
        Assert.Equal(slow, PartPlayback.ChooseFile([speedUp, slow, fast]));
        Assert.Equal(speedUp, PartPlayback.ChooseFile([speedUp]));
    }

    [Fact]
    public void ChooseFile_NumberedNamesRankLikeTheirUnnumberedNames()
    {
        string slow = Touch("Song - 01 (70%) (2).mid");
        string full = Touch("Song - 01 (2).mid");
        string speedUp = Touch("Song - 01 (speed-up) (2).mid");

        Assert.Equal(full, PartPlayback.ChooseFile([slow, speedUp, full]));
        Assert.Equal(slow, PartPlayback.ChooseFile([speedUp, slow]));
    }

    [Fact]
    public void ChooseFile_IgnoresSheetsMissingFilesAndSkippedNames()
    {
        string missing = Path.Combine(root, "out", "gone.mid");

        Assert.Null(PartPlayback.ChooseFile([Touch("Song.pdf"), missing, "Song.mid (exists, skipped)"]));
        Assert.Null(PartPlayback.ChooseFile([]));
    }

    [Fact]
    public void TryPrepare_MidiFile_IsPlayedFromATempCopy_SoTheOutputCanBeOverwritten()
    {
        string midi = Touch("Song.mid");
        string before = Fingerprint(Path.Combine(root, "out"));

        bool ok = PartPlayback.TryPrepare([midi], out var playable, out string problem, TempRoot);

        Assert.True(ok);
        Assert.Equal("", problem);
        Assert.StartsWith(TempRoot, playable!.Path);
        Assert.Equal(File.ReadAllBytes(midi), File.ReadAllBytes(playable.Path));
        playable.Dispose();
        Assert.Equal(before, Fingerprint(Path.Combine(root, "out")));
        Assert.Empty(Directory.EnumerateFileSystemEntries(TempRoot));
    }

    [Fact]
    public void TryPrepare_GuitarProOnly_MakesATempMidi_ThatDisposeRemoves()
    {
        string guitarPro = GuitarProFile("Song - 01.gp");
        string before = Fingerprint(Path.Combine(root, "out"));

        bool ok = PartPlayback.TryPrepare([guitarPro], out var playable, out string problem, TempRoot);

        Assert.True(ok, problem);
        Assert.StartsWith(TempRoot, playable!.Path);
        Assert.Equal(".mid", Path.GetExtension(playable.Path));
        Assert.Equal(MidiHeader, System.Text.Encoding.ASCII.GetString(File.ReadAllBytes(playable.Path), 0, 4));
        playable.Dispose();
        Assert.False(File.Exists(playable.Path));
        Assert.Empty(Directory.EnumerateFileSystemEntries(TempRoot));
        Assert.Equal(before, Fingerprint(Path.Combine(root, "out")));
    }

    [Fact]
    public void TryPrepare_RemovesTempFoldersLeftByAnEarlierCrash_ButNotRecentOnes()
    {
        string old = Path.Combine(TempRoot, "old");
        string recent = Path.Combine(TempRoot, "recent");
        Directory.CreateDirectory(old);
        Directory.CreateDirectory(recent);
        File.WriteAllBytes(Path.Combine(old, "left.mid"), [1]);
        Directory.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-2));

        PartPlayback.TryPrepare([GuitarProFile("Song.gp")], out var playable, out string problem, TempRoot);

        Assert.NotNull(playable);
        Assert.Equal("", problem);
        Assert.False(Directory.Exists(old));
        Assert.True(Directory.Exists(recent));
        playable.Dispose();
    }

    [Fact]
    public void TryPrepare_DisposingTwice_IsHarmless()
    {
        PartPlayback.TryPrepare([GuitarProFile("Song.gp")], out var playable, out _, TempRoot);

        playable!.Dispose();
        playable.Dispose();

        Assert.False(File.Exists(playable.Path));
    }

    [Fact]
    public void TryPrepare_ADeletedFile_GivesAPlainMessage()
    {
        string midi = Touch("Song.mid");
        File.Delete(midi);

        bool ok = PartPlayback.TryPrepare([midi], out var playable, out string problem, TempRoot);

        Assert.False(ok);
        Assert.Null(playable);
        Assert.Contains("not there any more", problem);
    }

    [Fact]
    public void TryPrepare_AFileWithoutMusic_GivesAPlainMessage()
    {
        bool ok = PartPlayback.TryPrepare([Touch("Song.pdf")], out var playable, out string problem, TempRoot);

        Assert.False(ok);
        Assert.Null(playable);
        Assert.Contains("no MIDI or Guitar Pro file", problem);
    }

    [Fact]
    public void TryPrepare_ADamagedGuitarProFile_GivesAPlainMessageAndLeavesNothingBehind()
    {
        bool ok = PartPlayback.TryPrepare([Touch("Song.gp", [9, 9, 9, 9])], out var playable, out string problem, TempRoot);

        Assert.False(ok);
        Assert.Null(playable);
        Assert.Contains("cannot be played", problem);
        Assert.False(Directory.Exists(TempRoot) && Directory.EnumerateFileSystemEntries(TempRoot).Any());
    }

    [Fact]
    public void TryReadSong_GuitarProOnly_ReadsTheNotesInMemoryAndWritesNothing()
    {
        string guitarPro = GuitarProFile("Song - 01.gp");
        string before = Fingerprint(Path.Combine(root, "out"));

        bool ok = PartPlayback.TryReadSong([guitarPro], out var song, out string problem);

        Assert.True(ok, problem);
        Assert.Equal("", problem);
        Assert.NotEmpty(song!.Parts.SelectMany(part => part.Notes));
        Assert.Equal(before, Fingerprint(Path.Combine(root, "out")));
        Assert.False(Directory.Exists(TempRoot));
    }

    [Fact]
    public void TryReadSong_MidiFile_ReadsItsNotes()
    {
        PartPlayback.TryPrepare([GuitarProFile("Song.gp")], out var playable, out _, TempRoot);
        string midi = Touch("Song.mid", File.ReadAllBytes(playable!.Path));
        playable.Dispose();

        bool ok = PartPlayback.TryReadSong([midi], out var song, out string problem);

        Assert.True(ok, problem);
        Assert.NotEmpty(song!.Parts.SelectMany(part => part.Notes));
    }

    [Fact]
    public void TryReadSong_NoMusicFileOrADamagedOne_GivesAPlainMessage()
    {
        Assert.False(PartPlayback.TryReadSong([Touch("Song.pdf")], out var none, out string noMusic));
        Assert.Null(none);
        Assert.Contains("no MIDI or Guitar Pro file", noMusic);

        Assert.False(PartPlayback.TryReadSong([Touch("Bad.gp", [9, 9, 9, 9])], out var broken, out string damaged));
        Assert.Null(broken);
        Assert.StartsWith("This part cannot be shown: ", damaged);

        Assert.False(PartPlayback.TryReadSong([Path.Combine(root, "out", "gone.mid")], out _, out string gone));
        Assert.Contains("not there any more", gone);
    }

    [Theory]
    [InlineData(FileStatus.Pending, "Preview")]
    [InlineData(FileStatus.Failed, "failed")]
    [InlineData(FileStatus.Skipped, "skipped")]
    [InlineData(FileStatus.Cancelled, "stopped")]
    [InlineData(FileStatus.Processing, "still being made")]
    public void WhyNotPlayable_NamesTheReasonInPlainWords(FileStatus status, string expected)
    {
        Assert.Contains(expected, PartPlayback.WhyNotPlayable(status, [Touch("Song.mid")]));
    }

    [Fact]
    public void WhyNotPlayable_IsEmptyForAWrittenPart_AndSaysSoWhenNoMusicFileWasWritten()
    {
        Assert.Equal("", PartPlayback.WhyNotPlayable(FileStatus.Success, [Touch("Song.mid")]));
        Assert.Contains("no MIDI or Guitar Pro file", PartPlayback.WhyNotPlayable(FileStatus.Success, [Touch("Song.pdf")]));
        Assert.Contains("no MIDI or Guitar Pro file", PartPlayback.WhyNotPlayable(FileStatus.Success, []));
    }

    [Fact]
    public async Task GuitarProOnlyRun_EveryWrittenPartPlays_AndTheOutputFolderStaysTheSame()
    {
        string input = Path.Combine(root, "in");
        string output = Path.Combine(root, "result");
        Directory.CreateDirectory(input);
        var frets = Enumerable.Range(0, 16).Select(bar => bar % 5).ToArray();
        File.WriteAllBytes(Path.Combine(input, "song.gp"), TestSongs.ToGuitarProBytes(TestSongs.FromBarFrets(frets)));
        var settings = BuiltInPresets.Create("Every 8 bars");
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = output;
        settings.Output.Format = OutputFormat.GuitarPro;
        settings.Practice.Speeds = "70, 100";

        var result = await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);
        string before = Fingerprint(output);

        var parts = result.Files.Single().Parts;
        Assert.Equal(2, parts.Count);
        foreach (var part in parts)
        {
            Assert.Equal("", PartPlayback.WhyNotPlayable(part.Status, part.Outputs));
            Assert.True(PartPlayback.TryPrepare(part.Outputs, out var playable, out string problem, TempRoot), problem);
            Assert.DoesNotContain("(70%)", playable!.Path);
            playable.Dispose();
        }

        Assert.Equal(before, Fingerprint(output));
        Assert.Empty(Directory.EnumerateFileSystemEntries(TempRoot));
        Assert.Empty(Directory.GetFiles(output, "*.mid", SearchOption.AllDirectories));
    }
}
