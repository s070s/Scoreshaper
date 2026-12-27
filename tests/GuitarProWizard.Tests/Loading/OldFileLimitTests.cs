using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Loading;

/// <summary>An old Guitar Pro file above the safety limits of the reader is not only "damaged".</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class OldFileLimitTests : IDisposable
{
    private const string TooLong = "This older Guitar Pro file has more than 1,000 bars, 100 tracks or 100 beats in one bar, which ScoreShaper cannot read, " +
        "or it is damaged. Open it in Guitar Pro and save it as .gp.";

    private readonly TempFolder folder = new("old-limit");

    public void Dispose() => folder.Dispose();

    private string SentenceFor(byte[] bytes)
    {
        string path = Path.Combine(folder.Path, "song.gp5");
        File.WriteAllBytes(path, bytes);
        var error = Assert.ThrowsAny<Exception>(() => ScoreReader.Load(bytes));
        return ReadFailures.Describe(error, path);
    }

    private static byte[] Song(int bars, int beats) => new OldSongBuilder().Build(
        [.. Enumerable.Range(0, bars).Select(_ => new[] { Enumerable.Range(0, beats).Select(_ => new TestBeat()).ToArray() })]);

    [Theory]
    [InlineData(1200, 1)]
    [InlineData(1, 101)]
    public void AFileAboveALimit_SaysSo(int bars, int beats)
    {
        Assert.Equal(TooLong, SentenceFor(Song(bars, beats)));
    }

    [Fact]
    public void AFileThatIsCutShort_StillEndsTooEarly()
    {
        byte[] whole = Song(4, 4);

        Assert.Equal(ReadFailures.CutShort, SentenceFor(whole[..(whole.Length - 20)]));
    }

    [Fact]
    public void AWrongCountOfBendPoints_IsStillDamaged()
    {
        var bent = new TestNote(1, 5) { Bend = [(0, 0), (60, 100)] };
        byte[] bytes = new OldSongBuilder().Build([[new TestBeat { Notes = [bent] }]]);
        // The kind of the bend (1), its height (100) and the count of its points.
        byte[] headOfTheBend = [1, 100, 0, 0, 0, 2, 0, 0, 0];
        int bend = bytes.AsSpan().IndexOf(headOfTheBend);
        BitConverter.TryWriteBytes(bytes.AsSpan(bend + 5), 5000);

        Assert.Equal(ReadFailures.Damaged, SentenceFor(bytes));
    }
}
