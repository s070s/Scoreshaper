using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A press holds the message line and the point pressed; the scroll bars follow every drawing; a hidden score is not drawn.</summary>
[Collection(AlphaTabCollection.Name)]
public class PressAndScoreViewTests
{
    private const string Refusal = "A fret goes from 0 to 24.";

    private static EditorScreen Open(string alphaTex, int width = 1200)
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], []));
        screen.SetViewport(width, 600, 1);
        return screen;
    }

    private static string Bars(int count) => "\\title \"T\" . " + string.Join(" | ", Enumerable.Repeat(":4 0.6 r r r", count)) + " |";

    [Fact]
    public void AMessageThatStoodBeforeThePress_StaysUntilTheRelease_AndTheClickTakesIt()
    {
        var held = new HeldMessage();
        held.Press("Old line.");

        Assert.True(held.ClickTakesLineAway);
        Assert.Equal("Old line.", held.Shown(""));
        held.Release();
        Assert.Equal("", held.Shown(""));
    }

    [Theory]
    [InlineData("Old line.")]
    [InlineData(Refusal)]
    public void AMessageWrittenDuringThePress_AppearsAtTheRelease(string before)
    {
        var held = new HeldMessage();
        held.Press(before);
        held.Written(Refusal);

        Assert.False(held.ClickTakesLineAway);
        Assert.Equal(before, held.Shown(Refusal));
        held.Release();
        Assert.Equal(Refusal, held.Shown(Refusal));
    }

    [Fact]
    public void APressWithoutAMessage_ChangesNothing()
    {
        var held = new HeldMessage();
        held.Press("");
        held.Written("");

        Assert.Equal("", held.Shown(""));
        Assert.True(held.ClickTakesLineAway);
    }

    [Fact]
    public void TheSecondPressOfADoubleClick_CountsWhereTheFirstWas_WhenTheAreaHasSlid()
    {
        var spot = new PressedSpot();
        spot.Press((100, 80), (10, 200), isRepeat: false);
        spot.Release();

        // The area went up by 50: the same window point is 50 lower in it.
        Assert.Equal((100, 80), spot.Press((100, 130), (10, 150), isRepeat: true));
        Assert.Equal((103, 80), spot.At((103, 130)));
        spot.Release();
        Assert.Equal((100, 130), spot.At((100, 130)));
        Assert.Equal((120, 130), spot.Press((120, 130), (10, 150), isRepeat: false));
    }

    [Fact]
    public void ADragStarts_OnlyWhenThePointerMovedInTheWindow()
    {
        var spot = new PressedSpot();
        spot.Press((100, 80), (10, 200), isRepeat: false);

        Assert.False(spot.HasMoved((100, 130), (10, 150)));
        Assert.True(spot.HasMoved((105, 130), (10, 150)));
        Assert.True(spot.HasMoved((100, 130), (10, 150)));
    }

    [Fact]
    public void TheEditor_HoldsTheLineAndThePressedPoint()
    {
        string view = AppSource.File("EditorView.xaml.cs");
        string viewModel = AppSource.File("ViewModels", "EditorViewModel.cs");

        Assert.Contains("Model?.HoldMessageLine();", AppSource.Method(view, "private void OnEditorMouseDown("));
        Assert.Contains("Model?.LetMessageLineGo();", AppSource.Method(view, "private void OnEditorMouseUp("));
        Assert.Contains("PreviewMouseMove += OnEditorMouseMove;", view);
        Assert.Contains("LostMouseCapture += OnEditorLostCapture;", view);
        Assert.Contains("musicPress.Press(", AppSource.Method(view, "private void OnMusicClick("));
        Assert.Contains("musicPress.HasMoved(", AppSource.Method(view, "private void OnMusicMove("));
        Assert.Contains("overviewPress.Press(", AppSource.Method(view, "private void OnOverviewPress("));
        Assert.Contains("surfacePress.Press(", AppSource.Method(AppSource.File("PianoRollView.xaml.cs"), "private void OnSurfaceMouseDown("));
        Assert.Contains("heldMessage.ClickTakesLineAway", AppSource.Method(viewModel, "public void ClickAt("));
        Assert.Contains("Kind=\"{Binding ShownMessageKind}\"", AppSource.File("EditorView.xaml"));
    }

    [Fact]
    public void TheScrollRange_FollowsInsertDeleteAndUndo()
    {
        var screen = Open(Bars(8));
        using var first = screen.Draw();

        Assert.True(screen.Apply(new InsertBarsCommand(1, 50)).Success);
        using var longer = screen.Draw();
        Assert.Equal(57, screen.ScrollRange.LastBar);
        Assert.True(screen.Apply(new DeleteBarsCommand(1, 3)).Success);
        using var shorter = screen.Draw();
        Assert.Equal(54, screen.ScrollRange.LastBar);
        Assert.True(screen.Undo().Success);
        Assert.True(screen.Undo().Success);
        using var back = screen.Draw();
        Assert.Equal(7, screen.ScrollRange.LastBar);
        Assert.Equal(screen.BarsInView, screen.ScrollRange.BarsInView);
        Assert.Equal(0, screen.ScrollRange.SidePixels);
    }

    [Fact]
    public void TheScrollRange_GoesSideways_WhenABarIsWiderThanTheArea()
    {
        var screen = Open("\\title \"T\" . :16 0.6 0.6 0.6 0.6 0.6 0.6 0.6 0.6 0.6 0.6 0.6 0.6 0.6 0.6 0.6 0.6 |", width: 150);
        using var frame = screen.Draw();

        Assert.True(screen.ScrollRange.SidePixels > 0);
    }

    [Fact]
    public void AHiddenScore_AsksForNoDrawing_UntilItShowsAgain()
    {
        var screen = Open(Bars(4));
        using var first = screen.Draw();
        screen.SetEditOneVoice(true);
        screen.IsScoreHidden = true;

        Assert.True(screen.ChooseVoice(2).Success);
        Assert.False(screen.IsRedrawDue);
        screen.IsScoreHidden = false;
        Assert.True(screen.IsRedrawDue);
        using var shown = screen.Draw();
        Assert.False(screen.IsRedrawDue);
    }

    [Fact]
    public void AnEditOfAHiddenScore_IsInTheNextDrawing()
    {
        var screen = Open(Bars(4));
        using var first = screen.Draw();
        screen.IsScoreHidden = true;
        Assert.True(screen.Apply(new InsertBarsCommand(1, 2)).Success);

        screen.IsScoreHidden = false;
        using var shown = screen.Draw();
        Assert.Equal(5, screen.ScrollRange.LastBar);
        Assert.False(first.Bytes.SequenceEqual(shown.Bytes));
    }

    [Fact]
    public void TheEditor_DrawsNoScoreWhileOnlyTheRollShows()
    {
        string viewModel = AppSource.File("ViewModels", "EditorViewModel.cs");
        string pianoRoll = AppSource.File("ViewModels", "EditorViewModel.PianoRoll.cs");

        Assert.Contains("if (ShowsScore)", AppSource.Method(viewModel, "private void ShowFrame()"));
        Assert.Contains("UpdateScrollBars();", AppSource.Method(viewModel, "private void ShowFrame()"));
        Assert.Contains("ShowsScore && screen?.Settle() == true", AppSource.Method(viewModel, "private void SettleWindow()"));
        Assert.Contains("if (!ShowsScore)", AppSource.Method(viewModel, "private void OnPlayTick("));
        Assert.Contains("screen.IsScoreHidden = !ShowsScore;", viewModel);
        Assert.Contains("screen.IsScoreHidden = !ShowsScore;", pianoRoll);
        Assert.Contains("Redraw();", AppSource.Method(pianoRoll, "private void ShowScoreAgain()"));
    }
}
