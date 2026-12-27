using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>The times at which the bars are played, which place the waveform strip under the overview (<see cref="EditorTransport.BarTimes"/>); no sound device is used.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class BackingAudioBarTimesTests
{
    private const double OneMillisecond = 0.001;

    // At 120, 60 and 200 beats a minute four quarter notes last 2, 4 and 1.2 seconds.
    private const string Tempos = "\\tempo 120 . :4 1.6 1.6 1.6 1.6 | \\tempo 60 2.6 2.6 2.6 2.6 | \\tempo 200 3.6 3.6 3.6 3.6 |";

    // Each bar lasts 2.4 seconds; bars 2 and 3 are played twice.
    private const string Repeats = "\\tempo 100 . :4 1.6 1.6 1.6 1.6 | \\ro 2.6 2.6 2.6 2.6 | \\rc 2 3.6 3.6 3.6 3.6 | 4.6 4.6 4.6 4.6 |";

    // Four bars of 2.4 seconds without any repeat sign.
    private const string Plain = "\\tempo 100 . :4 1.6 1.6 1.6 1.6 | 2.6 2.6 2.6 2.6 | 3.6 3.6 3.6 3.6 | 4.6 4.6 4.6 4.6 |";

    // Bar 2 is a first ending and bar 3 the second one.
    private const string Endings = "\\tempo 100 . \\ro :4 1.6 1.6 1.6 1.6 | \\ae 1 \\rc 2 2.6 2.6 2.6 2.6 | \\ae 2 3.6 3.6 3.6 3.6 | 4.6 4.6 4.6 4.6 |";

    private static EditorScreen OpenScreen(Score score) => new(new EditorSong(score, "", SongPlace.New, [], []));

    private static IReadOnlyList<(double Start, double End)?> TimesOf(EditorTransport transport)
    {
        Assert.True(transport.PrepareAhead());
        var times = transport.BarTimes();
        Assert.NotNull(times);
        return times!;
    }

    private static void AssertTimes((double Start, double End)?[] expected, IReadOnlyList<(double Start, double End)?> actual)
    {
        Assert.Equal(expected.Length, actual.Count);
        for (int index = 0; index < expected.Length; index++)
        {
            Assert.Equal(expected[index].HasValue, actual[index].HasValue);
            if (expected[index] is { } time)
            {
                Assert.Equal(time.Start, actual[index]!.Value.Start, OneMillisecond);
                Assert.Equal(time.End, actual[index]!.Value.End, OneMillisecond);
            }
        }
    }

    [Fact]
    public void BeforeTheSongsSoundIsMade_ThereAreNoTimes_AndAskingNeverWaitsForIt()
    {
        using var screen = OpenScreen(TestSongs.FromAlphaTex(Tempos));
        using var transport = new EditorTransport(screen);

        Assert.Null(transport.BarTimes());
    }

    [Fact]
    public void EachBarStartsWhereTheBarBeforeEnded()
    {
        using var screen = OpenScreen(TestSongs.FromAlphaTex(Tempos));
        using var transport = new EditorTransport(screen);

        AssertTimes([(0, 2), (2, 6), (6, 7.2)], TimesOf(transport));
    }

    [Fact]
    public void WithRepeats_ABarIsAsLongAsItsFirstRound_AndStraightThroughHasNoGap()
    {
        using var screen = OpenScreen(TestSongs.FromAlphaTex(Repeats));
        using var transport = new EditorTransport(screen);

        AssertTimes([(0, 2.4), (2.4, 4.8), (4.8, 7.2), (12, 14.4)], TimesOf(transport));

        transport.PlaysRepeats = false;

        AssertTimes([(0, 2.4), (2.4, 4.8), (4.8, 7.2), (7.2, 9.6)], TimesOf(transport));
    }

    [Fact]
    public void AFirstEnding_IsAsLongAsItsOwnBar()
    {
        using var screen = OpenScreen(TestSongs.FromAlphaTex(Endings));
        using var transport = new EditorTransport(screen);

        AssertTimes([(0, 2.4), (2.4, 4.8), (7.2, 9.6), (9.6, 12)], TimesOf(transport));
    }

    [Fact]
    public void TheBarWithDaCapoIsAsLongAsItself_AndABarThatIsNeverPlayedHasNoTimes()
    {
        var score = TestSongs.FromAlphaTex(Plain);
        score.MasterBars[1].AddDirection(Direction.TargetFine);
        score.MasterBars[2].AddDirection(Direction.JumpDaCapoAlFine);
        using var screen = OpenScreen(score);
        using var transport = new EditorTransport(screen);

        AssertTimes([(0, 2.4), (2.4, 4.8), (4.8, 7.2), null], TimesOf(transport));
    }
}
