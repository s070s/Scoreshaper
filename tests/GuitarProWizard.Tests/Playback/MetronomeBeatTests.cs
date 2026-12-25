using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Playback;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Playback;

/// <summary>SS-QB-C09-B04: the metronome, the count-in and the beat dot stay on the song's beats, also in a pickup and where the tempo changes.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class MetronomeBeatTests
{
    private const int High = ClickTrack.FirstBeatKey;
    private const int Low = ClickTrack.BeatKey;
    private const string FullBar = ":4 1.6 1.6 1.6 1.6 |";
    private const string SevenEight = ":8 1.6 1.6 1.6 1.6 1.6 1.6 1.6 |";

    private static EditorPlayback Prepared(Score score)
    {
        var playback = new EditorPlayback(score);
        Assert.True(playback.TryPrepare(out _, out string problem), problem);
        return playback;
    }

    private static EditorPlayback Prepared(string bars) => Prepared(TestSongs.FromAlphaTex(bars));

    private static List<(int Milliseconds, int Key)> Onsets(IEnumerable<SoundEvent> clicks) =>
        [.. clicks.Where(click => click.Chunk == ClickTrack.ClickChunk && click.IsNoteOn).Select(click => ((int)Math.Round(click.Milliseconds), (int)click.Data1))];

    private static (double Length, List<(int Milliseconds, int Key)> Clicks) CountIn(EditorPlayback playback, double start, int countInBars = ClickSounds.OneBar)
    {
        var countIn = ClickTrack.CountInBefore(playback.PlayedBars(), start, countInBars: countInBars)!;
        return (Math.Round(countIn.LengthMilliseconds), Onsets(countIn.Clicks));
    }

    private static void AddTempo(Score score, int bar, double place, double tempo) =>
        score.MasterBars[bar].TempoAutomations.Add(new Automation { Type = AutomationType.Tempo, Value = tempo, RatioPosition = place, IsVisible = true });

    [Fact]
    public void APickupOfOneEighth_HasNoClick_AndTheCountInEndsHalfABeatBeforeIt()
    {
        var playback = Prepared("\\tempo 120 . \\ac :8 1.6 | " + FullBar);

        Assert.Equal([(250, High), (750, Low), (1250, Low), (1750, Low)], Onsets(playback.WithClicks().Events));
        var fromStart = CountIn(playback, 0);
        Assert.Equal(2000, fromStart.Length);
        Assert.Equal([(250, High), (750, Low), (1250, Low), (1750, Low)], fromStart.Clicks);
        // From bar 2 (250 ms) the same beats of the song are counted.
        Assert.Equal([(0, High), (500, Low), (1000, Low), (1500, Low)], CountIn(playback, 250).Clicks);
        Assert.Equal(ClickBeat.None, ClickTrack.BeatAt(playback.PlayedBars(), 0));
        Assert.Equal(ClickBeat.FirstBeat, ClickTrack.BeatAt(playback.PlayedBars(), 250));
    }

    [Theory]
    [InlineData("\\ac :8 1.6 1.6 1.6 | ", 250, 750)]
    [InlineData("\\ac :4 1.6 | ", 0, 500)]
    public void APickup_ClicksTheLastBeatsOfItsBar_AndTheHighClickIsOnBeatOne(string pickup, int pickupClick, int beatOne)
    {
        var playback = Prepared("\\tempo 120 . " + pickup + FullBar);

        var onsets = Onsets(playback.WithClicks().Events);

        Assert.Equal([(pickupClick, Low), (beatOne, High), (beatOne + 500, Low)], onsets.Take(3));
        Assert.Equal(ClickBeat.Beat, ClickTrack.BeatAt(playback.PlayedBars(), pickupClick));
    }

    [Theory]
    [InlineData(0, new[] { 0, 1000, 1500, 2000 })]
    [InlineData(2, new[] { 0, 500, 1000, 2000 })]
    public void AFermata_HoldsTheMetronomesBeat_ButNotTheCountIn(int heldBeat, int[] expected)
    {
        var score = TestSongs.FromAlphaTex("\\tempo 120 . " + FullBar);
        var held = new SelectedItem(new BeatPosition(0, 0, 0, 0, heldBeat), null);
        Assert.True(new FermataCommand([held], FermataType.Medium).Apply(score).Success);

        var playback = Prepared(score);

        Assert.Equal(expected, Onsets(playback.WithClicks().Events).Select(onset => onset.Milliseconds));
        var countIn = CountIn(playback, 0);
        Assert.Equal(2000, countIn.Length);
        Assert.Equal([0, 500, 1000, 1500], countIn.Clicks.Select(onset => onset.Milliseconds));
    }

    [Theory]
    [InlineData(120, 60, new[] { 0, 500, 1000, 2000 })]
    [InlineData(60, 120, new[] { 0, 1000, 2000, 2500 })]
    public void ATempoChangeOnBeatThree_MovesTheLaterClicks(int first, int second, int[] expected)
    {
        var score = TestSongs.FromAlphaTex($"\\tempo {first} . " + FullBar);
        AddTempo(score, 0, 0.5, second);

        Assert.Equal(expected, Onsets(Prepared(score).WithClicks().Events).Select(onset => onset.Milliseconds));
    }

    [Theory]
    [InlineData(60, 180, 4000, 333)]
    [InlineData(180, 60, 1333, 1000)]
    public void ACountInAtABarWithANewTempo_ClicksTheNewBeat(int before, int after, int start, int beat)
    {
        var playback = Prepared($"\\tempo {before} . " + FullBar + $" \\tempo {after} " + FullBar);

        var countIn = CountIn(playback, playback.PlayedBars()[1].StartMilliseconds);

        Assert.Equal(start, Math.Round(playback.PlayedBars()[1].StartMilliseconds));
        Assert.Equal([High, Low, Low, Low], countIn.Clicks.Select(onset => onset.Key));
        Assert.All(Enumerable.Range(0, 4), index => Assert.InRange(countIn.Clicks[index].Milliseconds, (index * beat) - 2, (index * beat) + 2));
    }

    [Theory]
    [InlineData(ClickSounds.OneBar)]
    [InlineData(ClickSounds.TwoBars)]
    public void ACountInAtABarWithANewSignature_CountsThatSignature(int countInBars)
    {
        var sevenEight = Prepared("\\tempo 120 . " + FullBar + " \\ts 7 8 " + SevenEight);
        var fourFour = Prepared("\\tempo 120 . \\ts 3 4 :4 1.6 1.6 1.6 | \\ts 4 4 " + FullBar);

        var seven = CountIn(sevenEight, 2000, countInBars);
        var four = CountIn(fourFour, 1500, countInBars);

        Assert.Equal(7 * countInBars, seven.Clicks.Count);
        Assert.Equal(1750 * countInBars, seven.Length);
        Assert.Equal(Enumerable.Range(0, 7 * countInBars).Select(index => (index * 250, index % 7 == 0 ? High : Low)), seven.Clicks);
        Assert.Equal(Enumerable.Range(0, 4 * countInBars).Select(index => (index * 500, index % 4 == 0 ? High : Low)), four.Clicks);
    }

    [Fact]
    public void ACountInFromInsideTheFirstChangedBar_KeepsThatBarsBeats_AndCarriesItsBeatBack()
    {
        var playback = Prepared("\\tempo 60 . " + FullBar + " \\tempo 120 " + FullBar);

        var countIn = CountIn(playback, 5000);

        Assert.Equal([(0, Low), (500, Low), (1000, High), (1500, Low)], countIn.Clicks);
    }
}
