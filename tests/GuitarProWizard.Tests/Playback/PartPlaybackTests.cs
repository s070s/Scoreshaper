using System.Security.Cryptography;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Playback;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Tests.Playback;

public sealed class PartPlaybackTests : IDisposable
{
    private readonly TempFolder temp = new("play");

    public void Dispose() => temp.Dispose();

    private string root => temp.Path;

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
    public void TryPrepare_ADeletedFile_GivesAPlainMessage()
    {
        string midi = Touch("Song.mid");
        File.Delete(midi);

        bool ok = PracticePlayback.TryPrepare([midi], new PracticeRequest(), out var result, out string problem);

        Assert.False(ok);
        Assert.Null(result);
        Assert.Contains("not there any more", problem);
    }

    [Fact]
    public void TryPrepare_AFileWithoutMusic_GivesAPlainMessage()
    {
        bool ok = PracticePlayback.TryPrepare([Touch("Song.pdf")], new PracticeRequest(), out var result, out string problem);

        Assert.False(ok);
        Assert.Null(result);
        Assert.Contains("no MIDI or Guitar Pro file", problem);
    }

    [Fact]
    public void TryPrepare_ADamagedGuitarProFile_GivesAPlainMessage()
    {
        bool ok = PracticePlayback.TryPrepare([Touch("Song.gp", [9, 9, 9, 9])], new PracticeRequest(), out var result, out string problem);

        Assert.False(ok);
        Assert.Null(result);
        Assert.StartsWith("This part cannot be practised: ", problem);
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
    }

    [Fact]
    public void TryReadSong_MidiFile_ReadsItsNotes()
    {
        string midi = Touch("Song.mid", MidiWriter.ToBytes(TestSongs.FromBarFrets(0, 2, 3, 5)));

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
            Assert.True(PracticePlayback.TryPrepare(part.Outputs, new PracticeRequest(), out var made, out string problem), problem);
            Assert.NotEmpty(made!.Midi);
            Assert.DoesNotContain("(70%)", PartPlayback.ChooseFile(part.Outputs));
        }

        Assert.Equal(before, Fingerprint(output));
        Assert.Empty(Directory.GetFiles(output, "*.mid", SearchOption.AllDirectories));
    }

    [Theory]
    [InlineData(5, false)]
    [InlineData(0, false)]
    [InlineData(-5, true)]
    public void ChooseFile_TakesGuitarProOnlyWhenItIsNewerThanItsMidi(int midiMinutesAfter, bool takesGuitarPro)
    {
        string guitarPro = Touch("Song - 01.gp");
        string midi = Touch("Song - 01.mid");
        var written = new DateTime(2026, 5, 1, 12, 0, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(guitarPro, written);
        File.SetLastWriteTimeUtc(midi, written.AddMinutes(midiMinutesAfter));

        Assert.Equal(takesGuitarPro ? guitarPro : midi, PartPlayback.ChooseFile([guitarPro, midi]));
    }

    [Fact]
    public void ChooseFile_ANewerFileOfAPracticeSpeed_DoesNotWinOverTheFullSpeed()
    {
        string midi = Touch("Song - 01 (100%).mid");
        string slow = Touch("Song - 01 (70%).gp");
        File.SetLastWriteTimeUtc(midi, new DateTime(2026, 5, 1, 12, 0, 0, DateTimeKind.Utc));

        Assert.Equal(midi, PartPlayback.ChooseFile([slow, midi]));
    }

    [Fact]
    public void ThePictureOfTheStrip_IsOld_WhenItsFileWasWrittenAgainOrIsGone()
    {
        string[] outputs = [Touch("Song - 01.mid")];
        DateTime? atPicture = PartPlayback.WriteTimeOf(outputs);

        Assert.False(PartPlayback.IsPictureOld(atPicture, PartPlayback.WriteTimeOf(outputs)));
        File.SetLastWriteTimeUtc(outputs[0], atPicture!.Value.AddMinutes(1));
        Assert.True(PartPlayback.IsPictureOld(atPicture, PartPlayback.WriteTimeOf(outputs)));
        File.Delete(outputs[0]);
        Assert.True(PartPlayback.IsPictureOld(atPicture, PartPlayback.WriteTimeOf(outputs)));
    }

}
