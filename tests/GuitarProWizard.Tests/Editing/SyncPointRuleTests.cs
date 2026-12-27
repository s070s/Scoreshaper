using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>The marks that tie a recording to the score: a round of a bar that is no longer played is left out of the song, and Undo brings it back.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class SyncPointRuleTests : IDisposable
{
    private const string Sentence = "Marks that tie the recording to a repeat that is no longer played were left out.";

    private readonly TempFolder temp = new("sync-marks");
    private int saves;

    public void Dispose() => temp.Dispose();

    private static Score Song(string bars) => TestSongs.FromAlphaTex("\\title \"S\" . " + bars);

    private static Score Repeated(int playCount = 2) => Song($"\\ro :1 0.6 | \\rc {playCount} 2.6 | 3.6 | 4.6 |");

    // Without a start sign the repeat goes back to bar 1, and its end sign can be taken off by itself.
    private static Score RepeatedFromTheStart() => Song(":1 0.6 | \\rc 2 2.6 | 3.6 | 4.6 |");

    private static Score WithDaCapo()
    {
        var score = Song(":1 0.6 | 2.6 | 3.6 | 4.6 |");
        score.MasterBars[3].AddDirection(Direction.JumpDaCapo);
        return score;
    }

    private static void Mark(Score score, params int[] rounds)
    {
        foreach (int round in rounds)
        {
            var value = new SyncPointData { BarOccurence = round, MillisecondOffset = 1000 * (round + 1) };
            score.MasterBars[0].AddSyncPoint(new Automation { Type = AutomationType.SyncPoint, SyncPointValue = value });
        }
    }

    private static List<int> Rounds(Score score) => score.MasterBars[0].SyncPoints?.Select(mark => (int)mark.SyncPointValue!.BarOccurence).ToList() ?? [];

    private (List<int> Rounds, string Warning) SaveAndOpen(Score score)
    {
        saves++;
        string path = Path.Combine(temp.Path, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{saves}.gp"));
        Assert.Equal("", new SongSaver(null, null, null, false).Save(score, path, null, out string warning));
        return (Rounds(ScoreReader.LoadFile(path)), warning);
    }

    /// <summary>The change keeps the marks of the first <paramref name="keptRounds"/> rounds; without it all <paramref name="allRounds"/> are there.</summary>
    private void AssertLeftOutAndBack(Score score, IEditCommand command, int keptRounds, int allRounds)
    {
        List<int> kept = [.. Enumerable.Range(0, keptRounds)];
        List<int> all = [.. Enumerable.Range(0, allRounds)];
        var history = new EditHistory(score);
        Assert.True(history.Do(command).Success);
        var (rounds, warning) = SaveAndOpen(score);
        Assert.Equal(kept, rounds);
        Assert.Contains(Sentence, warning);

        Assert.True(history.Undo().Success);
        (rounds, warning) = SaveAndOpen(score);
        Assert.Equal(all, rounds);
        Assert.DoesNotContain(Sentence, warning);

        Assert.True(history.Redo().Success);
        Assert.Equal(kept, Rounds(score));
    }

    [Fact]
    public void ARepeatTakenAway_SavesTheFirstRound_AndUndoGivesBothBack()
    {
        var score = RepeatedFromTheStart();
        Mark(score, 0, 1);

        AssertLeftOutAndBack(score, RepeatCommand.End(1, 0), 1, 2);
    }

    [Fact]
    public void ALowerPlayCount_LeavesOutTheRoundThatIsNotPlayed()
    {
        var score = Repeated(3);
        Mark(score, 0, 1, 2);

        AssertLeftOutAndBack(score, RepeatCommand.End(1, 2), 2, 3);
    }

    [Fact]
    public void ADaCapoTakenOff_LeavesOutTheSecondRound()
    {
        var score = WithDaCapo();
        Mark(score, 0, 1);

        AssertLeftOutAndBack(score, new SetJumpCommand(3, null, null), 1, 2);
    }

    [Fact]
    public void TheBarWithTheRepeatEndDeleted_LeavesOutTheSecondRound()
    {
        var score = RepeatedFromTheStart();
        Mark(score, 0, 1);

        AssertLeftOutAndBack(score, new DeleteBarsCommand(1, 1), 1, 2);
    }

    [Fact]
    public void ANewPartOfOneBarOfARepeat_CanBeSaved_AndTheSongKeepsItsMarks()
    {
        var score = Repeated();
        Mark(score, 0, 1);

        var part = NewPart.Build(score, [new SelectedItem(new BeatPosition(0, 0, 0, 0, 0), null)], out string problem);

        Assert.Equal("", problem);
        Assert.Equal([0], SaveAndOpen(part!).Rounds);
        Assert.Equal([0, 1], Rounds(score));
    }

    [Fact]
    public void AToolWindowCancelled_GivesEveryMarkBack_AndTheSameSavedSong()
    {
        var score = WithDaCapo();
        Mark(score, 0, 1);
        var before = EditTestHelper.SavedContent(score);
        using var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
        var tool = new EditorTool("sample", "Sample", "Test", new EditorKey("F5", false, false, EditorAction.Rest, "Tools", "Sample"),
            (shown, _) => shown.Apply(new SetJumpCommand(3, null, null)));
        var trial = new ToolTrial(screen, tool);

        Assert.True(trial.Try(ToolValues.Defaults(tool.Fields)).Success);
        Assert.Equal([0], Rounds(score));
        trial.Cancel();

        Assert.Equal([0, 1], Rounds(score));
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void AFullListThatWasReplaced_IsTheOneTheRuleWorksFrom()
    {
        var score = Repeated();
        Mark(score, 0, 1);
        SyncPointRule.Apply(score);
        var masterBar = score.MasterBars[0];
        var old = SyncPointRule.FullListOf(masterBar).ToList();

        SyncPointRule.SetFullList(masterBar, [old[0]]);
        SyncPointRule.Apply(score);
        Assert.Equal([0], Rounds(score));

        SyncPointRule.SetFullList(masterBar, old);
        SyncPointRule.Apply(score);
        Assert.Equal([0, 1], Rounds(score));
    }

    [Fact]
    public void WritingTheSongAsABackupDoes_ChangesNoMark()
    {
        var score = RepeatedFromTheStart();
        Mark(score, 0, 1);
        var history = new EditHistory(score);
        Assert.True(history.Do(RepeatCommand.End(1, 0)).Success);
        var before = score.MasterBars[0].SyncPoints!.ToList();

        GuitarProWriter.ToBytes(score);

        Assert.Equal(before, score.MasterBars[0].SyncPoints);
        Assert.True(history.Undo().Success);
        Assert.Equal([0, 1], Rounds(score));
    }

    [Fact]
    public void ASongWithoutMarks_IsSavedWithoutTheSentence()
    {
        var score = RepeatedFromTheStart();
        Assert.True(new EditHistory(score).Do(RepeatCommand.End(1, 0)).Success);

        Assert.DoesNotContain(Sentence, SaveAndOpen(score).Warning);
        Assert.All(score.MasterBars, masterBar => Assert.Empty(masterBar.SyncPoints ?? []));
    }
}
