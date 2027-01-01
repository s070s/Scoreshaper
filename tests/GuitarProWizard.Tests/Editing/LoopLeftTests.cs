using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Playback;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Loop switched off while the music plays: the round that runs goes on, and a play that only goes on gets no count-in.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class LoopLeftTests : IDisposable
{
    // Two bars of four quarter notes at 120: a bar is 2000 ms and 3840 ticks.
    private const string TwoBars = "\\tempo 120 . :4 1.6 1.6 1.6 1.6 | 2.6 2.6 2.6 2.6 |";
    private static readonly RollTimeRange FirstBar = new(0, 3840);

    private readonly List<IDisposable> opened = [];

    public void Dispose() => opened.ForEach(item => item.Dispose());

    private (EditorScreen Screen, EditorTransport Transport) Open()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(TwoBars), "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        var transport = new EditorTransport(screen) { Loops = true };
        opened.Add(transport);
        opened.Add(screen);
        return (screen, transport);
    }

    [Fact]
    public void ASetLoopThatIsLeft_PlaysOnToTheEndOfTheSong_AndTheBeatDotGoesOn()
    {
        var (screen, transport) = Open();
        transport.HasMetronome = true;
        screen.SetLoop(FirstBar);
        screen.Cursor.NextBeat();
        var (start, _) = transport.BeginTicks(FirstBar, loops: true, fromRangeStart: false);

        var left = transport.EndLoop();

        Assert.NotNull(start!.Loop);
        Assert.Equal((true, (double?)null), left);
        Assert.False(transport.Loops);
        Assert.NotEqual(ClickBeat.None, transport.BeatDotAt(2010));
        // Before the beat the play began at: the round started at the loop's start.
        Assert.NotEqual(ClickBeat.None, transport.BeatDotAt(10));
    }

    [Fact]
    public void ALoopedSelectionThatIsLeft_EndsWhereTheSelectionEnds()
    {
        var (screen, transport) = Open();
        var beats = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        screen.Selection.SelectRange(beats[0], beats[3]);
        transport.Begin(selectionOnly: true);

        var (wasLooped, until) = transport.EndLoop();

        Assert.True(wasLooped);
        Assert.InRange(until!.Value, 1999, 2001);
    }

    [Fact]
    public void ARulerStretchThatIsNotTheSetLoop_EndsAtItsEnd_TheSetLoopGoesOn()
    {
        var (screen, transport) = Open();
        transport.BeginTicks(FirstBar, loops: true, fromRangeStart: true, isTimeSelection: true);
        var stretch = transport.EndLoop();

        screen.SetLoop(FirstBar);
        transport.Loops = true;
        transport.BeginTicks(FirstBar, loops: true, fromRangeStart: true, isTimeSelection: true);
        var trainedLoop = transport.EndLoop();

        Assert.InRange(stretch.Until!.Value, 1999, 2001);
        Assert.Equal((true, (double?)null), trainedLoop);
    }

    [Fact]
    public void APlayThatGoesOn_HasNoCountIn_APlayFromStoppedHasOne()
    {
        var (_, transport) = Open();
        transport.HasCountIn = true;

        var first = transport.Begin().Start!;
        var again = transport.Begin(continues: true).Start!;
        var stretchAgain = transport.BeginTicks(FirstBar, loops: true, fromRangeStart: true, continues: true).Start!;

        Assert.NotNull(first.CountIn);
        Assert.Null(again.CountIn);
        Assert.Null(stretchAgain.CountIn);
    }

    [Theory]
    [InlineData("private void LeaveLoop()", "player.EndLoop(MillisecondsOrNull(until));")]
    [InlineData("private void LeaveLoop()", "player.ChangeTimeline(transport.SoundNow());")]
    [InlineData("private void LeaveLoop()", "if (HasBackingAudio)")]
    [InlineData("public bool PlayLoops", "LeaveLoop();")]
    public void TheWindow_LeavesTheLoopOfTheRunningPlay(string member, string call) =>
        Assert.Contains(call, AppSource.Method(AppSource.File("ViewModels", "EditorViewModel.cs"), member), StringComparison.Ordinal);
}
