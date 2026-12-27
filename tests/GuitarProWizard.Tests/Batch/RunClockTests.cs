using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Batch;

/// <summary>The time in which a run waits for an answer is no working time.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class RunClockTests
{
    [Fact]
    public void TwoQuestions_AreBothLeftOut_AndTwoHoldsAtOnceCountOnce()
    {
        var now = TimeSpan.Zero;
        var clock = new RunClock(() => now);
        now = TimeSpan.FromMinutes(5);
        using (clock.Hold())
        {
            using (clock.Hold())
            {
                now = TimeSpan.FromMinutes(65);
            }

            Assert.Equal(TimeSpan.FromMinutes(5), clock.Elapsed);
        }

        using (clock.Hold())
        {
            now = TimeSpan.FromMinutes(95);
        }

        now = TimeSpan.FromMinutes(96);
        Assert.Equal(TimeSpan.FromMinutes(6), clock.Elapsed);
    }

    [Fact]
    public async Task AQuestionAnsweredAfterAnHour_ChangesNoTimeOfTheRun()
    {
        using var temp = new TempFolder("runclock");
        string input = Path.Combine(temp.Path, "in");
        Directory.CreateDirectory(input);
        File.WriteAllBytes(Path.Combine(input, "song.gp"), TestSongs.ToGuitarProBytes(TestSongs.FromBarFrets(0, 2, 3, 5, 7, 8, 10, 12)));
        var settings = BuiltInPresets.Create("Every 4 bars");
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = Path.Combine(temp.Path, "out");
        var now = TimeSpan.Zero;
        var guard = new RunSizeGuard(1, _ => { now += TimeSpan.FromHours(1); return true; }, () => { });

        BatchResult result;
        using (guard.Use())
        {
            result = await new BatchProcessor(clockOverride: () => now).RunAsync(settings, false, null, CancellationToken.None);
        }

        Assert.Equal(TimeSpan.FromHours(1), now);
        Assert.Equal(TimeSpan.Zero, result.Elapsed);
        var song = result.Files.Single();
        Assert.Equal(TimeSpan.Zero, song.TimeTaken);
        Assert.All(song.Parts, part => Assert.Equal(TimeSpan.Zero, part.TimeTaken));
    }
}
