using GuitarProWizard.Core.Audio;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Audio;

/// <summary>A song the Demo makes from a sound file takes one place of the same count as Process (owner, 2027-01-01).</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class AudioDemoLimitTests : IDisposable
{
    private const string AllUsed = "The 5 songs of the Demo are used, so it cannot make a song from this sound file. The full version";

    private readonly TempFolder temp = new("audio-demo");

    public void Dispose() => temp.Dispose();

    private string Songs => Path.Combine(temp.Path, "songs");

    private DemoSongCount Count => new(Path.Combine(temp.Path, "count"), isDemo: true);

    private AudioSongSaver Saver => new(Count);

    private string Sound(string name)
    {
        string path = Path.Combine(temp.Path, name);
        File.WriteAllText(path, $"the sound of {name}");
        return path;
    }

    private static AudioSong Song(int fret = 1) => new(TestSongs.FromBarFrets(fret, 2, 3), [], KeyResult.NoNotes);

    private void UsePlaces(int songs) => Enumerable.Range(0, songs).ToList().ForEach(number => Count.Take($"1-{number}"));

    private async Task<BatchResult> Process()
    {
        var settings = BuiltInPresets.Create("Every 4 bars");
        settings.Input.InputFolder = Songs;
        settings.Output.OutputFolder = Path.Combine(temp.Path, "out");
        return await new BatchProcessor(demoSongs: Count).RunAsync(settings, false, null, CancellationToken.None);
    }

    [Fact]
    public async Task AfterFourSongsFromProcess_OneSoundFileCanBeSaved_TheNextIsRefusedBeforeTheWork()
    {
        Directory.CreateDirectory(Songs);
        for (int number = 1; number <= 4; number++)
        {
            File.WriteAllBytes(Path.Combine(Songs, $"s{number}.gp"), TestSongs.ToGuitarProBytes(TestSongs.FromBarFrets(number, 1, 2)));
        }

        await Process();
        Assert.Equal("", Saver.LimitProblem(Sound("a.wav")));

        var first = Saver.Save(Song(), Sound("a.wav"), Songs);
        var second = Saver.Save(Song(), Sound("b.wav"), Songs);

        Assert.True(first.Saved);
        Assert.StartsWith(AllUsed, Saver.LimitProblem(Sound("b.wav")), StringComparison.Ordinal);
        Assert.StartsWith(AllUsed, second.Problem, StringComparison.Ordinal);
        Assert.Single(Directory.GetFiles(Songs, "*.gp", SearchOption.AllDirectories), file => file.Contains("From audio", StringComparison.Ordinal));
        // The song goes through Process without a second place, and the same sound file may be used again.
        var run = await Process();
        Assert.Equal(1, run.Successful);
        Assert.Equal("", Saver.LimitProblem(Sound("a.wav")));
        Assert.True(Saver.Save(Song(2), Sound("a.wav"), Songs).Saved);
        Assert.Equal(5, Count.Read().Used);
    }

    [Fact]
    public void ASongThatCannotBeWritten_TakesNoPlace()
    {
        File.WriteAllText(Songs, "a file where the songs folder should be");

        Assert.False(Saver.Save(Song(), Sound("a.wav"), Songs).Saved);

        Assert.Equal(0, Count.Read().Used);
    }

    [Fact]
    public void ALockedCount_RefusesTheSongWithItsSentence()
    {
        UsePlaces(1);
        using var held = new FileStream(Path.Combine(temp.Path, "count", DemoSongCount.FileName), FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        Assert.Equal(Count.Problem, Saver.LimitProblem(Sound("a.wav")));
        Assert.Equal(Count.Problem, Saver.Save(Song(), Sound("a.wav"), Songs).Problem);
    }

    [Fact]
    public void TheFullVersion_HasNoLimit_AndNoCountFile()
    {
        var saver = new AudioSongSaver(new DemoSongCount(Path.Combine(temp.Path, "count"), isDemo: false));

        Assert.All(Enumerable.Range(0, 6), number => Assert.True(saver.Save(Song(number), Sound($"{number}.wav"), Songs).Saved));
        Assert.Equal("", saver.LimitProblem(Sound("7.wav")));
        Assert.False(Directory.Exists(Path.Combine(temp.Path, "count")));
    }

    [Fact]
    public void TheWindow_AsksBeforeTheListening_AndNoLinePromisesAudioWithoutALimit()
    {
        string job = AppSource.File("ViewModels", "AudioViewModel.Job.cs");

        Assert.True(job.IndexOf(".LimitProblem(path)", StringComparison.Ordinal) < job.IndexOf("addon.Transcribe(", StringComparison.Ordinal));
        Assert.Contains(".LimitProblem(path)", job);
        Assert.Equal("Demo: each sound file made into a song uses one of its 5 songs.", AudioChoice.DemoAudioLine);
    }
}
