using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Loading;

/// <summary>A double line of an opened song leaves the repeat end and the final line to be drawn, and is still kept and still found.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class DoubleBarLoadTests
{
    private static TestBeat[] Bar() => [.. Enumerable.Range(0, 4).Select(_ => new TestBeat { Notes = [new TestNote(3, 5)] })];

    private static BarLineStyle LineOf(Score score, int bar) => score.Tracks[0].Staves[0].Bars[bar].GetActualBarLineRight();

    private static byte[] OldSong()
    {
        var builder = new OldSongBuilder
        {
            Signs = new Dictionary<int, TestBarSigns>
            {
                [0] = new TestBarSigns(IsRepeatEnd: true) { IsDoubleBar = true },
                [1] = new TestBarSigns { IsDoubleBar = true },
                [2] = new TestBarSigns { IsDoubleBar = true },
            },
        };
        return builder.Build([Bar()], [Bar()], [Bar()]);
    }

    private static byte[] NewSong() =>
        GuitarProWriter.ToBytes(TestSongs.FromAlphaTex(". \\rc 2 \\db :1 0.6 | \\db 1.6 | 2.6 | \\db \\ft 3.6 | 4.6 |"));

    [Fact]
    public void AnOldSong_DrawsTheRepeatEndAndTheFinalLine_AndKeepsThePlainDoubleLine()
    {
        var score = ScoreReader.Load(OldSong());

        Assert.Equal(BarLineStyle.LightHeavy, LineOf(score, 0));
        Assert.Equal(BarLineStyle.LightLight, LineOf(score, 1));
        Assert.Equal(BarLineStyle.LightHeavy, LineOf(score, 2));
        Assert.All(score.MasterBars, masterBar => Assert.True(SetBarlineCommand.IsDouble(masterBar)));
    }

    [Fact]
    public void AGuitarProSong_DrawsTheRepeatEnd_AndKeepsItsDoubleLinesThroughASave()
    {
        var score = ScoreReader.Load(NewSong());
        var saved = ScoreReader.Load(GuitarProWriter.ToBytes(score));

        foreach (var song in new[] { score, saved })
        {
            Assert.Equal(BarLineStyle.LightHeavy, LineOf(song, 0));
            Assert.Equal(BarLineStyle.LightLight, LineOf(song, 1));
            Assert.True(SetBarlineCommand.IsDouble(song.MasterBars[0]));
            Assert.False(SetBarlineCommand.IsDouble(song.MasterBars[2]));
        }

        // In free time the line stays as the reader gave it.
        Assert.Equal(BarLineStyle.LightLight, score.Tracks[0].Staves[0].Bars[3].BarLineRight);
    }

    [Fact]
    public void TheBarInformation_SeesTheLineBeforeABar()
    {
        var score = ScoreReader.Load(NewSong());

        var bars = BarInfoReader.Read(score);

        Assert.True(bars[1].IsDoubleBar);
        Assert.True(bars[2].IsDoubleBar);
        Assert.False(bars[3].IsDoubleBar);
    }

    [Fact]
    public void ACutBar_GivesTheDoubleLineToItsLastPiece()
    {
        var score = TestSongs.FromAlphaTex(". \\db :4 0.6 2.6 3.6 5.6 | 7.6 7.6 7.6 7.6 |");

        BeatChunker.Cut(score, 2, [0]);

        Assert.Equal([false, true, false, false], score.MasterBars.Select(SetBarlineCommand.IsDouble).ToList());
    }
}
