using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Tracks;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Splitting;

/// <summary>The note about a moved cut names no length: repeats are taken out after it is written.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class MovedCutNoteTests
{
    [Fact]
    public void ARepeatKeptWholeInAPartThatLosesBars_IsSaidWithoutALength()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :1 0.6 | 1.6 | \\ro :1 4.6 | 5.6 | 6.6 | \\rc 2 7.6 | 0.6 | 1.6 |");
        var settings = BuiltInPresets.Create("Every 4 bars");
        settings.Split.KeepRepeatBlocksWhole = true;
        settings.Duplicates.Mode = DuplicateRemovalMode.Both;
        var pool = new BarPool(ScoreSource.SnapshotOf(score), score);

        var job = SongPlanner.Plan(score, pool, new TrackGroup("", [0]), settings);

        Assert.Contains("Bars 3-6 were kept together (between repeat signs), so the cut was moved.", job.Warnings);
    }
}
