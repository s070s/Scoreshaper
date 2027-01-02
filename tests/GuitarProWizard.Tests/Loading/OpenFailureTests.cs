using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Loading;

/// <summary>A bug of ScoreShaper and too little memory are not blamed on the song file.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class OpenFailureTests : IDisposable
{
    private const string NoMemory = "There is not enough memory to open this song. Close other programs, then try again.";
    private const string LogPath = "problem.txt";

    private readonly TempFolder temp = new("openfailure");
    private readonly List<string> logged = [];

    public void Dispose() => temp.Dispose();

    private string WriteLog(Exception error, string where)
    {
        logged.Add(where);
        return LogPath;
    }

    /// <summary>A step that throws from ScoreShaper's own assembly: there is no colour number 99.</summary>
    private static Score FailInOurCode(byte[] bytes, List<string> warnings)
    {
        TrackColours.Set(null!, 99);
        return null!;
    }

    private static Score RunOutOfMemory(byte[] bytes, List<string> warnings) => throw new InsufficientMemoryException();

    private EditorSongResult Open(Func<byte[], List<string>, Score> readScore)
    {
        string song = Path.Combine(temp.Path, "good.gp");
        File.WriteAllBytes(song, TestSongs.ToGuitarProBytes(TestSongs.FromBarFrets(0, 2, 3)));
        return EditorSongs.Open(song, temp.Path, temp.Path, [], readScore, WriteLog);
    }

    [Fact]
    public void TheSentencesOfAFileThatCannotBeOpened_FitEveryPlace()
    {
        Assert.Equal("a.mid is being used by another program. Close that program, then try again.", ReadFailures.InUse("a.mid"));
        Assert.Equal("ScoreShaper cannot open a.mid. Check that the file is still there and not protected, then try again.", ReadFailures.CannotOpen("a.mid"));
    }

    [Fact]
    public void Open_AnOwnError_SaysUnexpectedProblemAndWritesALog()
    {
        var result = Open(FailInOurCode);

        Assert.Equal("good.gp: " + ReadFailures.Unexpected(LogPath), result.Message);
        Assert.Equal(["song good.gp"], logged);
    }

    [Fact]
    public void Open_OutOfMemory_SaysSoAndWritesNoLog()
    {
        var result = Open(RunOutOfMemory);

        Assert.Equal("good.gp: " + NoMemory, result.Message);
        Assert.Empty(logged);
    }

    [Fact]
    public void Describe_OutOfMemory_SaysSo() =>
        Assert.Equal(NoMemory, ReadFailures.Describe(new InsufficientMemoryException(), Path.Combine(temp.Path, "big.gp")));

    [Theory]
    [InlineData("..", "GuitarProWizard.Core", "Batch", "SongProcessor.cs")]
    [InlineData("..", "GuitarProWizard.Core", "Editing", "PianoRoll", "RollMidiImport.cs")]
    [InlineData("ViewModels", "EditorViewModel.cs")]
    public void EveryOpener_UsesTheSharedDecision(params string[] file)
    {
        string source = AppSource.File(file);

        Assert.Contains("ReadFailures.DescribeAndLog(", source);
        Assert.DoesNotContain("ReadFailures.Describe(", source);
    }
}
