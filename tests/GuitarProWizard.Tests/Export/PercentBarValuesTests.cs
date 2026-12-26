using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Export;

/// <summary>SS-QB5-C04-B01: exact values and hairpins are heard in the bars that play a bar again by the percent sign.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class PercentBarValuesTests
{
    private const long Bar = 3840;
    private const string FourNotes = ":4 3.6 5.6 7.6 8.6 ";

    private static Score Valued(string tex, int[] marks)
    {
        var score = PercentBarSongs.Marked(TestSongs.FromAlphaTex("\\tempo 120 . " + tex), marks);
        var written = score.Tracks[0].Staves[0].Bars.Where(bar => !marks.Contains((int)bar.Index));
        foreach (var note in written.SelectMany(bar => bar.Voices[0].Beats).SelectMany(beat => beat.Notes))
        {
            NotePerformances.Set(note, new NotePerformance(Velocity: 30, OffsetTicks: 60, LengthTicks: 300));
        }

        return score;
    }

    /// <summary>The notes of each played bar as (place in the bar, length, loudness).</summary>
    private static List<List<(long Place, long Length, int Velocity)>> PlayedBars(Score score) =>
        [.. MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetNotes().OrderBy(note => note.Time)
            .GroupBy(note => note.Time / Bar)
            .Select(bar => bar.Select(note => (note.Time % Bar, note.Length, (int)note.Velocity)).ToList())];

    private static void AssertEveryBarIsValued(List<List<(long Place, long Length, int Velocity)>> bars, int playedBars)
    {
        Assert.Equal(playedBars, bars.Count);
        Assert.All(bars, bar => Assert.Equal([(60L, 300L, 30), (1020L, 300L, 30), (1980L, 300L, 30), (2940L, 300L, 30)], bar));
    }

    [Theory]
    [InlineData(FourNotes + "| r |", 2)]
    [InlineData("\\ro " + FourNotes + "| \\rc 2 r |", 4)]
    public void TheMarkedBar_HasTheExactValuesOfTheBarItPlays(string tex, int playedBars)
    {
        AssertEveryBarIsValued(PlayedBars(Valued(tex, [1])), playedBars);
    }

    [Fact]
    public void TheTwoBarSign_GivesBothBarsTheirValues()
    {
        var score = Valued(FourNotes + "|" + FourNotes + "| r | r |", [2, 3]);

        AssertEveryBarIsValued(PlayedBars(score), 4);
    }

    [Theory]
    [InlineData(FourNotes + "| r |", 2)]
    [InlineData("\\ro " + FourNotes + "| \\rc 2 r |", 4)]
    public void ACrescendo_SwellsInTheMarkedBarToo(string tex, int playedBars)
    {
        var score = PercentBarSongs.Marked(TestSongs.FromAlphaTex("\\tempo 120 . " + tex), [1]);
        var items = Enumerable.Range(0, 4).Select(beat => new SelectedItem(new BeatPosition(0, 0, 0, 0, beat), null)).ToList();
        Assert.True(new HairpinCommand(items, CrescendoType.Crescendo).Apply(score).Success);

        var bars = PlayedBars(score);

        Assert.Equal(playedBars, bars.Count);
        Assert.True(bars[0][3].Velocity > bars[0][0].Velocity);
        Assert.All(bars, bar => Assert.Equal(bars[0], bar));
    }
}
