using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>
/// A new bar (Right arrow past the end and typing, Insert bar, Insert bar after, a new song) shows at once with its typed notes, and the view
/// follows the cursor. Each step runs as the Editor window runs it: a key that scrolls to the cursor draws once, any other change draws the
/// changed lines and the window is settled when it is idle.
/// </summary>
public class EditorNewBarViewTests
{
    private const int AreaWidth = 1100;
    private const int AreaHeight = 700;
    private const string ThreeBars = "\\title \"T\" . \\track \"Guitar\" :4 3.6 3.6 3.6 3.6 | 2.6 2.6 2.6 2.6 | 0.6 0.6 0.6 0.6 |";

    public static TheoryData<EditorLayout> Layouts => new() { EditorLayout.Page, EditorLayout.HorizontalLine };

    private static EditorScreen Open(EditorSong song, EditorLayout layout)
    {
        var screen = new EditorScreen(song);
        screen.SetViewport(AreaWidth, AreaHeight, 1);
        screen.SetLayout(layout);
        screen.Draw().Dispose();
        return screen;
    }

    private static EditorScreen OpenThreeBars(EditorLayout layout) =>
        Open(new EditorSong(TestSongs.FromAlphaTex(ThreeBars), "", SongPlace.New, [], []), layout);

    private static EditorScreen OpenNewSong(EditorLayout layout) => Open(EditorSongs.CreateEmpty("Untitled").Song!, layout);

    /// <summary>A key as the window's PressKey runs it.</summary>
    private static void Press(EditorScreen screen, string keyName, bool ctrl = false)
    {
        var keys = new EditorKeyActions(screen, new EditorToolbar(screen));
        var key = EditorKeys.Find(keyName, ctrl, false)!;
        var result = keys.Do(key, keyName);
        Assert.True(result.Success, result.Message);
        if (screen.ShowCursor())
        {
            screen.Draw().Dispose();
            return;
        }

        Show(screen);
    }

    /// <summary>A change made through the menu or a command, as the window's Finished runs it: the frame, then the idle settle.</summary>
    private static void Change(EditorScreen screen, IEditCommand command)
    {
        Assert.True(screen.Apply(command).Success);
        Show(screen);
    }

    private static void Show(EditorScreen screen)
    {
        screen.Draw().Dispose();
        if (screen.Settle())
        {
            screen.Draw().Dispose();
        }
    }

    private static void AssertShowsNewBarAndCursor(EditorScreen screen)
    {
        int lastBar = screen.Score.MasterBars.Count - 1;
        int cursorBar = Math.Min(screen.Cursor.Bar, lastBar);
        Assert.Equal(lastBar, screen.Placed[^1].Line.LastBar);
        Assert.InRange(cursorBar, screen.Placed[0].Line.FirstBar, screen.Placed[^1].Line.LastBar);
    }

    private static void TypeNotes(EditorScreen screen)
    {
        Press(screen, "D5");
        AssertShowsNewBarAndCursor(screen);
        Press(screen, "Left");
        AssertShowsNewBarAndCursor(screen);
        Press(screen, "Right");
        AssertShowsNewBarAndCursor(screen);
        Press(screen, "D7");
        AssertShowsNewBarAndCursor(screen);
    }

    private static bool HasNote(EditorScreen screen, int bar) =>
        screen.Score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats.Any(beat => beat.Notes.Count > 0);

    [Theory]
    [MemberData(nameof(Layouts))]
    public void RightPastTheEnd_ThenTyping_ShowsTheNewBarWithItsNote(EditorLayout layout)
    {
        using var screen = OpenThreeBars(layout);
        screen.Cursor.GoToBar(2);
        screen.Cursor.BarEnd();

        Press(screen, "Right");
        Assert.True(screen.Cursor.IsAtEnd);
        TypeNotes(screen);

        Assert.Equal(4, screen.Score.MasterBars.Count);
        Assert.True(HasNote(screen, 3));
    }

    [Theory]
    [MemberData(nameof(Layouts))]
    public void InsertBarAfterTheLastBar_ThenArrowsAndTyping_ShowsTheNewBarWithItsNote(EditorLayout layout)
    {
        using var screen = OpenThreeBars(layout);
        screen.Cursor.GoToBar(2);

        Change(screen, new InsertBarsCommand(3, 1));
        AssertShowsNewBarAndCursor(screen);
        Press(screen, "Right");
        Press(screen, "Right");
        Press(screen, "Right");
        Press(screen, "Right");
        Assert.Equal(3, screen.Cursor.Bar);
        TypeNotes(screen);

        Assert.Equal(4, screen.Score.MasterBars.Count);
        Assert.True(HasNote(screen, 3));
    }

    [Theory]
    [MemberData(nameof(Layouts))]
    public void InsertBarBeforeTheLastBar_ThenArrowsAndTyping_ShowsTheNewBarWithItsNote(EditorLayout layout)
    {
        using var screen = OpenThreeBars(layout);
        screen.Cursor.GoToBar(2);

        Change(screen, new InsertBarsCommand(2, 1));
        AssertShowsNewBarAndCursor(screen);
        Press(screen, "Left");
        Assert.Equal(1, screen.Cursor.Bar);
        Press(screen, "Right");
        Assert.Equal(2, screen.Cursor.Bar);
        TypeNotes(screen);

        Assert.True(HasNote(screen, 2));
    }

    [Theory]
    [MemberData(nameof(Layouts))]
    public void NewSong_RightPastTheEndAndTyping_ShowsTheSecondBarWithItsNote(EditorLayout layout)
    {
        using var screen = OpenNewSong(layout);

        Press(screen, "Right");
        Assert.True(screen.Cursor.IsAtEnd);
        TypeNotes(screen);

        Assert.Equal(2, screen.Score.MasterBars.Count);
        Assert.True(HasNote(screen, 1));
    }

    [Theory]
    [MemberData(nameof(Layouts))]
    public void NewSong_InsertBarAfter_ThenArrowsAndTyping_ShowsTheNewBarWithItsNote(EditorLayout layout)
    {
        using var screen = OpenNewSong(layout);

        Change(screen, new InsertBarsCommand(1, 1));
        AssertShowsNewBarAndCursor(screen);
        Press(screen, "Right");
        Assert.Equal(1, screen.Cursor.Bar);
        TypeNotes(screen);

        Assert.True(HasNote(screen, 1));
    }
}
