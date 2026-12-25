using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;

namespace GuitarProWizard.Tests.Editing;

/// <summary>R4-E08-002: a pickup bar is the end of a measure, so swing, groove and quantize count its beats from the end.</summary>
public class PickupTimingTests
{
    private const string FullBar = " :8 0.6 2.6 3.6 5.6 0.6 2.6 3.6 5.6 |";
    private const string ThreeEighths = "\\title \"T\" . \\ac :8 0.6 2.6 3.6 |" + FullBar;
    private const string OneEighth = "\\title \"T\" . \\ac :8 0.6 |" + FullBar;
    private const string TwoEighths = "\\title \"T\" . \\ac :8 0.6 2.6 |" + FullBar;
    private const string ThreeSixteenths = "\\title \"T\" . \\ac :16 0.6 2.6 3.6 |" + FullBar;

    private static SelectedItem[] Beats(int bar, int count) => [.. Enumerable.Range(0, count).Select(beat => new SelectedItem(new BeatPosition(0, 0, bar, 0, beat), null))];

    private static List<Note> PickupNotes(Score score) => [.. score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.SelectMany(beat => beat.Notes)];

    private static int[] Offsets(Score score) => [.. PickupNotes(score).Select(note => NotePerformances.Get(note)?.OffsetTicks ?? 0)];

    [Fact]
    public void Swing_APickupOfThreeEighths_DelaysTheFirstAndTheThirdNote()
    {
        var score = TestSongs.FromAlphaTex(ThreeEighths);

        Assert.True(new SwingCommand(Beats(0, 3), SwingUnit.Eighth, 66).Apply(score).Success);

        Assert.Equal([153, 0, 153], Offsets(score));
    }

    [Fact]
    public void Groove_APickupOfOneEighth_IsSwungAndGetsNoAccent()
    {
        var score = TestSongs.FromAlphaTex(OneEighth);

        Assert.True(new GrooveCommand(Beats(0, 1), SwingUnit.Eighth, 66, 10, GrooveFeel.Even).Apply(score).Success);

        Assert.Equal([153], Offsets(score));
        Assert.Null(NotePerformances.Get(PickupNotes(score)[0])!.Velocity);
    }

    [Theory]
    [InlineData(ThreeEighths, "1/4", new[] { 480, 0, 480 })]
    [InlineData(ThreeSixteenths, "1/8", new[] { 240, 0, 240 })]
    public void Quantize_KeepsTheNoteThatStandsOnTheRealGrid(string song, string grid, int[] offsets)
    {
        var score = TestSongs.FromAlphaTex(song);

        Assert.True(new QuantizeCommand(Beats(0, 3), new QuantizeSettings(QuantizeGrid.Ticks(grid), 100)).Apply(score).Success);

        Assert.Equal(offsets, Offsets(score));
    }

    [Fact]
    public void Quantize_NeverMovesTheFirstNoteBeforeTheSongStarts()
    {
        var score = TestSongs.FromAlphaTex(ThreeSixteenths);

        new QuantizeCommand(Beats(0, 3), new QuantizeSettings(QuantizeGrid.Ticks("1/4"), 100)).Apply(score);

        Assert.Equal(0, Offsets(score)[0]);
    }

    [Theory]
    [InlineData(ThreeEighths, 3, TripletFeel.NoTripletFeel)]
    [InlineData(TwoEighths, 2, TripletFeel.Triplet8th)]
    public void GuitarProSave_GivesAPickupBarTheSwingSignOnlyWhenItsPairsStartOnItsFirstNote(string song, int notes, TripletFeel expected)
    {
        using var folder = new TempFolder("pickupswing");
        var score = TestSongs.FromAlphaTex(song);
        Assert.True(new SwingCommand([.. Beats(0, notes), .. Beats(1, 8)], SwingUnit.Eighth, 66).Apply(score).Success);
        string path = Path.Combine(folder.Path, "swing.gp");

        string problem = new SongSaver(file => { File.Delete(file); return ""; }, _ => true, null, false).Save(score, path, null, out _);

        Assert.Equal("", problem);
        var reopened = ScoreReader.LoadFile(path);
        Assert.Equal((expected, TripletFeel.Triplet8th), (reopened.MasterBars[0].TripletFeel, reopened.MasterBars[1].TripletFeel));
        Assert.Equal(480, reopened.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[1].PlaybackStart);
    }
}
