using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Tracks;
using GuitarProWizard.Tests.Editing;

namespace GuitarProWizard.Tests.Tracks;

/// <summary>Merging tracks keeps the music of bars marked "repeat the previous bar".</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class MergePercentBarTests
{
    /// <summary>Two guitars; the named case says which bars of which guitar carry the sign.</summary>
    private static Score Song(string testCase) => testCase switch
    {
        "source" => Marked("3.6 | 5.6 | 7.6", "3.5 | r | r", [], [1, 2]),
        "target" => Marked("3.6 | r | r", "3.5 | 5.5 | 7.5", [1, 2], []),
        "both" => Marked("3.6 | r | r", "3.5 | r | 7.5", [1, 2], [1]),
        "two bars" => Marked("3.6 | 5.6 | 7.6 | 8.6", "3.5 | 5.5 | r | r", [], [2, 3], isTwoBarSign: true),
        _ => Marked("3.6 | 5.6 | 7.6", "3.5 | -.5 | r", [], [2]),
    };

    private static Score Marked(string first, string second, int[] firstMarks, int[] secondMarks, bool isTwoBarSign = false)
    {
        var score = TrackSongs.Build($"\\track \"A\" :1 {first} |", $"\\track \"B\" :1 {second} |");
        SetMarks(score.Tracks[0], firstMarks, isTwoBarSign);
        SetMarks(score.Tracks[1], secondMarks, isTwoBarSign);
        return score;
    }

    private static void SetMarks(Track track, int[] bars, bool isTwoBarSign)
    {
        for (int index = 0; index < bars.Length; index++)
        {
            var oneOfTwo = index == 0 ? SimileMark.FirstOfDouble : SimileMark.SecondOfDouble;
            track.Staves[0].Bars[bars[index]].SimileMark = isTwoBarSign ? oneOfTwo : SimileMark.Simple;
        }
    }

    /// <summary>What each bar plays on the tracks together: start, length and pitch of every note.</summary>
    private static List<string> Heard(Score score)
    {
        var music = MusicReader.Read(score, [.. Enumerable.Range(0, score.Tracks.Count)], CompareMode.NotesAndRhythm);
        return [.. Enumerable.Range(0, music.BarCount).Select(bar => string.Join(" ",
            music.Tracks.SelectMany(track => track.Bars[bar].Notes).Select(note => $"{note.Start}:{note.Duration}:{note.Pitch}").Order()))];
    }

    private static void Merge(Score score) =>
        TrackOperationRunner.Apply(score, [new TrackOperationSettings { Kind = TrackOperationKind.Merge, Rule = "All" }], OperationTiming.BeforeSplit);

    [Theory]
    [InlineData("source")]
    [InlineData("target")]
    [InlineData("both")]
    [InlineData("two bars")]
    [InlineData("tied")]
    public void Merge_PlaysWhatBothTracksPlayed(string testCase)
    {
        var score = Song(testCase);
        var expected = Heard(score);

        Merge(score);

        Assert.Single(score.Tracks);
        Assert.Equal(expected, Heard(score));
        Assert.Equal(expected, Heard(TrackSongs.RoundTrip(score)));
    }

    [Theory]
    [InlineData("source")]
    [InlineData("target")]
    [InlineData("both")]
    [InlineData("two bars")]
    [InlineData("tied")]
    public void EditorMerge_PlaysWhatBothTracksPlayed_AndUndoGivesTheSignsBack(string testCase)
    {
        var score = Song(testCase);
        var expected = Heard(score);

        Assert.True(new MergeTracksAsVoicesCommand([0, 1]).Apply(score).Success);

        Assert.Equal(expected, Heard(score));
        Assert.Equal(expected, Heard(TrackSongs.RoundTrip(score)));
        EditTestHelper.AssertUndoAndRedo(Song(testCase), new MergeTracksAsVoicesCommand([0, 1]));
    }

    [Fact]
    public void Merge_KeepsTheSignOnlyWhereEveryTrackHasIt_AndStrikesANoteTiedIntoTheWrittenBar()
    {
        var shared = Song("both");
        var tied = Song("tied");

        Merge(shared);
        Merge(tied);

        Assert.Equal([SimileMark.None, SimileMark.Simple, SimileMark.None], shared.Tracks[0].Staves[0].Bars.Select(bar => bar.SimileMark));
        var writtenNotes = tied.Tracks[0].Staves[0].Bars[2].Voices.SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes);
        Assert.All(writtenNotes, note => Assert.False(note.IsTieDestination));
    }
}
