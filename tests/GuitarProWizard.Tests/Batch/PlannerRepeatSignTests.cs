using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Tracks;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Batch;

[Collection(AlphaTabCollection.Name)]
public sealed class PlannerRepeatSignTests
{
    [Fact]
    public void ByRepeats_WithRepeatsLeftOut_BridgeAndSoloStayApart()
    {
        // Intro, a repeated block, a bridge, the same block again, a solo: 4 bars each.
        const string Block = "\\ro :1 4.6 | 5.6 | 6.6 | \\rc 2 7.6 | ";
        var score = TestSongs.FromAlphaTex(
            "\\title \"T\" . :1 0.6 | 1.6 | 2.6 | 3.6 | " + Block + "8.6 | 9.6 | 10.6 | 11.6 | " + Block + "12.6 | 13.6 | 14.6 | 15.6 |");
        var settings = new WizardSettings();
        settings.Split.Method = SplitMethod.ByRepeats;
        settings.Duplicates.Mode = DuplicateRemovalMode.Both;
        var pool = new BarPool(ScoreSource.SnapshotOf(score), score);

        var job = SongPlanner.Plan(score, pool, new TrackGroup("", [0]), settings);

        Assert.Equal(["0 1 2 3", "4 5 6 7", "8 9 10 11", "16 17 18 19"], job.Parts.Select(part => string.Join(" ", part.Bars)));
    }
}
