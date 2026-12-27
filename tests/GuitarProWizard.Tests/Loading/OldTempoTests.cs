using AlphaTab.Model;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Loading;

/// <summary>Tempo changes of .gp3, .gp4 and .gp5 songs: the marks of a bar with several changes come from the bytes of the file.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class OldTempoTests
{
    private const long TicksPerBar = 3840;

    private static readonly TestBeat Rest = new();

    private static TestBeat[][] Bar(params TestBeat[] beats) => [beats];

    private static TestBeat[] Beats(params int[] tempos) => [.. tempos.Select(TestBeat.Tempo)];

    private static List<(double Place, int Tempo)> Marks(Score score, int bar) =>
        score.MasterBars[bar].TempoAutomations.Select(mark => (mark.RatioPosition, (int)mark.Value)).ToList();

    /// <summary>The tempo the MIDI file plays at this tick.</summary>
    private static int TempoAt(Score score, long tick)
    {
        var changes = MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetTimedEvents()
            .Where(timed => timed.Event is SetTempoEvent && timed.Time <= tick)
            .ToList();
        return (int)Math.Round(60_000_000d / ((SetTempoEvent)changes[^1].Event).MicrosecondsPerQuarterNote);
    }

    [Theory]
    [InlineData(300)]
    [InlineData(406)]
    [InlineData(500)]
    [InlineData(510)]
    public void AReturnToAnEarlierTempoOfTheSameBar_IsKept(int version)
    {
        var song = new OldSongBuilder { Version = version };

        var score = ScoreReader.Load(song.Build(Bar(Beats(120, 60, 120)), Bar(Rest)));

        Assert.Equal([(0.0, 120), (0.25, 60), (0.5, 120)], Marks(score, 0));
        Assert.Equal(60, TempoAt(score, 960));
        Assert.Equal(120, TempoAt(score, TicksPerBar));
        Assert.All(score.MasterBars[0].TempoAutomations, mark => Assert.False(mark.IsLinear));
    }

    [Fact]
    public void TheSameChangesInTwoTracks_GiveOneMarkEach()
    {
        var song = new OldSongBuilder { Tracks = [new TestTrack("One"), new TestTrack("Two")] };
        TestBeat[] changes = [Rest, TestBeat.Tempo(60), TestBeat.Tempo(120)];

        var score = ScoreReader.Load(song.Build([[Rest], [Rest]], [changes, changes]));

        Assert.Equal([(0.25, 60), (0.5, 120)], Marks(score, 1));
    }

    [Fact]
    public void TwoTempiAtOnePlace_TheLastOneCounts()
    {
        var song = new OldSongBuilder { Tracks = [new TestTrack("One"), new TestTrack("Two")] };

        var score = ScoreReader.Load(song.Build([[Rest], [Rest]], [Beats(90), Beats(100)]));

        Assert.Equal([(0.0, 100)], Marks(score, 1));
        Assert.Equal(100, TempoAt(score, TicksPerBar));
    }

    private static TestBeat Hidden(int tempo) => new() { Mix = new TestMix(Tempo: tempo, IsTempoHidden: true) };

    private static List<(int Tempo, bool IsShown)> Shown(Score score, int bar) =>
        score.MasterBars[bar].TempoAutomations.Select(mark => ((int)mark.Value, mark.IsVisible)).ToList();

    [Fact]
    public void AHiddenChange_PlaysAndIsNotShown_AlsoAfterASaveAsGp()
    {
        var song = new OldSongBuilder { Version = 510 };

        var score = ScoreReader.Load(song.Build(Bar(Rest), Bar(Rest, Hidden(60))));

        Assert.Equal([(60, false)], Shown(score, 1));
        Assert.Equal(60, TempoAt(score, TicksPerBar + 960));
        Assert.Equal([(60, false)], Shown(TestSongs.RoundTrip(score), 1));
    }

    [Fact]
    public void AVisibleChange_StaysShown()
    {
        var song = new OldSongBuilder { Version = 510 };

        var score = ScoreReader.Load(song.Build(Bar(Rest), Bar(Rest, TestBeat.Tempo(60))));

        Assert.Equal([(60, true)], Shown(score, 1));
    }

    [Fact]
    public void AChangeThatOneTrackHidesAndAnotherShows_IsShown()
    {
        var song = new OldSongBuilder { Version = 510, Tracks = [new TestTrack("One"), new TestTrack("Two")] };

        var score = ScoreReader.Load(song.Build([[Rest], [Rest]], [[Hidden(90)], [TestBeat.Tempo(90)]]));

        Assert.Equal([(90, true)], Shown(score, 1));
    }

    [Fact]
    public void AHiddenStartTempo_ShowsNoMarkInBar1()
    {
        var song = new OldSongBuilder { Version = 510, IsStartTempoHidden = true };

        var score = ScoreReader.Load(song.Build(Bar(Rest), Bar(Rest)));

        Assert.All(score.MasterBars[0].TempoAutomations, mark => Assert.False(mark.IsVisible));
        Assert.Equal(120, TempoAt(score, 0));
    }

    [Fact]
    public void AVersion500File_HasNoHiddenMarks_AndReadsRight()
    {
        var song = new OldSongBuilder { Version = 500, IsStartTempoHidden = true };

        var score = ScoreReader.Load(song.Build(Bar(Rest), Bar(Rest, Hidden(60))));

        Assert.All(score.MasterBars[0].TempoAutomations, mark => Assert.True(mark.IsVisible));
        Assert.Equal([(60, true)], Shown(score, 1));
    }

    [Fact]
    public void ABackToTheStartTempo_AfterAChangeOnTheFirstBeat_IsPlayed()
    {
        var eighth = new TestBeat { Duration = 1 };
        var song = new OldSongBuilder { Tempo = 280 };

        var score = ScoreReader.Load(song.Build(
            Bar(eighth with { Mix = new TestMix(Tempo: 240) }, eighth with { Mix = new TestMix(Tempo: 280) }), Bar(Rest)));

        Assert.Equal([(0.0, 240), (0.125, 280)], Marks(score, 0));
        Assert.Equal(240, TempoAt(score, 0));
        Assert.Equal(280, TempoAt(score, 480));
        Assert.Equal(280, TempoAt(score, TicksPerBar));
    }

    [Fact]
    public void AChangeOnTheFirstBeatOfTheSong_ReplacesTheStartTempo_AndKeepsItsWords()
    {
        var song = new OldSongBuilder { TempoWords = "Moderate" };

        var score = ScoreReader.Load(song.Build(Bar(Beats(140)), Bar(Rest)));

        Assert.Equal([(0.0, 140)], Marks(score, 0));
        Assert.Equal("Moderate", score.TempoLabel);
        Assert.Equal(140, TempoAt(score, TicksPerBar));
    }

    [Fact]
    public void AHiddenTempo_StaysHidden_UnlessATrackShowsIt()
    {
        var song = new OldSongBuilder { Version = 510, IsStartTempoHidden = true, Tracks = [new TestTrack("One"), new TestTrack("Two")] };
        var hidden = new TestBeat { Mix = new TestMix(Tempo: 90, IsTempoHidden: true) };
        var alsoHidden = new TestBeat { Mix = new TestMix(Tempo: 100, IsTempoHidden: true) };

        var score = ScoreReader.Load(song.Build(
            [[Rest, TestBeat.Tempo(80)], [Rest]],
            [[hidden, alsoHidden], [hidden, TestBeat.Tempo(100)]]));

        Assert.Equal([false, true], score.MasterBars[0].TempoAutomations.Select(mark => mark.IsVisible));
        Assert.Equal([false, true], score.MasterBars[1].TempoAutomations.Select(mark => mark.IsVisible));
        Assert.Equal([(0.0, 90), (0.25, 100)], Marks(score, 1));
    }

    [Theory]
    [InlineData(300)]
    [InlineData(406)]
    [InlineData(500)]
    [InlineData(510)]
    public void ASongWithoutAChangeOnTheFirstBeat_HasOneMarkWithItsStartTempoAndWords(int version)
    {
        var song = new OldSongBuilder { Version = version, TempoWords = "Moderate" };

        var score = ScoreReader.Load(song.Build(Bar(Rest), Bar(Rest)));

        Assert.Equal([(0.0, 120)], Marks(score, 0));
        // Only version 5 has words for the start tempo.
        Assert.Equal(version >= 500 ? "Moderate" : "", score.TempoLabel);
    }

    /// <summary>A number of -1 beats for the last second voice: alphaTab still opens the song, the byte reader does not follow it.</summary>
    private static byte[] NotFollowed(byte[] versionFiveSong)
    {
        versionFiveSong.AsSpan(versionFiveSong.Length - 4).Fill(0xFF);
        return versionFiveSong;
    }

    [Theory]
    [InlineData(500)]
    [InlineData(510)]
    public void AChangeOnTheFirstBeat_OfASongTheByteReaderCannotFollow_IsPlayedAndSaved(int version)
    {
        var song = new OldSongBuilder { Version = version, TempoWords = "Moderate" };

        var score = ScoreReader.Load(NotFollowed(song.Build(Bar(Beats(140)), Bar(Rest))));

        Assert.Equal([(0.0, 140)], Marks(score, 0));
        Assert.Equal("Moderate", score.TempoLabel);
        Assert.Equal(140, TempoAt(score, 0));
        Assert.Equal(140, TempoAt(score, TicksPerBar));
        Assert.Equal([(0.0, 140)], Marks(TestSongs.RoundTrip(score), 0));
    }

    [Fact]
    public void TwoTempiAtOnePlace_OfASongTheByteReaderCannotFollow_LeaveTheLast()
    {
        var song = new OldSongBuilder { Tracks = [new TestTrack("One"), new TestTrack("Two")] };

        var score = ScoreReader.Load(NotFollowed(song.Build([[Rest], [Rest]], [Beats(90), Beats(100)])));

        Assert.Equal([(0.0, 100)], Marks(score, 1));
    }

    [Fact]
    public void ASongTheByteReaderCannotFollow_KeepsTheMarksOfAlphaTab()
    {
        byte[] bytes = new OldSongBuilder().Build(Bar(Rest), Bar(Beats(120, 60, 120)));
        // A number of -1 beats for the last second voice: alphaTab still opens the song.
        bytes.AsSpan(bytes.Length - 4).Fill(0xFF);

        var score = ScoreReader.Load(bytes);

        Assert.Equal([120, 60], score.MasterBars[1].TempoAutomations.Select(mark => (int)mark.Value));
    }
}
