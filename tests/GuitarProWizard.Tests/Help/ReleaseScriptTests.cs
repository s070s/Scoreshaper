using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Playback;

namespace GuitarProWizard.Tests.Help;

/// <summary>What the release scripts check for themselves, read from their text: no test starts them.</summary>
public sealed class ReleaseScriptTests
{
    [Fact]
    public void TheAddonScript_RendersTheTestSetAgainWhenItsScriptsChanged()
    {
        string script = File.ReadAllText(RepositoryFile.Path("release", "make-addon.ps1"));

        int removed = script.IndexOf("Remove-Item $setMark -Force", StringComparison.Ordinal);
        int made = script.IndexOf("make-test-set.mjs\" $casesFolder", StringComparison.Ordinal);
        int rendered = script.IndexOf("'Rendering the test set failed.'", StringComparison.Ordinal);
        int marked = script.IndexOf("Set-Content $setMark $setHashes", StringComparison.Ordinal);
        Assert.True(removed >= 0 && removed < made && made < rendered && rendered < marked);
        Assert.Contains("-or -not $isSetCurrent", script, StringComparison.Ordinal);
    }

    [Fact]
    public void TheReleaseScript_AsksTheBuiltExeForItsEdition()
    {
        string script = File.ReadAllText(RepositoryFile.Path("release", "make-release.ps1"));

        Assert.Contains($"($builtNote -eq '{ProductInfo.DemoFileNote}') -ne ($edition -eq 'Demo')", script, StringComparison.Ordinal);
        Assert.Contains("[assembly: System.Reflection.AssemblyDescription(ProductInfo.DemoFileNote)]",
            File.ReadAllText(RepositoryFile.Path("src", "GuitarProWizard.App", "App.xaml.cs")), StringComparison.Ordinal);
    }
}
