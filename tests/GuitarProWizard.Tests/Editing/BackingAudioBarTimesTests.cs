using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>The times at which the bars are played, which place the waveform strip under the overview (<see cref="EditorTransport.BarStartSeconds"/>); no sound device is used.</summary>
public sealed class BackingAudioBarTimesTests
{
    private const double OneMillisecond = 0.001;

    // At 120, 60 and 200 beats a minute four quarter notes last 2, 4 and 1.2 seconds.
    private const string Tempos = "\\tempo 120 . :4 1.6 1.6 1.6 1.6 | \\tempo 60 2.6 2.6 2.6 2.6 | \\tempo 200 3.6 3.6 3.6 3.6 |";

    // Each bar lasts 2.4 seconds; bars 2 and 3 are played twice.
    private const string Repeats = "\\tempo 100 . :4 1.6 1.6 1.6 1.6 | \\ro 2.6 2.6 2.6 2.6 | \\rc 2 3.6 3.6 3.6 3.6 | 4.6 4.6 4.6 4.6 |";

    private static EditorScreen OpenScreen(string alphaTex) =>
        new(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], []));

    private static void AssertTimes(double[] expected, IReadOnlyList<double>? actual)
    {
        Assert.NotNull(actual);
        Assert.Equal(expected.Length, actual!.Count);
        for (int index = 0; index < expected.Length; index++)
        {
            Assert.Equal(expected[index], actual[index], OneMillisecond);
        }
    }

    [Fact]
    public void BeforeTheSongsSoundIsMade_ThereAreNoTimes_AndAskingNeverWaitsForIt()
    {
        using var screen = OpenScreen(Tempos);
        using var transport = new EditorTransport(screen);

        Assert.Null(transport.BarStartSeconds());
    }

    [Fact]
    public void EachBarStartsWhereTheBarBeforeEnded_AndTheLastNumberIsTheEndOfTheSong()
    {
        using var screen = OpenScreen(Tempos);
        using var transport = new EditorTransport(screen);
        Assert.True(transport.PrepareAhead());

        AssertTimes([0, 2, 6, 7.2], transport.BarStartSeconds());
    }

    [Fact]
    public void WithRepeats_ABarIsPlacedAtItsFirstTime_AndStraightThroughHasNoGap()
    {
        using var screen = OpenScreen(Repeats);
        using var transport = new EditorTransport(screen);
        Assert.True(transport.PrepareAhead());

        var written = transport.BarStartSeconds();
        transport.PlaysRepeats = false;
        Assert.True(transport.PrepareAhead());
        var straight = transport.BarStartSeconds();

        Assert.Equal(5, written!.Count);
        Assert.Equal(0, written[0], OneMillisecond);
        Assert.Equal(2.4, written[1], OneMillisecond);
        Assert.Equal(4.8, written[2], OneMillisecond);
        Assert.True(written.Zip(written.Skip(1)).All(pair => pair.Second >= pair.First));
        AssertTimes([0, 2.4, 4.8, 7.2, 9.6], straight);
    }
}
