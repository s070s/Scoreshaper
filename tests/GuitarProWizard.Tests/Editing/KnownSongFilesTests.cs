using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>The files panel forgets that a song was not there once the song is opened (R13-P13-002).</summary>
public sealed class KnownSongFilesTests : IDisposable
{
    private readonly TempFolder temp = new("known-song-files");

    public void Dispose() => temp.Dispose();

    [Fact]
    public void AMissingFile_IsRememberedAsMissing_UntilItIsForgotten()
    {
        var known = new KnownSongFiles();
        string path = Path.Combine(temp.Path, "later.gp");

        known.Remember(path, SongFileFacts.Read(path));
        File.WriteAllText(path, "a song");

        Assert.False(known.Know(path).Exists);
        Assert.True(known.WasMissing(path));
        known.Forget(path);
        known.Remember(path, SongFileFacts.Read(path));
        Assert.True(known.Know(path).Exists);
        Assert.False(known.WasMissing(path));
    }

    [Fact]
    public void ASongNeverLookedAt_WasNotMissing_AndANewLookReplacesTheAnswers()
    {
        var known = new KnownSongFiles();
        string path = Path.Combine(temp.Path, "riff.gp");

        Assert.False(known.WasMissing(path));
        known.Replace(new Dictionary<string, SongFileFacts> { [path] = new(false, 0) });

        Assert.True(known.WasMissing(path));
        known.Replace(new Dictionary<string, SongFileFacts>());
        Assert.False(known.WasMissing(path));
    }
}
