using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Loading;

/// <summary>The numbers of repeat endings of .gp3 and .gp4 songs, which store only the highest number of an ending.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class OldEndingTests
{
    [Theory]
    [InlineData(300)]
    [InlineData(406)]
    public void TheSecondEndingOfALaterRepeatWithoutAStartSign_KeepsItsNumber(int version)
    {
        var song = new OldSongBuilder
        {
            Version = version,
            Signs = new()
            {
                [0] = new TestBarSigns(IsRepeatStart: true),
                [1] = new TestBarSigns(IsRepeatEnd: true, Ending: 1),
                [2] = new TestBarSigns(Ending: 2),
                [3] = new TestBarSigns(IsRepeatEnd: true, Ending: 1),
                [4] = new TestBarSigns(Ending: 2),
            },
        };
        TestBeat[][] bar = [[new TestBeat()]];

        var score = ScoreReader.Load(song.Build(bar, bar, bar, bar, bar));

        Assert.Equal([0, 1, 2, 1, 2], score.MasterBars.Select(master => (int)master.AlternateEndings));
    }
}
