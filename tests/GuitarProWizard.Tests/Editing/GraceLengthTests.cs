using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A grace note has no written length, so the length tools work from the short time it really sounds.</summary>
public class GraceLengthTests
{
    private const string GraceSong = "1.6.4 3.6.32{gr} 5.6.4 6.6.4 7.6.4 |";
    private const int Seeds = 12;

    private static Score Open() => TestSongs.FromAlphaTex(Song(GraceSong));

    private static Beat GraceBeat(Score score) => score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[1];

    private static Note Grace(Score score) => GraceBeat(score).Notes[0];

    private static List<SelectedItem> GraceOnly => [new SelectedItem(Beat(0, 1), null)];

    [Fact]
    public void Humanize_LeavesTheSoundLengthOfAGraceNote_AndASaveAddsNoLetRing()
    {
        for (int seed = 1; seed <= Seeds; seed++)
        {
            var score = Open();

            var result = new HumanizeCommand(GraceOnly, 10, 10, 100, seed).Apply(score);

            Assert.True(result.Success, result.Message);
            Assert.Null(NotePerformances.Get(Grace(score))?.LengthTicks);
            Assert.False(Grace(TestSongs.RoundTrip(score)).IsLetRing);
        }
    }

    [Fact]
    public void Randomize_LeavesTheSoundLengthOfAGraceNote()
    {
        var settings = new RandomizeSettings(LengthPercent: 50, StartTicks: 30, EndTicks: 60);
        for (int seed = 1; seed <= Seeds; seed++)
        {
            var score = Open();

            new RandomizeCommand(GraceOnly, settings, seed).Apply(score);

            Assert.Null(NotePerformances.Get(Grace(score))?.LengthTicks);
        }
    }

    [Fact]
    public void ChangeDurations_WorksFromTheSoundOfAGraceNote()
    {
        var score = Open();
        int sound = (int)Math.Round(GraceBeat(score).PlaybackDuration);

        Assert.False(new ChangeDurationCommand(GraceOnly, true, 100, false).Apply(score).Success);
        Assert.False(new ChangeDurationCommand(GraceOnly, false, sound, false).Apply(score).Success);
        Assert.Null(NotePerformances.Get(Grace(score))?.LengthTicks);
        Assert.True(new ChangeDurationCommand(GraceOnly, true, 50, false).Apply(score).Success);

        Assert.Equal(sound / 2, NotePerformances.Get(Grace(score))?.LengthTicks);
        EditTestHelper.AssertUndoRestoresBytes(Open(), new ChangeDurationCommand(GraceOnly, true, 50, false));
    }
}
