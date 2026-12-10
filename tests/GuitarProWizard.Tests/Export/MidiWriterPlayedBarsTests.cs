using GuitarProWizard.Core.Export;

namespace GuitarProWizard.Tests.Export;

public class MidiWriterPlayedBarsTests
{
    private const string Repeated = ". :4 0.6 0.6 0.6 0.6 | \\ro 2.6 2.6 2.6 2.6 | \\rc 2 3.6 3.6 3.6 3.6 | 5.6 5.6 5.6 5.6 |";

    [Fact]
    public void ToBytes_WithPlayedBars_GivesTheExportBytes_AndTheBarsInPlayOrderWithTheirTicks()
    {
        var score = TestSongs.FromAlphaTex(Repeated);

        byte[] plain = MidiWriter.ToBytes(score);
        byte[] withBars = MidiWriter.ToBytes(score, out var played);

        Assert.Equal(plain, withBars);
        Assert.Equal([0, 1, 2, 1, 2, 3], played.Select(bar => (int)bar.Bar.Index));
        Assert.Equal([0, 3840, 7680, 11520, 15360, 19200], played.Select(bar => (int)bar.StartTick));
        Assert.All(played, bar => Assert.Equal(bar.StartTick + 3840, bar.EndTick));
    }
}
