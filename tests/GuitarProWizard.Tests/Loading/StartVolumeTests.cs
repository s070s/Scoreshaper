using System.Text;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Loading;

/// <summary>A track that starts at volume 0 and is turned up by a volume change before anything is heard takes that level as its start volume.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class StartVolumeTests
{
    private const string Rests = "r r r r | r r r r | r r r r |";

    private static Score Load(string bars) =>
        ScoreReader.Load(Encoding.UTF8.GetBytes($"\\title \"V\" . \\track \"Drums\" {{ volume 0 }} :4 {bars}"));

    private static List<double> Changes(Score score) => score.Tracks[0].Staves[0].Bars
        .SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Automations)
        .Where(change => change.Type == AutomationType.Volume).Select(change => change.Value).ToList();

    [Fact]
    public void ATrackTurnedUpOnItsFirstNote_OpensWithThatVolume_AndKeepsItInASavedFile()
    {
        var score = Load($"{Rests} 3.6{{volume 13}} 3.6 3.6 3.6 |");

        Assert.Equal(13, score.Tracks[0].PlaybackInfo.Volume);
        Assert.Equal(100, new TrackMixer(score).VolumePercent(0));
        Assert.Equal([13.0], Changes(score));
        Assert.Equal(13, TestSongs.RoundTrip(score).Tracks[0].PlaybackInfo.Volume);
    }

    [Theory]
    [InlineData("3.6 3.6 3.6 3.6 | 3.6{volume 13} 3.6 3.6 3.6 |", 0)]
    [InlineData("3.6 3.6 3.6 3.6 |", 0)]
    [InlineData("3.6{volume 0} 3.6 3.6 3.6 | 3.6{volume 13} 3.6 3.6 3.6 |", 13)]
    [InlineData("r{volume 13} r r r | 3.6 3.6 3.6 3.6 |", 13)]
    public void TheStartVolume_ChangesOnlyWhenNoNoteNeedsTheSilence(string bars, int expected)
    {
        var score = Load(bars);

        Assert.Equal(expected, score.Tracks[0].PlaybackInfo.Volume);
    }
}
