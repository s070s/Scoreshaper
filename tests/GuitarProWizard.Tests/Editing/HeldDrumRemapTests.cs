using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Remap pitches changes every part of a held drum hit, also the part outside the selection (R14-Q18-001).</summary>
[Collection(AlphaTabCollection.Name)]
public class HeldDrumRemapTests
{
    private const int CrashOne = 49;
    private const int CrashTwo = 57;

    private static Score HeldCrash(string secondBar = "49 38 57 38")
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"D\" \\instrument percussion :4 38 38 38 49 | " + secondBar + " |");
        score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[0].Notes[0].IsTieDestination = true;
        BarRules.Finish(score.Tracks[0].Staves[0].Bars);
        return score;
    }

    private static Note Part(Score score, int bar) =>
        score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[bar == 0 ? 3 : 0].Notes[0];

    private static RemapDrumsCommand Remap(params SelectedItem[] items) =>
        new(items, PitchRemap.TryParse("C#3>A3", out var table, out _) ? table : throw new ArgumentException("table"));

    private static SelectedItem First => new(new BeatPosition(0, 0, 0, 0, 3), null);

    private static SelectedItem Second => new(new BeatPosition(0, 0, 1, 0, 0), null);

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void BothPartsChange_StayTied_AndUndoGivesTheSameSong(bool hasFirst, bool hasSecond)
    {
        var score = HeldCrash();
        Assert.Equal(CrashOne, MusicReader.SoundingPitch(Part(score, 0)));
        SelectedItem[] items = [.. hasFirst ? new[] { First } : [], .. hasSecond ? new[] { Second } : []];
        EditTestHelper.AssertUndoRestoresBytes(score, Remap(items));

        Assert.Equal(1, Remap(items).Preview(score).Changing);
        var result = Remap(items).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal([CrashTwo, CrashTwo], new[] { Part(score, 0), Part(score, 1) }.Select(MusicReader.SoundingPitch));
        Assert.True(Part(score, 1).IsTieDestination);
        var later = new AddDrumHitCommand(new BeatPosition(0, 0, 1, 0, 0), 38).Apply(score);
        Assert.True(later.Success, later.Message);
        Assert.True(Part(score, 1).IsTieDestination);
        Assert.Equal(CrashTwo, MusicReader.SoundingPitch(Part(score, 1)));
    }

    [Fact]
    public void WhenOneBeatHasTheNewDrumAlready_BothPartsStay_AndTheBarIsNamed()
    {
        var score = HeldCrash("(49 57) 38 38 38");

        var result = Remap(First).Apply(score);

        Assert.False(result.Success);
        Assert.Contains("bar 2", result.Message, StringComparison.Ordinal);
        Assert.Equal(CrashOne, MusicReader.SoundingPitch(Part(score, 0)));
    }
}
