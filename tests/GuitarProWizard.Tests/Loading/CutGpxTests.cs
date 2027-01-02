using System.IO.Compression;
using System.Text;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Loading;

/// <summary>A Guitar Pro 6 file of which only a part was copied says so, in place of being called damaged.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class CutGpxTests : IDisposable
{
    private readonly TempFolder temp = new("cutgpx");

    public void Dispose() => temp.Dispose();

    private static byte[] Song()
    {
        byte[] zip = TestSongs.ToGuitarProBytes(TestSongs.FromBarFrets(3, 5, 7, 9));
        using var archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
        using var entry = archive.GetEntry("Content/score.gpif")!.Open();
        using var text = new MemoryStream();
        entry.CopyTo(text);
        return Packed(text.ToArray());
    }

    private static byte[] Packed(byte[] scoreText) => RseMixTests.Compressed(RseMixTests.ContainerOf(scoreText));

    private string ReasonOf(byte[] file)
    {
        string path = Path.Combine(temp.Path, "song.gpx");
        File.WriteAllBytes(path, file);
        var error = Assert.ThrowsAny<Exception>(() =>
        {
            NestingGuard.Check(file);
            ScoreReader.Load(file);
        });
        return ReadFailures.Describe(error, path);
    }

    [Fact]
    public void TheWholeSong_Opens()
    {
        byte[] file = Song();

        NestingGuard.Check(file);

        Assert.Equal(4, ScoreReader.Load(file).MasterBars.Count);
    }

    [Theory]
    [InlineData(5)]
    [InlineData(20)]
    [InlineData(40)]
    [InlineData(60)]
    public void ACutSong_EndsTooEarly(int percent)
    {
        byte[] file = Song();

        Assert.Equal(ReadFailures.CutShort, ReasonOf(file[..(file.Length * percent / 100)]));
    }

    [Fact]
    public void ASongCutInsideItsLengthNumber_EndsTooEarly() => Assert.Equal(ReadFailures.CutShort, ReasonOf(Song()[..6]));

    [Fact]
    public void ASongCutInsideACopyStep_EndsTooEarly()
    {
        // Three new bytes (0, 11, 24 bits), then a copy step (1) with its word size (1111) and nothing behind it.
        byte[] file = [.. "BCFZ"u8, .. BitConverter.GetBytes(5_000), 0b0110_1000, 0b0100_1000, 0b0110_1000, 0b1101_1111];

        Assert.Equal(ReadFailures.CutShort, ReasonOf(file));
    }

    [Fact]
    public void AWrongCopyStepInsideTheFile_StaysDamaged()
    {
        // The first step copies bytes from before the start of the file.
        byte[] file = [.. "BCFZ"u8, .. BitConverter.GetBytes(5_000), 0b1001_0111, 0b1000_0000, .. new byte[100]];

        Assert.Equal(ReadFailures.Damaged, ReasonOf(file));
    }

    [Fact]
    public void AWholeFileWithABrokenScore_StaysDamaged() =>
        Assert.Equal(ReadFailures.Damaged, ReasonOf(Packed(Encoding.UTF8.GetBytes("<GPIF><Score><Title>Half a so"))));
}
