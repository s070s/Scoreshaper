using GuitarProWizard.AudioAddon;
using GuitarProWizard.Core.Audio;

namespace GuitarProWizard.Tests.Audio;

/// <summary>The steps of a recording are timed with a clock that leaves out the sleep of the PC.</summary>
public class StepClockTests
{
    private sealed class Collected(List<AudioStep> steps) : IProgress<AudioStep>
    {
        public void Report(AudioStep value) => steps.Add(value);
    }

    [Fact]
    public void TheStepTimesAndTheTimeLeft_ComeFromTheHandedClock()
    {
        var now = TimeSpan.Zero;
        var steps = new List<AudioStep>();
        double[] expected = [10, 10, 10];
        var runner = new AudioAddonJob.StepRunner(new Collected(steps), expected, 0, true, CancellationToken.None, () => now);

        runner.Run("one", () => now += TimeSpan.FromSeconds(10), _ => "");
        runner.Run("two", () => now += TimeSpan.FromSeconds(10), _ => "");

        var finished = steps.Where(step => step.Done).ToList();
        Assert.Equal([10.0, 10.0], finished.Select(step => step.Elapsed.TotalSeconds).ToArray());
        Assert.Equal(TimeSpan.FromSeconds(10), finished[^1].TimeLeft);
    }

    [Fact]
    public void TheAddonJob_UsesNoStopwatch()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder != null && !File.Exists(Path.Combine(folder.FullName, "src", "GuitarProWizard.AudioAddon", "AudioAddonJob.cs")))
        {
            folder = folder.Parent;
        }

        Assert.NotNull(folder);
        string source = File.ReadAllText(Path.Combine(folder.FullName, "src", "GuitarProWizard.AudioAddon", "AudioAddonJob.cs"));
        Assert.DoesNotContain("Stopwatch", source, StringComparison.Ordinal);
    }
}
