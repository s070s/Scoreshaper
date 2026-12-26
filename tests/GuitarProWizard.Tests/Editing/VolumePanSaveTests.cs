using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A Guitar Pro save keeps no volume or pan change inside a song: it names them, and a change on the first beat becomes the track's own value.</summary>
[Collection(AlphaTabCollection.Name)]
public class VolumePanSaveTests
{
    private const string Lost = "the volume and pan changes inside the song are left out";

    private static Score Song()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" :4 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 | \\track \"H\" :4 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 |");
        foreach (var track in score.Tracks)
        {
            track.PlaybackInfo.Volume = 8;
            track.PlaybackInfo.Balance = 8;
        }

        return score;
    }

    private static void Change(Score score, int bar, AutomationType type, double value) =>
        score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[0].Automations.Add(new Automation { Type = type, Value = value });

    private static (string Warning, Score Reopened) Save(Score score)
    {
        using var folder = new TempFolder("volumepan");
        string target = Path.Combine(folder.Path, "song.gp");
        Assert.Equal("", new SongSaver(_ => "", _ => true, null, false).Save(score, target, null, out string warning));
        return (warning, ScoreReader.LoadFile(target));
    }

    [Fact]
    public void ALaterVolumeAndPanChange_IsNamedByTheSave()
    {
        var score = Song();
        Change(score, 1, AutomationType.Volume, 12);
        Change(score, 1, AutomationType.Balance, 2);

        Assert.Contains($"{Lost} (1 track)", Save(score).Warning);
    }

    [Fact]
    public void ASongWithoutSuchChanges_GetsNoSentence()
    {
        Assert.DoesNotContain(Lost, Save(Song()).Warning);
    }

    [Fact]
    public void AChangeOnTheFirstBeat_IsTheTracksOwnValueInTheFile_AndTheSongStaysAsItWas()
    {
        var score = Song();
        Change(score, 0, AutomationType.Volume, 12);
        Change(score, 0, AutomationType.Balance, 2);

        var (warning, reopened) = Save(score);

        Assert.DoesNotContain(Lost, warning);
        Assert.Equal(12, reopened.Tracks[0].PlaybackInfo.Volume);
        Assert.Equal(2, reopened.Tracks[0].PlaybackInfo.Balance);
        Assert.Equal(8, reopened.Tracks[1].PlaybackInfo.Volume);
        Assert.Equal(8, score.Tracks[0].PlaybackInfo.Volume);
        Assert.Equal(8, score.Tracks[0].PlaybackInfo.Balance);
    }

    [Fact]
    public void AChangeOnTheFirstBeat_IsScaledAsTheMixerHasTheTrack()
    {
        var score = Song();
        Change(score, 0, AutomationType.Volume, 12);
        TrackOwnLevels.Of(score.Tracks[0]);
        score.Tracks[0].PlaybackInfo.Volume = 4; // the mixer at half

        Assert.Equal(6, Save(score).Reopened.Tracks[0].PlaybackInfo.Volume);
    }
}
