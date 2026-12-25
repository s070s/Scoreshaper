using AlphaTab.Model;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Validation;

namespace GuitarProWizard.Tests.Building;

/// <summary>A D.C., D.S. or To Coda stays in a part only when the part holds the places it needs, as they are in the song.</summary>
public class PartJumpTests
{
    private const string DaCapoLeftOut = "D.C. al Fine at bar 16 left out: its place is not in this part.";

    private static BuildResult Build(int barCount, IReadOnlyList<(int Bar, Direction Sign)> signs, IReadOnlyList<int> bars)
    {
        var song = TestSongs.FromBarFrets([.. Enumerable.Range(0, barCount).Select(bar => bar % 12)]);
        foreach (var (bar, sign) in signs)
        {
            song.MasterBars[bar].AddDirection(sign);
        }

        var pool = new BarPool(new ScoreSource(TestSongs.ToGuitarProBytes(song)));
        return ScoreBuilder.Build(pool, bars, [0], new KeepSettings());
    }

    /// <summary>"bar:sign" for every sign left in the part.</summary>
    private static List<string> Signs(Score score) =>
        [.. score.MasterBars.SelectMany(bar => JumpCheck.Instructions.Concat(JumpCheck.Targets)
            .Where(sign => bar.Directions?.Has(sign) == true)
            .Select(sign => $"{bar.Index + 1}:{sign}"))];

    private static int PlayedBarCount(Score score)
    {
        MidiWriter.ToBytes(score, out var played);
        return played.Count;
    }

    private static readonly (int, Direction)[] DaCapoAlFine = [(7, Direction.TargetFine), (15, Direction.JumpDaCapoAlFine)];

    private static readonly (int, Direction)[] DalSegnoAlCoda =
    [
        (2, Direction.TargetSegno), (4, Direction.JumpDaCoda), (7, Direction.JumpDalSegnoAlCoda), (8, Direction.TargetCoda),
    ];

    [Fact]
    public void TheSecondHalf_LosesItsDaCapoAndSaysSo()
    {
        var built = Build(16, DaCapoAlFine, [.. Enumerable.Range(8, 8)]);

        Assert.Empty(Signs(built.Score));
        Assert.Equal(DaCapoLeftOut, Assert.Single(built.Warnings));
        Assert.True(InformationNote.Is(built.Warnings[0]));
        Assert.Equal(8, PlayedBarCount(built.Score));
    }

    [Fact]
    public void TheFirstHalf_LosesTheFineThatNoJumpNeeds_AndSaysNothing()
    {
        var built = Build(16, DaCapoAlFine, [.. Enumerable.Range(0, 8)]);

        Assert.Empty(Signs(built.Score));
        Assert.Empty(built.Warnings);
    }

    [Theory]
    [InlineData(17, 16)]
    [InlineData(16, 16)]
    public void APartWithTheWholeJump_AndTheWholeSong_KeepIt(int songBars, int partBars)
    {
        var built = Build(songBars, DaCapoAlFine, [.. Enumerable.Range(0, partBars)]);

        Assert.Equal(["8:TargetFine", "16:JumpDaCapoAlFine"], Signs(built.Score));
        Assert.Empty(built.Warnings);
    }

    [Fact]
    public void ADalSegnoWithoutItsSegno_GoesWithItsToCodaAndCoda()
    {
        var built = Build(10, DalSegnoAlCoda, [.. Enumerable.Range(4, 6)]);

        Assert.Empty(Signs(built.Score));
        Assert.Equal("D.S. al Coda at bar 8 left out: its place is not in this part.", Assert.Single(built.Warnings));
    }

    [Fact]
    public void ADalSegnoWithAllItsPlaces_Stays()
    {
        var built = Build(10, DalSegnoAlCoda, [.. Enumerable.Range(2, 8)]);

        Assert.Equal(["1:TargetSegno", "3:JumpDaCoda", "6:JumpDalSegnoAlCoda", "7:TargetCoda"], Signs(built.Score));
        Assert.Empty(built.Warnings);
    }

    [Fact]
    public void ADalSegnoWithBarsMissingOnTheWayBack_IsLeftOut()
    {
        var built = Build(10, DalSegnoAlCoda, [2, 3, 4, 6, 7, 8]);

        Assert.Empty(Signs(built.Score));
        Assert.Single(built.Warnings);
    }
}
