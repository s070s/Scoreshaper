using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>The music follows a cursor that a button or a window moved (SS-QB6-C13-B01).</summary>
[Collection(AlphaTabCollection.Name)]
public class CursorFollowTests
{
    private static EditorScreen Open(int bars)
    {
        string music = string.Concat(Enumerable.Repeat(":4 3.6 3.6 3.6 3.6 | ", bars));
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex("\\title \"F\" . " + music), "", SongPlace.New, [], []));
        screen.SetViewport(700, 250, 1);
        screen.Draw().Dispose();
        return screen;
    }

    [Fact]
    public void RestAfterRest_TheCursorsBarStaysOnTheScreen()
    {
        using var screen = Open(24);
        var toolbar = new EditorToolbar(screen);

        for (int press = 0; press < 80; press++)
        {
            var before = screen.Cursor.Place;
            Assert.True(toolbar.Rest().Success);
            screen.ShowCursorIfMoved(before);
            screen.Draw().Dispose();

            Assert.InRange(screen.Cursor.Bar, screen.Placed[0].Line.FirstBar, screen.Placed[^1].Line.LastBar);
        }
    }

    [Fact]
    public void AButtonThatLeavesTheCursorAlone_DoesNotJumpBackToIt()
    {
        using var screen = Open(24);
        screen.ScrollLines(3);
        screen.Draw().Dispose();
        int firstBar = screen.FirstBar;

        Assert.False(screen.ShowCursorIfMoved(screen.Cursor.Place));

        Assert.Equal(firstBar, screen.FirstBar);
    }

    [Theory]
    [InlineData("true", 1)]
    [InlineData("false", 0)]
    public void ChordName_GoingOnToTheNextBeat_TellsTheViewThatTheCursorMoved(string next, int calls)
    {
        using var folder = new TempFolder("cursorfollow");
        using var screen = Open(8);
        screen.Cursor.GoToBar(7);
        var typed = new Queue<string?>(["C", null]);
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request =>
            typed.Dequeue() is { } name ? request.Values.With("name", name).With("next", next) : null);
        int moved = 0;
        runner.CursorMoved = () => moved++;

        Assert.True(runner.Run(EditorTools.Registry.ForAction(EditorAction.ChordName)!, screen).Success);

        Assert.Equal(calls, moved);
    }

    private static string AppFile(params string[] names)
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "GuitarProWizard.sln")))
        {
            folder = folder.Parent;
        }

        Assert.NotNull(folder);
        return File.ReadAllText(Path.Combine([folder.FullName, "src", "GuitarProWizard.App", .. names])).ReplaceLineEndings("\n");
    }

    [Fact]
    public void TheViewModel_ShowsTheCursorAfterAButtonAWindowAndACheckStep()
    {
        string viewModel = AppFile("ViewModels", "EditorViewModel.cs");
        string review = AppFile("ViewModels", "EditorViewModel.Review.cs");

        Assert.Contains("screen?.ShowCursorIfMoved(cursorBefore)", viewModel);
        Assert.Contains("toolRunner.CursorMoved =", viewModel);
        Assert.Contains("!isPaging && screen.ShowCursor()", viewModel);
        Assert.Contains("screen.ShowCursor();\n            Redraw();", review);
    }
}
