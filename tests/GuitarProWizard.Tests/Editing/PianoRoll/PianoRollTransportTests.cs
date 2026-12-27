using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

public class PianoRollTransportTests : IDisposable
{
    private const int Quarter = 960;
    private const int Bar = Quarter * 4;
    private const double TheSameMillisecond = 1;

    // Bars of four quarter notes: bar 1 at 120 beats per minute (2000 ms), bar 2 at 60 (4000 ms), bar 3 at 120.
    private const string Tempos = "\\tempo 120 . :4 1.6 1.6 1.6 1.6 | \\tempo 60 2.6 2.6 2.6 2.6 | \\tempo 120 3.6 3.6 3.6 3.6 |";

    private readonly List<IDisposable> opened = [];

    public void Dispose()
    {
        opened.ForEach(item => item.Dispose());
        GC.SuppressFinalize(this);
    }

    private (EditorScreen Screen, EditorTransport Transport) Open()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(Tempos), "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        var transport = new EditorTransport(screen);
        opened.Add(transport);
        opened.Add(screen);
        return (screen, transport);
    }

    [Fact]
    public void BeginTicks_FromTheRangeStart_PlaysTheStretchOnce()
    {
        var (_, transport) = Open();

        var (start, problem) = transport.BeginTicks(new RollTimeRange(Bar, 2 * Bar), loops: false, fromRangeStart: true);

        Assert.Equal("", problem);
        Assert.InRange(Math.Abs(start!.Milliseconds - 2000), 0, TheSameMillisecond);
        Assert.InRange(Math.Abs(start.Until!.Value - 6000), 0, TheSameMillisecond);
        Assert.Null(start.Loop);
        Assert.True(transport.IsPlaying);
    }

    [Fact]
    public void BeginTicks_WithLooping_GoesRoundBetweenTheEnds()
    {
        var (_, transport) = Open();

        var (start, _) = transport.BeginTicks(new RollTimeRange(Bar, 2 * Bar), loops: true, fromRangeStart: true);

        Assert.Null(start!.Until);
        Assert.InRange(Math.Abs(start.Loop!.Value.Start - 2000), 0, TheSameMillisecond);
        Assert.InRange(Math.Abs(start.Loop.Value.End - 6000), 0, TheSameMillisecond);
    }

    [Fact]
    public void BeginTicks_NotFromTheRangeStart_StartsAtTheCursorButStillLoopsTheRange()
    {
        var (screen, transport) = Open();
        screen.Cursor.GoToBar(2);

        var (start, _) = transport.BeginTicks(new RollTimeRange(0, 3 * Bar), loops: true, fromRangeStart: false);

        Assert.InRange(Math.Abs(start!.Milliseconds - 6000), 0, TheSameMillisecond);
        Assert.Equal(0, start.Loop!.Value.Start);
        Assert.True(start.Loop.Value.End > start.Milliseconds, $"the loop ends at {start.Loop.Value.End}");
    }

    [Fact]
    public void BeginTicks_ADraggedRangeRightToLeft_PlaysTheSameStretch()
    {
        var (_, transport) = Open();

        var (start, _) = transport.BeginTicks(new RollTimeRange(2 * Bar, Bar), loops: false, fromRangeStart: true);

        Assert.InRange(Math.Abs(start!.Milliseconds - 2000), 0, TheSameMillisecond);
    }

    [Fact]
    public void BeginTicks_AStretchOutsideTheSong_SaysSoAndDoesNotPlay()
    {
        var (_, transport) = Open();

        var (start, problem) = transport.BeginTicks(new RollTimeRange(10 * Bar, 11 * Bar), loops: false, fromRangeStart: true);

        Assert.Null(start);
        Assert.NotEqual("", problem);
        Assert.False(transport.IsPlaying);
    }

    [Fact]
    public void WrittenTickAt_IsTheTickOfTheHeardTime()
    {
        var (_, transport) = Open();
        transport.PrepareAhead();

        Assert.Equal(Quarter, transport.WrittenTickAt(500));
        Assert.Equal(Bar + Quarter, transport.WrittenTickAt(3000));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(0)]
    public void BeginTicks_WithLoopOnAndTheCursorAtTheEnd_StartsInTheLastBar(int firstLoopedBar)
    {
        var (screen, transport) = Open();
        screen.Cursor.LastItem();
        screen.Cursor.NextBeat();
        Assert.True(screen.Cursor.IsAtEnd);

        var (start, problem) = transport.BeginTicks(new RollTimeRange(firstLoopedBar * Bar, 3 * Bar), loops: true, fromRangeStart: false);

        Assert.Equal("", problem);
        Assert.InRange(Math.Abs(start!.Milliseconds - 6000), 0, TheSameMillisecond);
    }
}
