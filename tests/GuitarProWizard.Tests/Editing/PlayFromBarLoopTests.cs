using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Play from bar with a loop on: a bar behind the loop plays to the end of the song without it.</summary>
public sealed class PlayFromBarLoopTests
{
    private const long Bar = 3840;
    private const double BarMilliseconds = 2000;
    private const double OneMillisecond = 1;

    private const string FourBars = "\\tempo 120 . :4 1.6 1.6 1.6 1.6 | 2.6 2.6 2.6 2.6 | 3.6 3.6 3.6 3.6 | 4.6 4.6 4.6 4.6 |";

    /// <summary>Bars 1 and 2 are the loop; the cursor is at the given bar (from 0), or behind the last beat.</summary>
    private static (PlayStartResult Start, EditorTransport Transport) Begin(int? cursorBar, bool playsFromCursor)
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(FourBars), "", SongPlace.New, [], []));
        var transport = new EditorTransport(screen) { Loops = true };
        if (cursorBar is { } bar)
        {
            screen.Cursor.GoToBar(bar);
        }
        else
        {
            screen.Cursor.LastItem();
            screen.Cursor.NextBeat();
        }

        var (start, problem) = transport.BeginTicks(new RollTimeRange(0, Bar * 2), loops: true, fromRangeStart: false, playsFromCursor: playsFromCursor);
        Assert.Equal("", problem);
        return (new PlayStartResult(start!.Milliseconds, start.Loop, start.Until), transport);
    }

    private sealed record PlayStartResult(double Milliseconds, (double Start, double End)? Loop, double? Until);

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void ABarBehindTheLoop_PlaysToTheEndWithoutTheLoop(int bar)
    {
        var (start, _) = Begin(bar, playsFromCursor: true);

        Assert.InRange(Math.Abs(start.Milliseconds - (bar * BarMilliseconds)), 0, OneMillisecond);
        Assert.Null(start.Loop);
        Assert.Null(start.Until);
    }

    [Fact]
    public void ARestartBehindTheLoop_StartsAtTheLoopsStart()
    {
        var (start, _) = Begin(3, playsFromCursor: false);

        Assert.Equal(0, start.Milliseconds, OneMillisecond);
        Assert.NotNull(start.Loop);
    }

    [Fact]
    public void ARestartWithTheCursorAtTheEndOfTheSong_StartsAtTheLoopsStart()
    {
        var (start, _) = Begin(null, playsFromCursor: false);

        Assert.Equal(0, start.Milliseconds, OneMillisecond);
        Assert.NotNull(start.Loop);
    }

    [Fact]
    public void ABarInsideTheLoop_StillPlaysOnIntoTheLoop()
    {
        var (start, _) = Begin(1, playsFromCursor: true);

        Assert.Equal(BarMilliseconds, start.Milliseconds, OneMillisecond);
        Assert.NotNull(start.Loop);
    }
}
