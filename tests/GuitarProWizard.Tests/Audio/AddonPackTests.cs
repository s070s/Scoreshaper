using System.Text.RegularExpressions;
using GuitarProWizard.Core.Audio;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Playback;

namespace GuitarProWizard.Tests.Audio;

/// <summary>What release/make-addon.ps1 promises about the zip: the size text has one source, the size budget is 40 MB (warning) and 150 MB (failure), and the zip is deterministic.</summary>
public sealed class AddonPackTests
{
    private static string Script() => File.ReadAllText(RepositoryFile.Path("release", "make-addon.ps1"));

    [Fact]
    public void TheSizeText_IsRoundedTo5MB_AndTheMissingScreenUsesIt()
    {
        Match size = Regex.Match(AudioAddonScreen.AddonSizeText, @"^about (\d+) MB$");

        Assert.True(size.Success);
        Assert.Equal(0, int.Parse(size.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) % 5);
        Assert.Contains(AudioAddonScreen.AddonSizeText, AudioAddonScreen.MissingText, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("release", "itch-install.txt")]
    [InlineData("release", "itch-description.html")]
    [InlineData("release", "STORE-LISTING.md")]
    [InlineData("docs", "manual", "guide.md")]
    public void TheStoreTextsAndTheGuide_NameTheSameSize(params string[] file)
    {
        string text = File.ReadAllText(RepositoryFile.Path(file));

        Assert.Contains(AudioAddonScreen.AddonSizeText, text, StringComparison.Ordinal);
        Assert.DoesNotContain("under 10 MB", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("itch-description.html")]
    [InlineData("STORE-LISTING.md")]
    [InlineData("QUICK-START-Demo.txt")]
    public void TheStoreTexts_NameTheNumberOfPresetsThereAre(string file)
    {
        string text = File.ReadAllText(RepositoryFile.Path("release", file));

        var numbers = Regex.Matches(text, @"\b(\d+) (?:ready-made )?(?:presets|ready-made jobs)\b").Select(match => match.Groups[1].Value).ToList();

        Assert.NotEmpty(numbers);
        Assert.All(numbers, number => Assert.Equal($"{BuiltInPresets.Names.Count}", number));
    }

    [Theory]
    [InlineData("release", "itch-install.txt")]
    [InlineData("docs", "manual", "guide.md")]
    public void TheInstallSteps_NameTheVisualCppRuntime(params string[] file)
    {
        string text = File.ReadAllText(RepositoryFile.Path(file));

        Assert.Contains("If the Audio area asks for the Microsoft Visual C++ 2015-2022 Redistributable (x64), install it from Microsoft (free), then press Check again", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("QUICK-START.txt")]
    [InlineData("QUICK-START-Demo.txt")]
    [InlineData("itch-description.html")]
    public void NothingElseToInstall_IsSaidOfScoreShaperItselfOnly(string file)
    {
        string text = File.ReadAllText(RepositoryFile.Path("release", file));

        Assert.Contains("Nothing else to install for ScoreShaper itself", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("itch-description.html")]
    [InlineData("STORE-LISTING.md")]
    public void TheStoreTexts_DoNotPromiseThatEveryMarkIsKept(string file)
    {
        string text = File.ReadAllText(RepositoryFile.Path("release", file));

        Assert.DoesNotContain("every mark survives", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("they survive save and reopen", text, StringComparison.Ordinal);
        Assert.Contains("hese marks are kept when you save and open the song again; the guide lists the few that a Guitar Pro file cannot hold.", text, StringComparison.Ordinal);
    }

    [Fact]
    public void EveryReleaseScript_StopsAtTheFirstError()
    {
        var scripts = Directory.GetFiles(RepositoryFile.Path("release"), "*.ps1");

        Assert.NotEmpty(scripts);
        Assert.All(scripts, path => Assert.Matches(@"(?m)^\$ErrorActionPreference = 'Stop'\r?$", File.ReadAllText(path)));
    }

    [Fact]
    public void TheScript_ChecksTheSize_BeforeTheZipGetsItsName()
    {
        string script = Script();

        int lastCheck = script.IndexOf("$roundedMegabytes -ne $textMegabytes", StringComparison.Ordinal);
        int rename = script.IndexOf("Move-Item $checkingZip $zip", StringComparison.Ordinal);
        int checksum = script.IndexOf("Set-Content \"$zip.sha256.txt\"", StringComparison.Ordinal);

        Assert.Contains("$checkingZip = \"$zip.checking\"", script, StringComparison.Ordinal);
        Assert.Contains("ZipFile]::Open($checkingZip", script, StringComparison.Ordinal);
        Assert.True(lastCheck >= 0 && lastCheck < rename && rename < checksum, $"check {lastCheck}, rename {rename}, checksum {checksum}");
    }

    [Fact]
    public void TheScript_WarnsAt40MB_FailsAt150MB_ReadsTheSizeText_AndPacksDeterministically()
    {
        string script = Script();

        Assert.Contains("$warnMegabytes = 40", script, StringComparison.Ordinal);
        Assert.Contains("$failMegabytes = 150", script, StringComparison.Ordinal);
        Assert.Contains("AddonSizeText", script, StringComparison.Ordinal);
        Assert.Contains("LastWriteTime = $fixedTime", script, StringComparison.Ordinal);
        Assert.Contains("[StringComparer]::Ordinal", script, StringComparison.Ordinal);
        Assert.DoesNotContain("Compress-Archive", script, StringComparison.Ordinal); // it stamps the files' own times into the zip
    }
}
