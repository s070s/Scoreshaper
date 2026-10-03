using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Validation;

namespace GuitarProWizard.Tests.Building;

public class ScoreBuilderTests
{
    private static BarPool PoolFor(string alphaTex) =>
        new(new ScoreSource(TestSongs.ToGuitarProBytes(TestSongs.FromAlphaTex(alphaTex))));

    private static BarPool PoolForFrets(params int[] frets) =>
        new(new ScoreSource(TestSongs.ToGuitarProBytes(TestSongs.FromBarFrets(frets))));

    [Fact]
    public void Build_TakesChosenBarsInOrder()
    {
        var pool = PoolForFrets(0, 2, 3, 5);

        var built = ScoreBuilder.Build(pool, [1, 3], [0], new KeepSettings()).Score;

        Assert.Equal(2, built.MasterBars.Count);
        var music = MusicReader.Read(built, [0], CompareMode.NotesAndRhythm);
        Assert.Equal(42, music.Tracks[0].Bars[0].Notes[0].Pitch);
        Assert.Equal(45, music.Tracks[0].Bars[1].Notes[0].Pitch);
    }

    [Fact]
    public void Build_SameBarTwice_UsesSecondCopy()
    {
        var pool = PoolForFrets(0, 2);

        var built = ScoreBuilder.Build(pool, [0, 1, 0, 1], [0], new KeepSettings()).Score;

        Assert.Equal(4, built.MasterBars.Count);
        Assert.Equal(16, ScoreFacts.CountNotes(built));
        Assert.Equal(2, pool.CopiesLoaded);
    }

    [Fact]
    public void Build_CarriesTempoToFirstBar()
    {
        var pool = PoolFor("\\tempo 90 . :4 0.6 0.6 0.6 0.6 | \\tempo 140 2.6 2.6 2.6 2.6 | 3.6 3.6 3.6 3.6 |");

        var built = ScoreBuilder.Build(pool, [2], [0], new KeepSettings()).Score;

        Assert.Equal(140, built.MasterBars[0].TempoAutomations[0].Value);
    }

    [Fact]
    public void Build_StartsAtTheTempoInEffectAfterMidBarChanges()
    {
        // Bar 1 slows from 90 to 60 halfway; bar 3 speeds up to 150 halfway.
        var score = TestSongs.FromAlphaTex("\\tempo 90 . :4 0.6 0.6 0.6 0.6 | 2.6 2.6 2.6 2.6 | 3.6 3.6 3.6 3.6 |");
        score.MasterBars[0].TempoAutomations.Add(new Automation { Type = AutomationType.Tempo, Value = 60, RatioPosition = 0.5 });
        score.MasterBars[2].TempoAutomations.Add(new Automation { Type = AutomationType.Tempo, Value = 150, RatioPosition = 0.5 });
        var pool = new BarPool(new ScoreSource(TestSongs.ToGuitarProBytes(score)));

        var fromBarTwo = ScoreBuilder.Build(pool, [1], [0], new KeepSettings()).Score;
        var fromBarThree = ScoreBuilder.Build(pool, [2], [0], new KeepSettings()).Score;

        Assert.Equal([(60.0, 0.0)], fromBarTwo.MasterBars[0].TempoAutomations.Select(tempo => (tempo.Value, tempo.RatioPosition)));
        Assert.Equal([(60.0, 0.0), (150.0, 0.5)], fromBarThree.MasterBars[0].TempoAutomations.Select(tempo => (tempo.Value, tempo.RatioPosition)));
    }

    [Fact]
    public void Build_OutputReopensAndMidiHasHeader()
    {
        var pool = PoolForFrets(0, 2, 3, 5);
        var built = ScoreBuilder.Build(pool, [0, 1, 2, 3], [0], new KeepSettings()).Score;

        byte[] guitarPro = GuitarProWriter.ToBytes(built);
        byte[] midi = MidiWriter.ToBytes(built);

        Assert.Equal("", OutputValidator.CheckGuitarPro(guitarPro, new ExpectedContent(4, 1, 16)));
        Assert.Equal("", OutputValidator.CheckMidi(midi));
    }

    [Fact]
    public void Build_ClearsTiesAcrossGap()
    {
        var pool = PoolFor(". :4 0.6 0.6 0.6 0.6 | 2.6 2.6 2.6 2.6 | 2.6{-} 2.6 2.6 2.6 |");

        var built = ScoreBuilder.Build(pool, [0, 2], [0], new KeepSettings()).Score;

        var firstNote = built.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[0].Notes[0];
        Assert.False(firstNote.IsTieDestination);
    }

    [Fact]
    public void Build_RemovesRepeatEndWhoseStartIsMissing()
    {
        var pool = PoolFor(". :4 0.6 0.6 0.6 0.6 | \\ro 2.6 2.6 2.6 2.6 | \\rc 2 3.6 3.6 3.6 3.6 | 5.6 5.6 5.6 5.6 |");

        var result = ScoreBuilder.Build(pool, [2, 3], [0], new KeepSettings());

        Assert.Equal(0, result.Score.MasterBars[0].RepeatCount);
        Assert.NotEmpty(result.Warnings);
        Assert.Equal("", OutputValidator.CheckRepeats(result.Score));
    }

    [Fact]
    public void Build_KeepsCompleteRepeat()
    {
        var pool = PoolFor(". :4 0.6 0.6 0.6 0.6 | \\ro 2.6 2.6 2.6 2.6 | \\rc 2 3.6 3.6 3.6 3.6 |");

        var result = ScoreBuilder.Build(pool, [1, 2], [0], new KeepSettings());

        Assert.True(result.Score.MasterBars[0].IsRepeatStart);
        Assert.Equal(2, result.Score.MasterBars[1].RepeatCount);
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void ExpandOrder_FollowsRepeatsAndEndings()
    {
        var pool = PoolFor(". :4 0.6 0.6 0.6 0.6 | \\ro 2.6 2.6 2.6 2.6 | \\ae 1 \\rc 2 3.6 3.6 3.6 3.6 | \\ae 2 5.6 5.6 5.6 5.6 | 7.6 7.6 7.6 7.6 |");

        var order = RepeatWriter.ExpandOrder(pool.BarInfos);

        Assert.Equal([0, 1, 2, 1, 3, 4], order);
    }

    [Fact]
    public void WriteOut_MakesPlainBars()
    {
        var pool = PoolFor(". :4 0.6 0.6 0.6 0.6 | \\ro 2.6 2.6 2.6 2.6 | \\rc 2 3.6 3.6 3.6 3.6 |");

        var song = RepeatWriter.WriteOut(pool);
        var score = song.Source.LoadFresh();

        Assert.Equal([0, 1, 2, 1, 2], song.OriginalBars);
        Assert.Equal(5, score.MasterBars.Count);
        Assert.DoesNotContain(score.MasterBars, masterBar => masterBar.IsRepeatStart || masterBar.RepeatCount > 0);
    }

    [Fact]
    public void Build_DropsSectionMarkersWhenOff()
    {
        var pool = PoolFor(". \\section \"Intro\" :4 0.6 0.6 0.6 0.6 | 2.6 2.6 2.6 2.6 |");

        var built = ScoreBuilder.Build(pool, [0, 1], [0], new KeepSettings { SectionMarkers = false }).Score;

        Assert.Null(built.MasterBars[0].Section);
    }

    [Fact]
    public void Build_MovesMarkerFromRemovedBar()
    {
        var pool = PoolFor(". :4 0.6 0.6 0.6 0.6 | \\section \"Verse\" 2.6 2.6 2.6 2.6 | 3.6 3.6 3.6 3.6 |");

        var built = ScoreBuilder.Build(pool, [0, 2], [0], new KeepSettings()).Score;

        Assert.Equal("Verse", built.MasterBars[1].Section?.Text);
    }
}
