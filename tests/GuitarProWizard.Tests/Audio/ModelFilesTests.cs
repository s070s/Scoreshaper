using System.Security.Cryptography;
using GuitarProWizard.AudioAddon;
using GuitarProWizard.Tests.Playback;

namespace GuitarProWizard.Tests.Audio;

/// <summary>
/// The two model files are pinned here by their SHA-256 (also in release/model-sources.md and in <see cref="ModelFiles"/>), so a
/// replaced or re-converted file shows in the tests first.
/// </summary>
public sealed class ModelFilesTests
{
    // Basic Pitch: Spotify's nmp.onnx from github.com/spotify/basic-pitch v0.4.0, unchanged.
    private const string BasicPitchSha256 = "2c3c1d144bfa61ad236e92e169c13535c880469a12a047d4e73451f2c059a0ec";

    // beat_this small0 as converted by release/convert-beat-this.py (opset 17).
    private const string BeatThisSha256 = "79e48ca6496e702037377546e542618c57e8d9a347fc381edcb424850fde5906";

    private static string HashOf(string name) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(OnnxModel.ModelsFolder, name)))).ToLowerInvariant();

    [ModelFact]
    public void TheModelFiles_HaveThePinnedHashes()
    {
        Assert.Equal(BasicPitchSha256, HashOf(ModelFiles.BasicPitchName));
        Assert.Equal(BeatThisSha256, HashOf(ModelFiles.BeatThisName));
    }

    [Fact]
    public void TheConvertScript_WritesTheShippedModelOnlyAfterItsChecks()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder != null && !File.Exists(Path.Combine(folder.FullName, "release", "convert-beat-this.py")))
        {
            folder = folder.Parent;
        }

        Assert.NotNull(folder);
        string script = File.ReadAllText(Path.Combine(folder.FullName, "release", "convert-beat-this.py"));
        Assert.DoesNotContain("export(fresh_model(), arguments.output)", script, StringComparison.Ordinal);
        int check = script.IndexOf("check_against_torch(fresh_model(), first_copy)", StringComparison.Ordinal);
        Assert.True(check > 0 && script.IndexOf("shutil.copyfile(first_copy, arguments.output)", StringComparison.Ordinal) > check);
    }

    [Fact]
    public void TheAddonsConstants_MatchThePinnedHashes()
    {
        Assert.Equal(BasicPitchSha256, ModelFiles.BasicPitchSha256.ToLowerInvariant());
        Assert.Equal(BeatThisSha256, ModelFiles.BeatThisSha256.ToLowerInvariant());
    }

    [Fact]
    public void TheSourcesFile_RecordsBothHashes()
    {
        string sources = File.ReadAllText(RepositoryFile.Path("release", "model-sources.md"));

        Assert.Contains(BasicPitchSha256, sources, StringComparison.Ordinal);
        Assert.Contains(BeatThisSha256, sources, StringComparison.Ordinal);
    }
}
