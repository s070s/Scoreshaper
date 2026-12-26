using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Playback;
using GuitarProWizard.Tests.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Playback;

/// <summary>What is changed while a song waits for its sounds is what it starts with (SS-QB-C12-C07).</summary>
[Collection(AlphaTabCollection.Name)]
public class SongPlayStateWaitingTests
{
    private const int Channel = 1;
    private const int Volume = 7;

    private static SoundTimeline Timeline(string bar) => SoundTimeline.From(MidiWriter.ToBytes(TestSongs.FromAlphaTex($"\\title \"T\" . {bar}")));

    private static SongPlayState Waiting()
    {
        var state = new SongPlayState();
        state.Wait(new WaitingStart(Timeline(":4 3.6 r r r |"), TimeSpan.Zero, [], 100, new SpeedTrainer(60, 100)));
        return state;
    }

    [Fact]
    public void ASpeedChosenWhileWaiting_IsTheSpeedOfTheStart_AndLeavesNoTrainer()
    {
        var state = Waiting();

        state.SetSpeed(50);

        Assert.Equal(50, state.Waiting!.SpeedPercent);
        Assert.Null(state.Waiting.Trainer);
    }

    [Fact]
    public void SilentTracks_TheTimeline_AndTheStart_ChangeWhileWaiting()
    {
        var state = Waiting();
        var clicks = Timeline(":4 5.6 r r r |");

        state.SetSilentChunks([2, 3]);
        state.ChangeTimeline(clicks);
        state.Seek(TimeSpan.FromSeconds(12));

        Assert.Equal([2, 3], state.Waiting!.SilentChunks);
        Assert.Same(clicks, state.Waiting.Timeline);
        Assert.Equal(TimeSpan.FromSeconds(12), state.Waiting.Start);
        Assert.Equal(TimeSpan.FromSeconds(12), state.WaitingPosition);
    }

    [Fact]
    public void AVolumeMovedWhileWaiting_IsKept_TheLastValueOfEachController()
    {
        var state = Waiting();

        state.SetChannelController(Channel, Volume, 20, 1);
        state.SetChannelController(Channel, Volume, 90, 1);

        var kept = Assert.Single(state.Waiting!.Controllers);
        Assert.Equal((Channel, Volume, 1), kept.Key);
        Assert.Equal(90, kept.Value);
    }

    [Fact]
    public void ASongThatHasStarted_HasNothingWaiting()
    {
        var state = Waiting();
        state.Start();

        state.SetSpeed(50);

        Assert.Null(state.Waiting);
    }

    [Fact]
    public void ThePlayer_PassesEveryChangeToTheWaitingSong_AndStartsFromIt()
    {
        string player = AppSource.File("Sound", "SongPlayer.cs");

        Assert.Contains("state.SetSpeed(percent);", AppSource.Method(player, "public void SetSpeed("));
        Assert.Contains("state.ChangeTimeline(timeline);", AppSource.Method(player, "public void ChangeTimeline("));
        Assert.Contains("state.SetSilentChunks(", AppSource.Method(player, "public void SetSilentChunks("));
        Assert.Contains("state.SetChannelController(", AppSource.Method(player, "public void SetChannelController("));
        Assert.Contains("state.Seek(position);", AppSource.Method(player, "public void Seek("));
        string start = AppSource.Method(player, "private void StartSound(");
        Assert.Contains("var waiting = state.Waiting!;", start);
        Assert.True(start.IndexOf("engine.Play(", StringComparison.Ordinal) < start.IndexOf("engine.SetChannelController(", StringComparison.Ordinal));
    }
}
