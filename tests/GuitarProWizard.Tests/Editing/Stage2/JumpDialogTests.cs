using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Validation;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Editing.Stage2.Stage2MarkHelper;

namespace GuitarProWizard.Tests.Editing.Stage2;

/// <summary>The Jump window: fourteen instructions and five target signs on a bar for every track, None takes them away, one undo step, kept by a Guitar Pro save, and the jump stays with its bar when a bar is inserted.</summary>
[Collection(AlphaTabCollection.Name)]
public class JumpDialogTests
{
    private const string FourBars = "\\title \"T\" . \\track \"G\" :4 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 |";

    private static Score Song() => TestSongs.FromAlphaTex(FourBars);

    private static EditorScreen Open() => new(new EditorSong(Song(), "", SongPlace.New, [], []));

    /// <summary>The words of the instruction and the signs of every bar that has one.</summary>
    private static string Jumps(Score score) => string.Join(";", score.MasterBars
        .Select(bar => (bar.Index, Words: string.Join("+", JumpCheck.Instructions.Concat(JumpCheck.Targets).Where(direction => bar.Directions?.Has(direction) == true).Select(JumpCheck.Words))))
        .Where(entry => entry.Words.Length > 0)
        .Select(entry => $"bar {entry.Index + 1}: {entry.Words}"));

    private static ToolValues Typed(EditorScreen screen, params (string Key, string Text)[] changes)
    {
        var tool = EditorTools.Registry.ForAction(EditorAction.Jump)!;
        var values = new ToolValues(tool.StartWith!(screen).ToDictionary(pair => pair.Key, pair => pair.Text));
        return changes.Aggregate(values, (now, change) => now.With(change.Key, change.Text));
    }

    [Fact]
    public void TheWindowOffers_EveryInstructionAndTheFiveSigns_WithKeepAndNone()
    {
        var fields = JumpTool.Fields.ToDictionary(field => field.Key);

        Assert.Equal(
            ["Keep as it is", "None", "D.C.", "D.C. al Coda", "D.C. al Double Coda", "D.C. al Fine", "D.S.", "D.S. al Coda", "D.S. al Double Coda", "D.S. al Fine",
                "D.S.S.", "D.S.S. al Coda", "D.S.S. al Double Coda", "D.S.S. al Fine", "To Coda", "To Double Coda"],
            fields["instruction"].Choices);
        Assert.Equal(JumpCheck.Instructions.Order(), JumpTool.Instructions.Order());
        Assert.Equal(
            ["keep", "none", "dc", "dc-coda", "dc-double-coda", "dc-fine", "ds", "ds-coda", "ds-double-coda", "ds-fine", "dss", "dss-coda", "dss-double-coda", "dss-fine", "to-coda", "to-double-coda"],
            fields["instruction"].ChoiceKeys);
        Assert.Equal(["Keep as it is", "None", "Segno", "Segno Segno", "Coda", "Double Coda", "Fine"], fields["target"].Choices);
    }

    [Fact]
    public void EveryInstruction_IsKeptByASave_AndUndoneByUndo()
    {
        foreach (var instruction in JumpTool.Instructions)
        {
            string applied = AssertKeptByASaveAndUndoneByUndo(Song(), new SetJumpCommand(2, instruction, null), Jumps);

            Assert.Equal($"bar 3: {JumpCheck.Words(instruction)}", applied);
        }
    }

    [Fact]
    public void EveryTargetSign_IsKeptByASave_AndUndoneByUndo()
    {
        foreach (var sign in JumpTool.Targets)
        {
            string applied = AssertKeptByASaveAndUndoneByUndo(Song(), new SetJumpCommand(1, null, sign), Jumps);

            Assert.Equal($"bar 2: {JumpCheck.Words(sign)}", applied);
        }
    }

    [Fact]
    public void ANewInstruction_ReplacesTheOldOne_AndNoneTakesItAway()
    {
        var score = Song();
        Assert.True(new SetJumpCommand(3, Direction.JumpDalSegno, Direction.TargetFine).Apply(score).Success);
        Assert.True(new SetJumpCommand(3, Direction.JumpDaCapoAlFine, null, keepTarget: true).Apply(score).Success);

        Assert.Equal("bar 4: D.C. al Fine+Fine", Jumps(score));
        Assert.True(new SetJumpCommand(3, null, null).Apply(score).Success);
        Assert.Equal("", Jumps(score));
    }

    [Fact]
    public void TheWindow_OpensWithTheBarsJump_AndChangesItOnOk_AsOneNamedUndoStep()
    {
        using var screen = Open();
        var tool = EditorTools.Registry.ForAction(EditorAction.Jump)!;
        Assert.Equal(("None", "None"), (Typed(screen).Text("instruction"), Typed(screen).Text("target")));

        var added = tool.Run(screen, Typed(screen, ("bar", "1"), ("instruction", "D.S. al Coda"), ("target", "Segno Segno")));

        Assert.True(added.Success, added.Message);
        Assert.Equal("bar 1: D.S. al Coda+Segno Segno", Jumps(screen.Score));
        Assert.Equal("Undo Add jump D.S. al Coda", screen.History.UndoText);
        Assert.Equal(("D.S. al Coda", "Segno Segno"), (Typed(screen).Text("instruction"), Typed(screen).Text("target")));
        Assert.True(screen.Undo().Success);
        Assert.Equal("", Jumps(screen.Score));
    }

    [Fact]
    public void AJumpThatCannotBePlayed_IsDoneButNamedInTheResult_AndASaveRefusesIt()
    {
        using var folder = new TempFolder("jumpdialog");
        var score = Song();

        var result = new SetJumpCommand(2, Direction.JumpDalSegno, null).Apply(score);

        Assert.True(result.Success);
        Assert.Contains("D.S. needs a Segno earlier in the song (bar 3)", result.Message);
        Assert.Equal("Nothing was saved. D.S. needs a Segno earlier in the song (bar 3).", VelocityTestSong.SaveAs(score, Path.Combine(folder.Path, "song.gp"), out _));
    }

    [Theory]
    [InlineData(Direction.JumpDaCapoAlCoda, Direction.TargetCoda, Direction.JumpDaCoda, "D.C. al Coda needs a To Coda where the music leaves for the Coda (bar 3).")]
    [InlineData(Direction.JumpDaCapoAlDoubleCoda, Direction.TargetDoubleCoda, Direction.JumpDaDoubleCoda, "D.C. al Double Coda needs a To Double Coda where the music leaves for the Double Coda (bar 3).")]
    public void AnAlCodaJumpWithoutItsToCoda_GetsAHint_ButIsStillSaved(Direction jump, Direction coda, Direction toCoda, string hint)
    {
        using var folder = new TempFolder("jumphint");
        var score = Song();
        Assert.True(new SetJumpCommand(3, null, coda).Apply(score).Success);

        var result = new SetJumpCommand(2, jump, null).Apply(score);

        Assert.True(result.Success);
        Assert.Equal(hint, result.Message);
        Assert.Equal("", JumpCheck.Problem(score));
        Assert.Equal("", new SetJumpCommand(0, toCoda, null).Apply(score).Message);
        Assert.Equal(hint, new SetJumpCommand(0, null, null).Apply(score).Message);
    }

    [Fact]
    public void ABarThatHasTheSameJumpAlready_IsRefused_AndABadBarNumberToo()
    {
        var score = Song();
        Assert.True(new SetJumpCommand(0, Direction.JumpDaCoda, null).Apply(score).Success);

        Assert.Equal("Bar 1 has this jump already.", new SetJumpCommand(0, Direction.JumpDaCoda, null).Apply(score).Message);
        Assert.False(new SetJumpCommand(9, null, Direction.TargetCoda).Apply(score).Success);
    }

    [Fact]
    public void TwoInstructionsOnOneBar_AreKeptByKeep_AndTheSectionSignsStayWithTheirBar()
    {
        var score = Song();
        score.MasterBars[0].AddDirection(Direction.JumpDaCoda);
        score.MasterBars[0].AddDirection(Direction.JumpDaCapo);
        Assert.True(new SetSectionCommand(0, new SectionMarker("A", "Verse", Coda: true)).Apply(score).Success);
        using var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));

        Assert.Equal(("Keep as it is", "Coda"), (Typed(screen).Text("instruction"), Typed(screen).Text("target")));
        Assert.True(new SetJumpCommand(0, null, Direction.TargetFine, keepInstruction: true).Apply(score).Success);
        Assert.Equal("bar 1: D.C.+To Coda+Fine", Jumps(score));
        Assert.Equal("A", SectionMarker.Of(score.MasterBars[0]).Letter);
    }

    [Fact]
    public void InsertingABarBefore_KeepsTheJumpOnItsOwnBar()
    {
        var score = Song();
        Assert.True(new SetJumpCommand(1, Direction.JumpDalSegno, Direction.TargetSegno).Apply(score).Success);

        Assert.True(new InsertBarsCommand(0, 1).Apply(score).Success);

        Assert.Equal("bar 3: D.S.+Segno", Jumps(score));
    }

    /// <summary>The window as it is after the person typed another bar: the lists that follow it are filled.</summary>
    private static ToolValues TypedBar(EditorScreen screen, string bar)
    {
        var follow = EditorTools.Registry.ForAction(EditorAction.Jump)!.Following!(screen);
        var values = Typed(screen, ("bar", bar));
        return follow(values).Aggregate(values, (now, list) => now.With(list.Key, list.Text));
    }

    [Theory]
    [InlineData("instruction", "D.C.", "bar 4: D.C.+Segno")]
    [InlineData("target", "Coda", "bar 4: D.S.+Coda")]
    public void ATypedBar_KeepsItsSignOrJump_InTheListThatWasNotChosen(string key, string chosen, string expected)
    {
        using var screen = Open();
        var sign = key == "instruction" ? new SetJumpCommand(3, null, Direction.TargetSegno) : new SetJumpCommand(3, Direction.JumpDalSegno, null);
        Assert.True(screen.Apply(sign).Success);
        var tool = EditorTools.Registry.ForAction(EditorAction.Jump)!;

        var result = tool.Run(screen, TypedBar(screen, "4").With(key, chosen));

        Assert.True(result.Success, result.Message);
        Assert.Equal(expected, Jumps(screen.Score));
    }

    [Fact]
    public void NoneChosenByHandForATypedBar_StillTakesTheSignOff_AndAChosenListIsNotFilledAgain()
    {
        using var screen = Open();
        Assert.True(screen.Apply(new SetJumpCommand(3, null, Direction.TargetSegno)).Success);
        var tool = EditorTools.Registry.ForAction(EditorAction.Jump)!;
        var follow = tool.Following!(screen);

        Assert.Empty(follow(Typed(screen, ("bar", "4"), ("target", "Fine"))));
        var result = tool.Run(screen, TypedBar(screen, "4").With("target", "None"));

        Assert.True(result.Success, result.Message);
        Assert.Equal("", Jumps(screen.Score));
    }
}
