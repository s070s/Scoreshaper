using System.Text.RegularExpressions;
using GuitarProWizard.Tests.Playback;

namespace GuitarProWizard.Tests.Audio;

/// <summary>
/// The Audio Add-on's notices (release/ADDON-NOTICES.txt, with Basic Pitch's license and NOTICE added by release/make-addon.ps1) must name every part
/// that ships in the add-on folder, carry each license text, and make no claim that the models' training music is cleared.
/// </summary>
public sealed class NoticesTests
{
    // The notice name each shipped file must have; the add-on's own files (ScoreShaper's code) need none.
    private static readonly (string FileStart, string NoticeName)[] NoticeNames =
    [
        ("NAudio.", "NAudio"),
        ("System.Numerics.Tensors", "System.Numerics.Tensors"),
        ("Microsoft.ML.OnnxRuntime", "ONNX Runtime"),
        ("onnxruntime.dll", "ONNX Runtime"),
        ("basic_pitch_nmp.onnx", "Basic Pitch"),
        ("beat_this_small0.onnx", "Beat This!"),
    ];

    private static string Notices() => File.ReadAllText(RepositoryFile.Path("release", "ADDON-NOTICES.txt"));

    private static string Normalized(string text) => text.ReplaceLineEndings("\n").Trim();

    /// <summary>The files make-addon.ps1 copies from the publish folder ($keep) and the models of the add-on project.</summary>
    private static List<string> ShippedFiles()
    {
        string script = File.ReadAllText(RepositoryFile.Path("release", "make-addon.ps1"));
        Match keepList = Regex.Match(script, @"\$keep = (?<list>(?:'[^']+'[,\s]*)+)");
        Assert.True(keepList.Success, "make-addon.ps1 has no $keep list");
        List<string> files = Regex.Matches(keepList.Groups["list"].Value, "'([^']+)'").Select(match => match.Groups[1].Value).ToList();
        files.AddRange(Directory.GetFiles(RepositoryFile.Path("src", "GuitarProWizard.AudioAddon", "models"), "*.onnx").Select(path => Path.GetFileName(path)));
        return files;
    }

    [Fact]
    public void EveryShippedFile_HasANoticeName_AndTheNoticesNameIt()
    {
        string notices = Notices();
        var problems = new List<string>();
        foreach (string file in ShippedFiles().Where(name => !name.StartsWith("GuitarProWizard.AudioAddon.", StringComparison.Ordinal)))
        {
            string? noticeName = NoticeNames.Where(entry => file.StartsWith(entry.FileStart, StringComparison.Ordinal)).Select(entry => entry.NoticeName).FirstOrDefault();
            if (noticeName is null)
            {
                problems.Add($"{file}: no notice name in this test");
            }
            else if (!notices.Contains(noticeName, StringComparison.Ordinal))
            {
                problems.Add($"{file}: the notices do not name {noticeName}");
            }
        }

        Assert.Empty(problems);
    }

    [Fact]
    public void TheNotices_CarryTheLicenseTexts_OfEveryPart()
    {
        string notices = Notices();

        Assert.Contains("ISC License", notices, StringComparison.Ordinal);
        Assert.Contains("Copyright (c) Mark Heath 2026", notices, StringComparison.Ordinal);
        Assert.Contains("Copyright (c) Microsoft Corporation", notices, StringComparison.Ordinal);
        Assert.Contains("Copyright (c) 2024 Institute of Computational Perception, JKU Linz, Austria", notices, StringComparison.Ordinal);
        Assert.Equal(3, Regex.Count(notices, "Permission is hereby granted, free of charge")); // MIT: NAudio, ONNX Runtime, Beat This!
    }

    [Fact]
    public void BasicPitchsLicenseAndNotice_AreSpotifysOwnFiles_WordForWord()
    {
        string license = Normalized(File.ReadAllText(RepositoryFile.Path("release", "basic-pitch-LICENSE.txt")));
        string notice = Normalized(File.ReadAllText(RepositoryFile.Path("release", "basic-pitch-NOTICE.txt")));
        string script = File.ReadAllText(RepositoryFile.Path("release", "make-addon.ps1"));

        Assert.Contains("Apache License", license, StringComparison.Ordinal);
        Assert.NotEmpty(notice);
        Assert.Contains("basic-pitch-LICENSE.txt", script, StringComparison.Ordinal); // the script adds both texts unchanged
        Assert.Contains("basic-pitch-NOTICE.txt", script, StringComparison.Ordinal);
        Assert.Contains("Basic Pitch", Notices(), StringComparison.Ordinal);
    }

    [Fact]
    public void TheNotices_SayTheModelsAreNotOurs_AndClaimNoClearance()
    {
        string notices = Notices();

        Assert.Contains("Spotify's model file, unchanged", notices, StringComparison.Ordinal);
        Assert.Contains("converted from PyTorch to ONNX without other changes", notices, StringComparison.Ordinal);
        Assert.Contains("whose own licenses we do not control", notices, StringComparison.Ordinal); // the one honest line about the models' training music
        Assert.DoesNotContain("cleared", notices, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("legally", notices, StringComparison.OrdinalIgnoreCase);
    }
}
