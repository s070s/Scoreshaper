using AlphaTab.Model;
using GuitarProWizard.Core.Library;

namespace GuitarProWizard.Tests.Library;

/// <summary>What makes two whole songs "the same music" beside their notes: repeat signs, tempo marks and tracks.</summary>
public sealed class SameMusicSongTests
{
    private const string Guitar = "\\track \"Guitar\" :4 0.6 2.6 3.6 5.6 | 7.6 5.6 3.6 2.6 |";
    private const string Bass = "\\track \"Bass\" :4 0.5 0.5 0.5 0.5 | 2.5 2.5 2.5 2.5 |";
    private const string SilentTrack = "\\track \"Silent\" :1 r | r |";

    private static Score Song(string alphaTex = Guitar) => TestSongs.FromAlphaTex(alphaTex);

    private static string Text(Score score) => SongFacts.FingerprintText(score);

    [Fact]
    public void RepeatSignsAndEndings_AreSongMusic()
    {
        var repeatStart = Song();
        repeatStart.MasterBars[0].IsRepeatStart = true;
        var repeatEnd = Song();
        repeatEnd.MasterBars[1].RepeatCount = 2;
        var repeatEndThreeTimes = Song();
        repeatEndThreeTimes.MasterBars[1].RepeatCount = 3;
        var ending = Song();
        ending.MasterBars[1].AlternateEndings = 1;
        var songs = new[] { Song(), repeatStart, repeatEnd, repeatEndThreeTimes, ending };

        Assert.Equal(songs.Length, songs.Select(Text).Distinct().Count());
    }

    [Fact]
    public void ATempoMarkListedTwice_IsOneMark()
    {
        var once = SongWithTempos(100);

        Assert.Equal(Text(once), Text(SongWithTempos(100, 100)));
        Assert.NotEqual(Text(once), Text(SongWithTempos(100, 140)));
    }

    private static Score SongWithTempos(params int[] tempos)
    {
        var score = Song();
        var marks = score.MasterBars[0].TempoAutomations;
        marks.Clear();
        foreach (int tempo in tempos)
        {
            marks.Add(new Automation { Type = AutomationType.Tempo, Value = tempo, RatioPosition = 0 });
        }

        return score;
    }

    [Fact]
    public void TracksInAnotherOrder_AreTheSameMusic_WithOneOtherNoteNot()
    {
        string first = Text(Song($"{Guitar} {Bass}"));
        string otherBass = Bass.Replace("2.5 2.5 2.5 2.5", "2.5 2.5 2.5 3.5", StringComparison.Ordinal);

        Assert.Equal(first, Text(Song($"{Bass} {Guitar}")));
        Assert.NotEqual(first, Text(Song($"{otherBass} {Guitar}")));
    }

    [Fact]
    public void ATrackWithoutNotes_DoesNotMakeAnotherSong()
    {
        Assert.Equal(Text(Song()), Text(Song($"{Guitar} {SilentTrack}")));
    }
}
