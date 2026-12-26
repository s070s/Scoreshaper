using GuitarProWizard.Core.Editing;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Bars with uneven tuplets are full bars (R4-E07-002), and Fix all fixes what it can (R1-C06-007).</summary>
public class TupletBarEditTests
{
    private const string SevenEighths = "0.6.8 {tu 7} 0.6.8 {tu 7} 0.6.8 {tu 7} 0.6.8 {tu 7} 0.6.8 {tu 7} 0.6.8 {tu 7} 0.6.8 {tu 7}";
    private const string SixSixteenths = "0.6.16 {tu 7} 0.6.16 {tu 7} 0.6.16 {tu 7} 0.6.16 {tu 7} 0.6.16 {tu 7} 0.6.16 {tu 7}";

    private static EditorScreen Open(string song) => new(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));

    [Fact]
    public void LongerNoteInASeptupletBar_PushesTheMusicOn()
    {
        string song = Song(SevenEighths + " 2.6.4 3.6.4 | 5.6.4 5.6.4 5.6.4 5.6.4 |");
        var score = TestSongs.FromAlphaTex(song);

        var result = new SetLengthCommand([Beat(0, 7)], AlphaTab.Model.Duration.Half).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Empty(BarRules.FindLengthProblems(score));
        var secondBar = score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats;
        Assert.Equal((3, 0.0), ((int)secondBar[0].Notes[0].Fret, secondBar[0].DisplayStart));
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(song), new SetLengthCommand([Beat(0, 7)], AlphaTab.Model.Duration.Half));
    }

    [Theory]
    [InlineData(7, 8, 2)]
    [InlineData(9, 16, 2)]
    [InlineData(11, 16, 2)]
    public void CompleteUnevenTuplet_IsNoLengthProblem(int notes, int length, int quarters)
    {
        // Each group takes 2 quarters as eighths of 7, 2 as sixteenths of 9 and 11; the rest of the bar is plain quarters.
        string group = string.Join(" ", Enumerable.Repeat($"0.6.{length} {{tu {notes}}}", notes));
        string plain = string.Join(" ", Enumerable.Repeat("0.6.4", quarters));
        var score = TestSongs.FromAlphaTex(Song($"{group} {plain} |"));

        Assert.Empty(BarRules.FindLengthProblems(score));
    }

    [Fact]
    public void FixAll_SkipsABarItCannotFill_FixesTheOthers_AndSaysWhy()
    {
        var screen = Open(Song("0.6 2.6 3.6 5.6 | 0.6 2.6 3.6 " + SixSixteenths + " 0.6.32 | 0.6.4 2.6.4 |"));
        var window = new SongCheckWindowState(screen, onlyBarLengths: true);

        var result = window.FixAll();

        Assert.True(result.Success, result.Message);
        var row = Assert.Single(window.Rows);
        Assert.Equal(2, row.Bar);
        Assert.Contains("no rest is as short as what is missing", row.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void FixAll_FixesAShortVoice_WhenAnotherVoiceOfTheBarIsTooLong()
    {
        var screen = Open(Song("0.6 2.6 3.6 5.6 | 0.6 2.6 | \\voice r.1 | 5.5.1 5.5.4 |"));

        var result = new SongCheckWindowState(screen, onlyBarLengths: true).FixAll();

        Assert.True(result.Success, result.Message);
        var left = Assert.Single(SongCheck.BarLengths(screen.Score));
        Assert.Equal(1, left.VoiceIndex);
    }
}
