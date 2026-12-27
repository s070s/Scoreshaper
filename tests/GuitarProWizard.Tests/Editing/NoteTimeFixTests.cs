using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Arpeggio after a strum, Length by halfway between two values, Split notes at compound beats, the reasons of Map to subdivision and Quantize, and swing after long tuplets.</summary>
[Collection(AlphaTabCollection.Name)]
public class NoteTimeFixTests
{
    private const string Chord = "(0.6 2.5 2.4).4 3.6 5.6 7.6 |";
    private const string OffBeatChord = "r.8 (0.6 2.5 2.4).4{d} r.2 |";

    private static List<Beat> BarBeats(Score score) => score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.ToList();

    private static List<SelectedItem> Items(params int[] beats) => [.. beats.Select(beat => new SelectedItem(Beat(0, beat), null))];

    private static List<int> Offsets(Score score, int first, int count) =>
        [.. BarBeats(score).Skip(first).Take(count).Select(beat => NotePerformances.Get(beat.Notes[0])?.OffsetTicks ?? 0)];

    private static ArpeggioCommand Arpeggio(int beat, int swing) =>
        new(Items(beat), ArpeggioPattern.Up, ArpeggioSubdivision.Eighth, [], 1, swingAmount: swing);

    [Theory]
    [InlineData(50, 0, 0)]
    [InlineData(66, 0, 153)]
    public void ArpeggioAfterAStrum_HasNoSpreadLeft_AndSwingsOnlyItsOffBeat(int swing, int first, int second)
    {
        var score = TestSongs.FromAlphaTex(Song(Chord));
        var strum = new StrumSettings(StrumDirection.Down, StrumSettings.SlowTicks, LetRingChoice.Leave, StringOrder: "4 5 6");
        Assert.True(new StrumCommand(Items(0), strum).Apply(score).Success);

        Assert.True(Arpeggio(0, swing).Apply(score).Success);

        Assert.Equal([first, second], Offsets(score, 0, 2));
    }

    [Theory]
    [InlineData(66, 0)]
    [InlineData(50, 0)]
    [InlineData(66, 10)]
    public void ArpeggioOfASwungChord_HasItsSwingOnce_AndKeepsAHumanDelay(int arpeggioSwing, int human)
    {
        var score = TestSongs.FromAlphaTex(Song(OffBeatChord));
        Assert.True(new SwingCommand(Items(1), SwingUnit.Eighth, 66).Apply(score).Success);
        foreach (var note in BarBeats(score)[1].Notes)
        {
            var now = NotePerformances.Get(note)!;
            NotePerformances.Set(note, now with { OffsetTicks = now.OffsetTicks + human });
        }

        Assert.True(Arpeggio(1, arpeggioSwing).Apply(score).Success);

        Assert.Equal([153 + human, human, 153 + human], Offsets(score, 1, 3));
        Assert.True(new SwingCommand(Items(1, 2, 3), SwingUnit.Eighth, 50).Apply(score).Success);
        Assert.Equal([human, human, human], Offsets(score, 1, 3));
    }

    private static string Lengths(Score score) =>
        string.Join(" ", BarBeats(score).Select(beat => $"{(int)beat.Duration}{new string('.', (int)beat.Dots)}"));

    [Theory]
    [InlineData(":4 0.6 r r r |", true, LengthByUnit.Ticks, 240, "4.")]
    [InlineData(":4 0.6 r r r |", true, LengthByUnit.Percent, 25, "4.")]
    [InlineData(":4 0.6 r r r |", false, LengthByUnit.Ticks, 60, "8..")]
    [InlineData(":2 0.6 r |", false, LengthByUnit.Ticks, 240, "4..")] // exact, no tie
    public void LengthBy_HalfwayBetweenTwoValues_TakesTheOneInTheAskedDirection(string bar, bool longer, LengthByUnit unit, int amount, string expected)
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . " + bar);

        Assert.True(new LengthByCommand([Beat(0, 0)], longer, unit, amount).Apply(score).Success);

        Assert.StartsWith(expected + " ", Lengths(score), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(5, "4 of 6 beats are made 1/16 longer, written as the closest note value.")]
    [InlineData(1, "No beat changes: 1/16 is too little for another note value.")]
    public void LengthByPreview_CountsTheBeatsThatReallyChange(int bars, string expected)
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex("\\title \"T\" . :2 0.6 0.6 | :4 0.6 0.6 0.6 0.6 |"), "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, bars == 1 ? 0 : 1);
        var tool = EditorTools.Registry.ForAction(EditorAction.LengthenBy)!;

        Assert.Equal(expected, tool.Preview!(screen, ToolValues.Defaults(tool.Fields)));
    }

    [Theory]
    [InlineData("\\ts 6 8", "1.6.2{d}", "4. 4.")]
    [InlineData("\\ts 9 8", "1.6.2{d} 1.6.4{d}", "4. 4. 4.")]
    [InlineData("\\ts 12 8", "1.6.1{d}", "4. 4. 4. 4.")]
    [InlineData("\\ts 4 4", "1.6.1", "4 4 4 4")]
    [InlineData("\\ts 5 8", "1.6.2 1.6.8", "8 8 8 8 8")]
    [InlineData("\\ts 2 2", "1.6.1", "2 2")]
    public void SplitAtEveryBeat_CutsAtTheBeatOfTheTimeSignature(string signature, string bar, string expected)
    {
        var score = TestSongs.FromAlphaTex($"\\title \"T\" . {signature} \\track \"A\" {bar} |");
        var all = Items([.. Enumerable.Range(0, BarBeats(score).Count)]);

        Assert.True(new SplitNotesCommand(all, SplitPlace.Beats, 0, 0).Apply(score).Success);

        Assert.Equal(expected, Lengths(score));
    }

    private const string DrumHits = "\\title \"T\" . \\track \"Drums\" \\instrument percussion :4 36 :8 36 36 r.2 |";
    private static readonly string NoDivide = SkipRules.WhatOf(SkipReason.NoEvenSplit);

    private static MapSubdivisionCommand Map(string grid, params int[] beats) => new([.. beats.Select(beat => Beat(0, beat))], grid);

    [Theory]
    [InlineData(DrumHits, 0, 1, 2)]
    [InlineData("\\title \"T\" . :4 3.6 3.6.8 -.6.8 r.2 |", 0, 2, 2)]
    public void Map_SaysThatALeftDrumHitOrTiedNoteDoesNotDivide(string song, int first, int second, int third)
    {
        var score = TestSongs.FromAlphaTex(song);

        var result = Map("1/8", first, second, third).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Contains(NoDivide, result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Map_UntiesATiedQuarterAndMapsIt()
    {
        var score = TestSongs.FromAlphaTex(Song("3.6 -.6 r.2 |"));

        Assert.True(Map("1/8", 1).Apply(score).Success);

        Assert.False(BarBeats(score)[1].Notes[0].IsTieDestination);
        Assert.Equal(Duration.Eighth, BarBeats(score)[1].Duration);
    }

    [Theory]
    [InlineData("\\title \"T\" . \\track \"A\" :8 3.6{tu 3} 3.6{tu 3} 3.6{tu 3} r.4 r.2 |")]
    [InlineData("\\title \"T\" . \\track \"Drums\" \\instrument percussion :8 36{tu 3} 36{tu 3} 36{tu 3} r.4 r.2 |")]
    public void MapAndQuantize_NameATupletAsTheReason_AlsoOnADrumTrack(string song)
    {
        string tuplet = SkipRules.WhatOf(SkipReason.Tuplet);
        var mapped = Map("1/16", 1).Apply(TestSongs.FromAlphaTex(song));
        var quantize = new QuantizeCommand(Items(1), new QuantizeSettings(QuantizeGrid.Ticks("1/8"), 100, MoveWritten: true));

        var quantized = quantize.Apply(TestSongs.FromAlphaTex(song));

        Assert.Contains(tuplet, mapped.Message, StringComparison.Ordinal);
        Assert.Contains(tuplet, quantized.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\\title \"T\" . \\track \"A\" 3.6.8{gr} 3.6.4 r r r |")]
    [InlineData("\\title \"T\" . \\track \"Drums\" \\instrument percussion :8 38{gr} :4 36 r r r |")]
    public void Map_NamesAGraceNoteAsTheReason(string song)
    {
        var result = Map("1/16", 0).Apply(TestSongs.FromAlphaTex(song));

        Assert.Contains(SkipRules.WhatOf(SkipReason.Grace), result.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Set the range")]
    [InlineData("Use the instrument's default")]
    public void PitchRangePreview_OnADrumTrack_SaysItHasNoRange(string choice)
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(DrumHits), "", SongPlace.New, [], []));

        Assert.Equal("A drum track has no pitch range.", PitchRangeTool.Preview(screen, ToolValues.Defaults(PitchRangeTool.Fields).With("rangeAction", choice)));
    }

    // A group of sixteenths on the first beats, then eighths to the end of the bar.
    private static Score AfterATuplet(int notes, int inTimeOf, int eighths)
    {
        string group = string.Join(" ", Enumerable.Repeat("0.6", notes));
        string rest = string.Join(" ", Enumerable.Repeat("0.6", eighths));
        var score = TestSongs.FromAlphaTex($"\\title \"T\" . \\track \"A\" :16 {group} :8 {rest} |");
        foreach (var beat in BarBeats(score).Take(notes))
        {
            beat.TupletNumerator = notes;
            beat.TupletDenominator = inTimeOf;
        }

        BarRules.Finish([score.Tracks[0].Staves[0].Bars[0]]);
        return score;
    }

    [Theory]
    [InlineData(7, 4, 6)]
    [InlineData(9, 8, 4)]
    [InlineData(13, 8, 4)]
    public void AfterALongTuplet_OffBeatsSwing_BeatsGetTheAccent_AndQuantizeMovesNothing(int notes, int inTimeOf, int eighths)
    {
        var after = Items([.. Enumerable.Range(notes, eighths)]);
        var swung = AfterATuplet(notes, inTimeOf, eighths);
        var accented = AfterATuplet(notes, inTimeOf, eighths);

        Assert.True(new SwingCommand(after, SwingUnit.Eighth, 66).Apply(swung).Success);
        Assert.True(new GrooveCommand(after, SwingUnit.Eighth, 50, 20, GrooveFeel.Even).Apply(accented).Success);
        var quantized = new QuantizeCommand(after, new QuantizeSettings(QuantizeGrid.Ticks("1/8"), 100)).Apply(AfterATuplet(notes, inTimeOf, eighths));

        Assert.Equal([.. Enumerable.Range(0, eighths).Select(index => index % 2 == 0 ? 0 : 153)], Offsets(swung, notes, eighths));
        Assert.Equal([.. Enumerable.Range(0, eighths).Select(index => index % 2 == 0)],
            BarBeats(accented).Skip(notes).Select(beat => NotePerformances.Get(beat.Notes[0])?.Velocity is not null));
        Assert.Equal("No selected note moves with these settings.", quantized.Message);
    }
}
