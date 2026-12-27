using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Playback;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Playback;

/// <summary>The count-in before a song whose first bar is short and not marked as a pickup.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class ShortFirstBarCountInTests
{
    private const double Beat = 60_000.0 / 134;

    private static PlayedBar[] Song(int firstBeats, double lead = 0)
    {
        double secondStart = firstBeats * Beat;
        // A marked pickup keeps the 4/4 of its bar; its lead is the part that is missing.
        int numerator = lead > 0 ? 4 : firstBeats;
        return [new PlayedBar(0, secondStart, numerator, 4, Beat, LeadMilliseconds: lead, LeadsIntoMeter: true), new PlayedBar(secondStart, secondStart + (4 * Beat), 4, 4, Beat)];
    }

    private static List<int> Keys(CountIn countIn) => [.. countIn.Clicks.Where(click => click.IsNoteOn).Select(click => (int)click.Data1)];

    [Theory]
    [InlineData(2)]
    [InlineData(1)]
    public void AVeryShortFirstBar_IsCountedInWithABarOfTheSecond(int firstBeats)
    {
        var countIn = ClickTrack.CountInBefore(Song(firstBeats), 0)!;

        Assert.Equal([76, 77, 77, 77], Keys(countIn));
        Assert.Equal(4 * Beat, countIn.LengthMilliseconds, 3);
        Assert.Equal(8, Keys(ClickTrack.CountInBefore(Song(firstBeats), 0, countInBars: ClickSounds.TwoBars)!).Count);
    }

    [Fact]
    public void AFirstBarOnlyALittleShorter_OrAMarkedPickup_OrALaterStart_StaysAsItWas()
    {
        Assert.Equal(3, Keys(ClickTrack.CountInBefore(Song(3), 0)!).Count);
        Assert.Equal(4 * Beat, ClickTrack.CountInBefore(Song(1, lead: 3 * Beat), 0)!.LengthMilliseconds, 3);
        Assert.Equal([76, 77, 77, 77], Keys(ClickTrack.CountInBefore(Song(4), 4 * Beat)!));
    }

    [Theory]
    [InlineData("\\ts 1 4 :4 0.6 | \\ts 4 4 :4 0.6 1.6 2.6 3.6 |", 4)]
    [InlineData("\\ts 3 8 :8 0.6 1.6 2.6 | \\ts 9 8 :8 0.6 1.6 2.6 3.6 0.6 1.6 2.6 3.6 0.6 |", 9)]
    [InlineData("\\ts 4 4 :4 0.6 1.6 2.6 3.6 | \\ts 8 4 :4 0.6 1.6 2.6 3.6 0.6 1.6 2.6 3.6 |", 4)]
    [InlineData("\\ts 1 4 :4 0.6 | \\ts 4 4 :4 0.6 1.6 2.6 3.6 | \\ts 1 4 :4 0.6 |", 1)]
    public void TheEditor_CountsAShortFirstBarAsTheSecond_OnlyWhenItLeadsIntoTheMeter(string bars, int clicks)
    {
        var playback = new EditorPlayback(TestSongs.FromAlphaTex("\\tempo 120 . " + bars));
        Assert.True(playback.TryPrepare(out _, out string problem), problem);

        var countIn = ClickTrack.CountInBefore(playback.PlayedBars(), 0)!;

        Assert.Equal(clicks, Keys(countIn).Count);
    }
}
