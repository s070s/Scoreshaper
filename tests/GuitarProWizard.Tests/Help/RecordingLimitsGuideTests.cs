using GuitarProWizard.Tests.Playback;

namespace GuitarProWizard.Tests.Help;

/// <summary>What the guide says the song of a recording cannot hold.</summary>
public sealed class RecordingLimitsGuideTests
{
    [Fact]
    public void Guide_SaysThatFastRunsAreLeftOut()
    {
        string guide = File.ReadAllText(RepositoryFile.Path("docs", "manual", "guide.md")).ReplaceLineEndings("\n");
        int chapter = guide.IndexOf("### What it cannot do", StringComparison.Ordinal);
        int next = guide.IndexOf("\n## ", chapter, StringComparison.Ordinal);

        Assert.Contains("**Fast runs:** notes shorter than about 0.06 seconds (32nds from about tempo 130) are left out", guide[chapter..next], StringComparison.Ordinal);
    }
}
