using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>SS-QB6-C08-C04: a plain on/off line says "Remove ..." when every note it would work on has the mark already, in both menus.</summary>
[Collection(AlphaTabCollection.Name)]
public class MarkLineWordsTests
{
    private const string Song = "\\title \"T\" . \\track \"G\" :4 5.6 6.6 7.6 8.6 |";

    private static EditorScreen Open()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(Song), "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        return screen;
    }

    private static Note NoteAt(EditorScreen screen, int beat) => screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[beat].Notes[0];

    private static void SelectNotes(EditorScreen screen, params int[] beats)
    {
        screen.Selection.SelectNote(NoteAt(screen, beats[0]));
        foreach (int beat in beats.Skip(1))
        {
            screen.Selection.ExtendTo(screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[beat], screen.ShownTracks);
        }
    }

    private static string Words(EditorScreen screen, string toolId) => EditorTools.Registry.ForId(toolId)!.MenuLabelFor(screen);

    [Theory]
    [InlineData("palm-mute", "Remove palm mute")]
    [InlineData("let-ring", "Remove let ring")]
    [InlineData("dead-note", "Remove dead note")]
    [InlineData("ghost-note", "Remove ghost note")]
    [InlineData("accent-mark", "Remove accent")]
    [InlineData("heavy-accent-mark", "Remove heavy accent")]
    [InlineData("staccato-mark", "Remove staccato")]
    [InlineData("tenuto-mark", "Remove tenuto")]
    [InlineData("roll-tapping", "Remove tapping")]
    [InlineData("string-number", "Remove circled string number")]
    public void ALineOfAMark_SaysRemoveAfterItSetTheMark_AndItsOwnWordsAgainAfterItTookItOff(string toolId, string remove)
    {
        using var folder = new TempFolder("mark-words");
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values);
        var screen = Open();
        SelectNotes(screen, 0, 1);
        var tool = EditorTools.Registry.ForId(toolId)!;
        string own = tool.MenuLabel;
        Assert.Equal(own, Words(screen, toolId));

        Assert.True(runner.Run(tool, screen).Success);

        SelectNotes(screen, 0, 1);
        Assert.Equal(remove, Words(screen, toolId));

        // Only some of the notes have it: the line would set it.
        SelectNotes(screen, 0, 1, 2);
        Assert.Equal(own, Words(screen, toolId));

        SelectNotes(screen, 0, 1);
        Assert.True(runner.Run(tool, screen).Success);
        SelectNotes(screen, 0, 1);
        Assert.Equal(own, Words(screen, toolId));
    }

    [Fact]
    public void WithNothingSelected_TheLineSaysWhatItWouldDoToTheNoteUnderTheCursor()
    {
        var screen = Open();
        NoteAt(screen, 0).IsPalmMute = true;
        screen.Cursor.GoToBar(0, 0);

        Assert.Equal("Remove palm mute", Words(screen, "palm-mute"));
        Assert.Equal("Palm mute", EditorTools.Registry.ForId("palm-mute")!.MenuLabelFor(screen, takesCursorNote: false));
        screen.Cursor.NextBeat();
        Assert.Equal("Palm mute", Words(screen, "palm-mute"));
    }

    [Fact]
    public void ALineWithoutAnOnOffState_KeepsItsWords()
    {
        var screen = Open();
        SelectNotes(screen, 0, 1);

        Assert.Null(EditorTools.Registry.ForId("fingering")!.HasMarkAlready);
        Assert.Equal("Fingering…", Words(screen, "fingering"));
    }

    [Fact]
    public void TheRightClickMenu_AndTheMenuBar_ShowTheWords()
    {
        using var folder = new TempFolder("mark-menus");
        var screen = Open();
        var toolbar = new EditorToolbar(screen);
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values);
        var menu = new EditorMenu(screen, toolbar, new EditorKeyActions(screen, toolbar), null, runner);
        NoteAt(screen, 0).IsPalmMute = true;
        SelectNotes(screen, 0);

        var technique = menu.Items(MenuTarget.Note).Single(entry => entry.Label == TechniqueMenu.Title);
        var labels = technique.Children!.SelectMany(group => group.Children!).Select(line => line.Label).ToList();

        Assert.Contains("Remove palm mute", labels);
        Assert.DoesNotContain("Palm mute", labels);
        var barLine = EditorMenuBar.Menus.SelectMany(barMenu => barMenu.Lines).First(line => line.Label == "Palm mute");
        Assert.True(EditorMenuBar.HasStateWords(barLine));
        Assert.Contains("line.Header = model.MarkLineLabel(item);", AppSource.File("EditorView.xaml.cs"), StringComparison.Ordinal);
        Assert.Contains("tool.MenuLabelFor(screen, takesCursorNote: !IsRollTheMusicPart)", AppSource.File("ViewModels", "EditorViewModel.Actions.cs"), StringComparison.Ordinal);
    }
}
