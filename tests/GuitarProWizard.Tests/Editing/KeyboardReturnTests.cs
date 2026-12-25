using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Who gets the keyboard when the Editor or a song is shown, and when All settings or Choose keys closes (SS-QB-C14-B20).</summary>
public class KeyboardReturnTests
{
    [Theory]
    [InlineData(KeyboardAt.Nothing, true, PageKeyboard.Music)]
    [InlineData(KeyboardAt.Elsewhere, true, PageKeyboard.Music)]
    [InlineData(KeyboardAt.Nothing, false, PageKeyboard.OpenSongButton)]
    [InlineData(KeyboardAt.Elsewhere, false, PageKeyboard.OpenSongButton)]
    [InlineData(KeyboardAt.EditorPage, true, PageKeyboard.Stays)]
    [InlineData(KeyboardAt.FilesList, true, PageKeyboard.Stays)]
    [InlineData(KeyboardAt.RailByKeys, true, PageKeyboard.Stays)]
    [InlineData(KeyboardAt.OnTop, true, PageKeyboard.Stays)]
    public void AKeyboardThatWasLost_GoesToTheMusic_OrToOpenSong(KeyboardAt at, bool hasSong, PageKeyboard expected) =>
        Assert.Equal(expected, KeyboardReturn.AfterShown(at, hasSong));

    [Theory]
    [InlineData(false, true, ReturnKeyboard.Remembered)]
    [InlineData(false, false, ReturnKeyboard.Fallback)]
    [InlineData(true, true, ReturnKeyboard.Stays)]
    [InlineData(true, false, ReturnKeyboard.Stays)]
    public void AClosedPage_GivesTheKeyboardBack_UnlessAnAreaWasChosen(bool closedForArea, bool isRememberedShown, ReturnKeyboard expected) =>
        Assert.Equal(expected, KeyboardReturn.AfterClosed(closedForArea, isRememberedShown));

    [Fact]
    public void TheEditorView_AsksTheRule_ForThePage_ForASong_AndAfterOkOfTheSaveNotice()
    {
        string view = AppSource.File("EditorView.xaml.cs");

        Assert.Contains("GiveKeyboardToPageLater();", AppSource.Method(view, "private async void OnVisibleChanged("));
        Assert.Contains("GiveKeyboardToPageLater();", AppSource.Method(view, "private void OnEditorPropertyChanged("));
        Assert.Contains("GiveKeyboardToPageLater();", AppSource.Method(view, "private void OnEditorButtonClick("));
        Assert.Contains("KeyboardReturn.AfterShown(", view);
        Assert.Contains("x:Name=\"DismissSaveNoticeButton\"", AppSource.File("EditorView.xaml"));
    }

    [Fact]
    public void TheWindow_RemembersTheKeyboard_ForSettingsAndForChooseKeys()
    {
        string window = AppSource.File("MainWindow.xaml.cs");

        Assert.Contains("settingsKeyboard.Remember();", window);
        Assert.Contains("viewModel.IsChoosingArea", window);
        Assert.Contains("keysViewKeyboard.Remember();", window);
        Assert.Contains("IsChoosingArea = true;", AppSource.Method(AppSource.File("ViewModels", "MainViewModel.FrontPage.cs"), "private void ShowArea("));
        Assert.Contains("KeyboardReturn.AfterClosed(", AppSource.File("ReturnPlace.cs"));
    }
}
