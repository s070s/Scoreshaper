using System.Globalization;
using System.Text;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class EditorGoToTests
{
    private const int Bars = 40;

    private static EditorScreen Open()
    {
        var text = new StringBuilder("\\title \"Long\" . \\track \"Guitar\" :4 ");
        text.Append(string.Join(" | ", Enumerable.Range(0, Bars).Select(_ => "0.6 2.6 3.6 0.6")));
        text.Append(" |");
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(text.ToString()), "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        return screen;
    }

    [Fact]
    public void OneLineView_TakesABarNumber()
    {
        var screen = Open();
        screen.SetLayout(EditorLayout.HorizontalLine);
        screen.Draw().Dispose();
        screen.Selection.SelectSong(screen.Score);

        var result = EditorGoTo.Run(screen, " 12 ");

        Assert.True(result.Success);
        Assert.Equal((11, 0), (screen.Cursor.Bar, screen.Cursor.Beat));
        Assert.True(screen.Selection.IsEmpty);
        Assert.Equal("Bar number", EditorGoTo.Prompt(screen.Layout));
    }

    [Fact]
    public void PageView_TakesAPageNumber_APageIsTheBarsOnScreen_AndShowCursorScrollsThere()
    {
        var screen = Open();
        int perPage = EditorGoTo.BarsPerPage(screen);
        Assert.InRange(perPage, 2, Bars - 1);

        var result = EditorGoTo.Run(screen, "2");

        Assert.True(result.Success);
        Assert.Equal(perPage, screen.Cursor.Bar);
        Assert.True(screen.ShowCursor());
        Assert.Equal(perPage, screen.FirstBar);
        Assert.Equal("Page number", EditorGoTo.Prompt(screen.Layout));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-3")]
    [InlineData("41")]
    [InlineData("two")]
    [InlineData("")]
    [InlineData("1.5")]
    public void OneLineView_RefusesWhatIsNotABarInTheSong_WithAPlainSentence(string text)
    {
        var screen = Open();
        screen.SetLayout(EditorLayout.HorizontalLine);
        screen.Draw().Dispose();
        screen.Cursor.GoToBar(5);

        var result = EditorGoTo.Run(screen, text);

        Assert.False(result.Success);
        Assert.Equal("Write a bar number from 1 to 40.", result.Message);
        Assert.Equal(5, screen.Cursor.Bar);
    }

    [Fact]
    public void PageView_RefusesAPageBeyondTheLastPage_AndSaysHowManyThereAre()
    {
        var screen = Open();
        int pages = (Bars + EditorGoTo.BarsPerPage(screen) - 1) / EditorGoTo.BarsPerPage(screen);

        var result = EditorGoTo.Run(screen, (pages + 1).ToString(CultureInfo.InvariantCulture));

        Assert.False(result.Success);
        Assert.Equal($"Write a page number from 1 to {pages}.", result.Message);
        Assert.True(EditorGoTo.Run(screen, pages.ToString(CultureInfo.InvariantCulture)).Success);
    }

    [Fact]
    public void CtrlG_IsInTheKeyList_AndItsKeyActionAnswersForTheWindow()
    {
        var screen = Open();
        var row = EditorKeys.Find("G", true, false);

        Assert.Equal(EditorAction.GoToBar, row?.Action);
        Assert.Equal("Ctrl+G", EditorKeys.ShortcutOf(EditorAction.GoToBar));
        Assert.True(new EditorKeyActions(screen, new EditorToolbar(screen)).Do(row!, "G").Success);
    }
}
