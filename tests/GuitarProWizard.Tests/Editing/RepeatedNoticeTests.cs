using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A refusal that comes again is spoken again (R6-G06-006), and a refusal goes away when the user moves another way (R6-G06-007).</summary>
public class RepeatedNoticeTests
{
    private const string Refusal = "There is no section after this bar.";

    [Fact]
    public void TheSameRefusalAgain_IsCountedEachTime_AndASuccessIsNot()
    {
        int first = RepeatedNotice.CountAfter(0, "", Refusal, isRefusal: true);
        int second = RepeatedNotice.CountAfter(first, Refusal, Refusal, isRefusal: true);
        int third = RepeatedNotice.CountAfter(second, Refusal, Refusal, isRefusal: true);
        int afterSuccess = RepeatedNotice.CountAfter(third, Refusal, "", isRefusal: false);

        Assert.Equal((0, 1, 2, 2), (first, second, third, afterSuccess));
    }

    [Theory]
    [InlineData("Speed trainer: 80%", "Speed trainer: 90%", false)]
    [InlineData("Speed trainer: 80%", "Speed trainer: 80%", false)]
    [InlineData("There is no bar before this one.", Refusal, true)]
    public void AnotherSentenceOrAStatusText_IsNotCounted(string shown, string written, bool isRefusal)
    {
        Assert.Equal(3, RepeatedNotice.CountAfter(3, shown, written, isRefusal));
    }

    [Fact]
    public void TheEditor_CountsInItsOneLineWriter_AndTheNoticeSpeaksAgain()
    {
        string viewModel = AppSource.File("ViewModels", "EditorViewModel.cs");

        Assert.Contains("RepeatedNotice.CountAfter(MessageRepeats, Message, text, isRefusal: !success)", AppSource.Method(viewModel, "private void ShowResult(string text, bool success)"));
        Assert.Contains("ShowMessage(problem);", viewModel);
        Assert.Contains("<local:NoticeText Message=\"{Binding ShownMessage}\" Repeats=\"{Binding MessageRepeats}\" />", AppSource.File("EditorView.xaml"));
        Assert.Contains("OnRepeatsChanged", AppSource.File("NoticeText.cs"));
    }

    [Theory]
    [InlineData("public void OverviewKey(OverviewMove move)")]
    [InlineData("public void OverviewRelease()")]
    [InlineData("private void GoToTrack(")]
    [InlineData("private void GoToBar()")]
    [InlineData("private void MovePlay(PlayStep step)")]
    public void TheEditor_TakesTheRefusalAway_WhenTheUserMovesAnotherWay(string method)
    {
        string viewModel = AppSource.File("ViewModels", "EditorViewModel.cs");

        Assert.Contains("Message = \"\";", AppSource.Method(viewModel, method));
    }

    [Fact]
    public void TheEditor_TakesTheTrainerLineAwayOnPause()
    {
        string viewModel = AppSource.File("ViewModels", "EditorViewModel.cs");

        Assert.Contains("else if (trainer is not null)", AppSource.Method(viewModel, "private void EndSound(bool backToStart)"));
    }
}
