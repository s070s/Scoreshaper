using GuitarProWizard.Tests.Playback;

namespace GuitarProWizard.Tests;

/// <summary>The Editor changes song files, so no agreed text may say that they are never changed.</summary>
public sealed class LicenceTextTests
{
    [Theory]
    [InlineData("EULA.txt")]
    [InlineData("QUICK-START.txt")]
    public void TheAgreementAndTheQuickStart_NameTheEditor_AndPromiseNoUnchangedFiles(string file)
    {
        string text = File.ReadAllText(RepositoryFile.Path("release", file)).ReplaceLineEndings(" ");

        Assert.DoesNotContain("never changes them", text);
        Assert.DoesNotContain("never changed", text);
        Assert.Contains("Save in the Editor", text);
    }
}
