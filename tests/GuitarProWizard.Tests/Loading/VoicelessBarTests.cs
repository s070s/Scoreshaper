using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Tracks;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Loading;

/// <summary>Old songs with bars that hold nothing at all, and the Editor keeping the open song when a new one cannot be shown.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class VoicelessBarTests
{
    /// <summary>Two tracks; the first has no beat in its first two bars.</summary>
    private static byte[] SongWithBareBars()
    {
        var builder = new OldSongBuilder { Tracks = [new TestTrack("A"), new TestTrack("B")] };
        TestBeat[] note = [new TestBeat { Duration = -2, Notes = [new TestNote(1, 3)] }];
        return builder.Build([[], note], [[], note], [note, note]);
    }

    [Fact]
    public void BarsWithoutAVoice_GetOneEmptyBeat_AndTheSongOpensAndSaves()
    {
        var score = ScoreReader.Load(SongWithBareBars());

        var bars = score.Tracks[0].Staves[0].Bars;
        Assert.All(bars, bar => Assert.Single(bar.Voices));
        Assert.True(Assert.Single(bars[0].Voices[0].Beats).IsEmpty);
        using var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
        TrackOperationRunner.Apply(score, [new TrackOperationSettings { Kind = TrackOperationKind.Merge, Rule = "#1,#2" }], OperationTiming.BeforeSplit);
        var saved = TestSongs.RoundTrip(score);
        Assert.Equal([43], saved.Tracks[0].Staves[0].Bars[2].Voices[0].Beats[0].Notes.Select(note => (int)note.RealValue));
    }

    [Fact]
    public void Show_MakesTheNewScreen_BeforeItLetsTheOpenSongGo()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "GuitarProWizard.sln")))
        {
            folder = folder.Parent;
        }

        Assert.NotNull(folder);
        string source = File.ReadAllText(Path.Combine(folder.FullName, "src", "GuitarProWizard.App", "ViewModels", "EditorViewModel.cs"));
        int show = source.IndexOf("private void Show(EditorSongResult result)", StringComparison.Ordinal);
        int made = source.IndexOf("new EditorScreen(result.Song)", show, StringComparison.Ordinal);
        Assert.True(made > show);
        foreach (string step in new[] { "StopSound();", "screen?.Dispose();", "openSong = result.Song;" })
        {
            Assert.True(source.IndexOf(step, show, StringComparison.Ordinal) > made, step);
        }
    }
}
