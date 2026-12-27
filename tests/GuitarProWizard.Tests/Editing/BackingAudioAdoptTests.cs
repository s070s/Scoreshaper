using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>The waveform strip asks for the bar times while the song's sound is made in the background; a finished one is taken over without waiting.</summary>
public sealed class BackingAudioAdoptTests
{
    private const double OneMillisecond = 0.001;

    private static readonly TimeSpan LongestPreparation = TimeSpan.FromSeconds(30);

    private const string TwoBars = "\\tempo 120 . :4 1.6 1.6 1.6 1.6 | 2.6 2.6 2.6 2.6 |";

    private static IReadOnlyList<double> BarTimesWhenReady(EditorTransport transport)
    {
        Assert.True(SpinWait.SpinUntil(() => transport.BarStartSeconds() is not null, LongestPreparation), "the bar times never came");
        return transport.BarStartSeconds()!;
    }

    [Fact]
    public void AFinishedPreparation_GivesTheBarTimesWithoutPlayOrExport()
    {
        using var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(TwoBars), "", SongPlace.New, [], []));
        using var transport = new EditorTransport(screen);
        transport.PrepareAheadInBackground();

        var times = BarTimesWhenReady(transport);

        Assert.Equal(4, times[^1], OneMillisecond);

        screen.Cursor.GoToBar(1);
        screen.Apply(new InsertBarsCommand(1, 1));
        Assert.Null(transport.BarStartSeconds());
        transport.PrepareAheadInBackground();

        Assert.Equal(6, BarTimesWhenReady(transport)[^1], OneMillisecond);
    }
}
