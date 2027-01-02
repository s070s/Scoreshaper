using System.Text.Json;
using GuitarProWizard.Tests.Playback;

namespace GuitarProWizard.Tests.Help;

/// <summary>
/// The third-party notices (Help, Third-party notices) must name every package the program ships, and the sound bank with its licence text; the release script
/// ships the bank and its licence beside the program. Check the same things release/make-release.ps1 checks, so a missing line shows in the tests first.
/// </summary>
public class ThirdPartyNoticesTests
{
    private static string Notices() => File.ReadAllText(RepositoryFile.Path("release", "THIRD-PARTY-NOTICES.txt"));

    /// <summary>The main name make-release.ps1 looks for: DryWetMIDI's and SkiaSharp's parts are found by the main name.</summary>
    private static string MainNameOf(string package) =>
        System.Text.RegularExpressions.Regex.Replace(
            System.Text.RegularExpressions.Regex.Replace(package, "^Melanchall\\.", ""),
            "\\.(NativeAssets\\..*|Nativeless)$", "");

    [Fact]
    public void EveryPackageOfTheAppsLockFile_IsNamedInTheNotices()
    {
        string notices = Notices();
        using JsonDocument lockFile = JsonDocument.Parse(File.ReadAllText(RepositoryFile.Path("src", "GuitarProWizard.App", "packages.lock.json")));
        var missing = new List<string>();
        foreach (JsonProperty framework in lockFile.RootElement.GetProperty("dependencies").EnumerateObject())
        {
            foreach (JsonProperty package in framework.Value.EnumerateObject().Where(entry => entry.Value.GetProperty("type").GetString() != "Project"))
            {
                if (!notices.Contains(MainNameOf(package.Name), StringComparison.OrdinalIgnoreCase))
                {
                    missing.Add(package.Name);
                }
            }
        }

        Assert.Empty(missing);
    }

    [Fact]
    public void TheNotices_NameMeltySynthNAudioAndGeneralUserGs_WithTheirLicenceTexts()
    {
        string notices = Notices();

        Assert.Contains("MeltySynth 2.4.1", notices, StringComparison.Ordinal);
        Assert.Contains("Copyright (C) 2021 Nobuaki Tanaka", notices, StringComparison.Ordinal);
        Assert.Contains("NAudio.Wasapi and NAudio.Core 3.3.0", notices, StringComparison.Ordinal);
        Assert.Contains("Copyright (c) Mark Heath", notices, StringComparison.Ordinal);
        Assert.Contains("GeneralUser GS 2.0.3", notices, StringComparison.Ordinal);
        string bankLicence = File.ReadAllText(RepositoryFile.Path("release", "Sounds", "GeneralUser-GS-LICENSE.txt")).ReplaceLineEndings("\n").Trim();
        Assert.Contains(bankLicence, notices.ReplaceLineEndings("\n"), StringComparison.Ordinal);
    }

    [Fact]
    public void TheAboutWindow_NamesTheNewParts()
    {
        string about = File.ReadAllText(RepositoryFile.Path("src", "GuitarProWizard.App", "AboutWindow.xaml"));

        Assert.Contains("MeltySynth (MIT)", about, StringComparison.Ordinal);
        Assert.Contains("NAudio (MIT)", about, StringComparison.Ordinal);
        Assert.Contains("GeneralUser GS", about, StringComparison.Ordinal);
    }

    [Fact]
    public void TheAddonsNotices_NameOnnxRuntimeBasicPitchAndBeatThis_WithTheirLicenceTexts()
    {
        string notices = File.ReadAllText(RepositoryFile.Path("release", "ADDON-NOTICES.txt")).ReplaceLineEndings("\n");
        string script = File.ReadAllText(RepositoryFile.Path("release", "make-addon.ps1")).ReplaceLineEndings("\n");
        string packages = File.ReadAllText(RepositoryFile.Path("Directory.Packages.props"));

        Assert.Contains("ONNX Runtime 1.32.0", notices, StringComparison.Ordinal);
        Assert.Contains("Include=\"Microsoft.ML.OnnxRuntime\" Version=\"1.32.0\"", packages, StringComparison.Ordinal);
        Assert.Contains("Copyright (c) Microsoft Corporation", notices, StringComparison.Ordinal);
        Assert.Contains("Beat This! \"small\" model", notices, StringComparison.Ordinal);
        Assert.Contains("Copyright (c) 2024 Institute of Computational Perception, JKU Linz, Austria", notices, StringComparison.Ordinal);
        Assert.Contains("Basic Pitch (models/basic_pitch_nmp.onnx", notices, StringComparison.Ordinal);
        Assert.Contains("basic-pitch-LICENSE.txt", script, StringComparison.Ordinal);
        Assert.Contains("basic-pitch-NOTICE.txt", script, StringComparison.Ordinal);
        Assert.Contains("Apache License", File.ReadAllText(RepositoryFile.Path("release", "basic-pitch-LICENSE.txt")), StringComparison.Ordinal);
        Assert.Contains("Copyright 2022 Spotify AB", File.ReadAllText(RepositoryFile.Path("release", "basic-pitch-NOTICE.txt")), StringComparison.Ordinal);
    }

    [Fact]
    public void TheReleaseScript_ShipsTheNoticesThatThePackagesBring()
    {
        string script = File.ReadAllText(RepositoryFile.Path("release", "make-release.ps1"));
        string notices = Notices();

        Assert.Contains("Copy-PackageNotice 'skiasharp.nativeassets.win32' $skiaVersion 'THIRD-PARTY-NOTICES.txt'", script, StringComparison.Ordinal);
        Assert.Contains("Copy-PackageNotice 'microsoft.netcore.app.runtime.win-x64' $runtimeVersion 'THIRD-PARTY-NOTICES.TXT'", script, StringComparison.Ordinal);
        Assert.Contains("nothing was packed", script[script.IndexOf("function Copy-PackageNotice", StringComparison.Ordinal)..], StringComparison.Ordinal);
        foreach (string file in new[] { "SkiaSharp-ThirdPartyNotices.txt", "DotNet-ThirdPartyNotices.txt" })
        {
            Assert.Contains($"(Join-Path $packageFolder '{file}')", script, StringComparison.Ordinal);
            Assert.Contains(file, notices, StringComparison.Ordinal);
        }

        // WPF's own list is kept in the repository, as its package has none.
        Assert.Contains("'THIRD-PARTY-NOTICES.txt', 'WPF-ThirdPartyNotices.txt'", script, StringComparison.Ordinal);
        Assert.Contains("WPF-ThirdPartyNotices.txt beside ScoreShaper.exe", notices, StringComparison.Ordinal);
        Assert.Contains("License notice for Zlib", File.ReadAllText(RepositoryFile.Path("release", "WPF-ThirdPartyNotices.txt")), StringComparison.Ordinal);
    }

    [Fact]
    public void TheBuiltInBank_IsInTheRepository_AndTheReleaseScriptShipsItWithItsLicence()
    {
        var bank = new FileInfo(RepositoryFile.Path("release", "Sounds", "GeneralUser-GS.sf2"));
        string script = File.ReadAllText(RepositoryFile.Path("release", "make-release.ps1"));

        Assert.InRange(bank.Length, 20L * 1024 * 1024, 60L * 1024 * 1024);
        Assert.Contains("'GeneralUser-GS.sf2', 'GeneralUser-GS-LICENSE.txt'", script, StringComparison.Ordinal);
        Assert.Contains("Join-Path $packageFolder 'Sounds'", script, StringComparison.Ordinal);
        string project = File.ReadAllText(RepositoryFile.Path("src", "GuitarProWizard.App", "GuitarProWizard.App.csproj"));
        Assert.Contains("release\\Sounds\\*", project, StringComparison.Ordinal);
    }
}
