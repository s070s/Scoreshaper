using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Editing.Stage2.Stage2MarkHelper;

namespace GuitarProWizard.Tests.Editing.Stage2;

/// <summary>The free text of a beat: one text per beat, kept (with its beat and bar) by a Guitar Pro save, three undo names, a status line and Details line, and the split and join rule.</summary>
[Collection(AlphaTabCollection.Name)]
public class BeatTextTests
{
    private const int SecondBar = 1;
    private const string TwoBars = "\\title \"T\" . \\track \"G\" :4 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 |";

    private static Score TwoBarSong() => TestSongs.FromAlphaTex(TwoBars);

    private static BeatPosition At(int bar, int beat) => new(GuitarTrack, 0, bar, 0, beat);

    /// <summary>Beat, bar and text of every beat that has a text.</summary>
    private static string Texts(Score score) => string.Join(";", score.Tracks[GuitarTrack].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats)
        .Where(beat => !string.IsNullOrEmpty(beat.Text)).Select(beat => $"bar {beat.Voice.Bar.Index + 1} beat {beat.Index + 1}: {beat.Text}"));

    private static EditorScreen Open() => new(new EditorSong(TwoBarSong(), "", SongPlace.New, [], []));

    [Fact]
    public void ATextOnABeat_KeepsItsBeatTextAndBar_AfterASaveAndReopen_AndUndoPutsTheFileBack()
    {
        string applied = AssertKeptByASaveAndUndoneByUndo(TwoBarSong(), new SetBeatTextCommand(At(SecondBar, 2), "rit. poco a poco"), Texts);

        Assert.Equal("bar 2 beat 3: rit. poco a poco", applied);
    }

    [Fact]
    public void UndoNames_AreAddText_ChangeText_AndDeleteText()
    {
        var screen = Open();
        var position = At(0, 1);

        Assert.True(screen.Apply(new SetBeatTextCommand(position, "Capo 2")).Success);
        Assert.Equal("Undo Add text", screen.History.UndoText);
        Assert.True(screen.Apply(new SetBeatTextCommand(position, "Capo 3")).Success);
        Assert.Equal("Undo Change text", screen.History.UndoText);
        Assert.True(screen.Apply(new SetBeatTextCommand(position, "")).Success);
        Assert.Equal("Undo Delete text", screen.History.UndoText);
        Assert.Equal("", Texts(screen.Score));
        Assert.True(screen.Undo().Success);
        Assert.Equal("bar 1 beat 2: Capo 3", Texts(screen.Score));
        Assert.True(screen.Undo().Success);
        Assert.Equal("bar 1 beat 2: Capo 2", Texts(screen.Score));
    }

    [Fact]
    public void ATextOf100Characters_IsKept_AndOneOf101_OrAControlCharacter_IsRefusedWithAPlainSentence()
    {
        var score = TwoBarSong();

        Assert.True(new SetBeatTextCommand(At(0, 0), new string('t', 100)).Apply(score).Success);
        var tooLong = new SetBeatTextCommand(At(0, 1), new string('t', 101)).Apply(score);
        var lineBreak = new SetBeatTextCommand(At(0, 2), "two\nlines").Apply(score);
        var tab = new SetBeatTextCommand(At(0, 3), "a\tb").Apply(score);

        Assert.Equal("The text can have at most 100 characters; this one has 101.", tooLong.Message);
        Assert.Equal("The text is one line: it cannot have line breaks, tabs or other control characters.", lineBreak.Message);
        Assert.False(tab.Success);
        Assert.Single(Texts(score).Split(';'));
    }

    [Fact]
    public void ATextOnABeatThatIsNotThere_OrDeletingNothing_IsRefused()
    {
        var score = TwoBarSong();

        Assert.False(new SetBeatTextCommand(At(0, 9), "x").Apply(score).Success);
        Assert.Equal("This beat has no text to delete.", new SetBeatTextCommand(At(0, 0), "").Apply(score).Message);
    }

    [Fact]
    public void TheTool_OpensWithTheBeatsText_AndTypingAnEmptyTextDeletesIt()
    {
        var screen = Open();
        var tool = EditorTools.Registry.ForAction(EditorAction.BeatText)!;
        Assert.All(tool.Fields, field => Assert.Equal("", field.Problem(field.Default)));
        Assert.NotEqual("", tool.Fields[0].Problem(new string('x', 101)));
        Assert.Equal("Text…", tool.MenuLabel);
        screen.Cursor.GoToBar(SecondBar);

        Assert.True(tool.Run(screen, new ToolValues().With("text", "Verse")).Success);

        Assert.Equal("bar 2 beat 1: Verse", Texts(screen.Score));
        Assert.Equal("Verse", tool.StartWith!(screen).Single().Text);
        Assert.True(tool.Run(screen, new ToolValues().With("text", "")).Success);
        Assert.Equal("", Texts(screen.Score));
    }

    [Fact]
    public void TheStatusLineAndTheDetailsLine_ShowTheText_TheStatusLineCutTo30Characters()
    {
        var screen = Open();
        var toolbar = new EditorToolbar(screen);
        var panel = new EditorSidePanel(screen, toolbar);
        Assert.Equal("", toolbar.Status().Text);
        Assert.Equal("", panel.BeatText);

        Assert.True(screen.Apply(new SetBeatTextCommand(At(0, 0), "short")).Success);
        Assert.Equal("Text: short", toolbar.Status().Text);
        Assert.Equal("short", panel.BeatText);

        string longText = new('w', 60);
        Assert.True(screen.Apply(new SetBeatTextCommand(At(0, 0), longText)).Success);
        Assert.Equal("Text: " + new string('w', 29) + "…", toolbar.Status().Text);
        Assert.Equal(30, BeatText.Shortened(longText).Length);
        Assert.Equal(longText, panel.BeatText);
    }

    [Fact]
    public void ASplitKeepsTheTextOnTheFirstBeat_AndAJoinKeepsTheFirstBeatsText()
    {
        var score = TwoBarSong();
        Assert.True(new SetBeatTextCommand(At(0, 0), "Keep me").Apply(score).Success);

        Assert.True(new SplitCommand([At(0, 0)]).Apply(score).Success);
        Assert.Equal("bar 1 beat 1: Keep me", Texts(score));

        Assert.True(new JoinCommand([At(0, 0), At(0, 1)]).Apply(score).Success);
        Assert.Equal("bar 1 beat 1: Keep me", Texts(score));
    }

    [Fact]
    public void TheNoteMenu_HasTheTextLine_WithNoKey()
    {
        var note = EditorMenuBar.Menus.First(menu => menu.Title == "Note");

        var line = note.Lines.Single(item => item.Action == EditorAction.BeatText);

        Assert.Equal("Text…", line.Label);
        Assert.Equal("", line.KeyText);
    }
}
