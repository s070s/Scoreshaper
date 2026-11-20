using GuitarProWizard.Core.Help;

namespace GuitarProWizard.Tests.Help;

public sealed class DialogTextTests
{
    [Fact]
    public void Split_FirstParagraphIsTheTitle_TheRestIsTheBody()
    {
        var (title, body) = DialogText.Split("Move 4 files to the Recycle Bin?\n\nC:\\songs\n\nOther files stay.");

        Assert.Equal("Move 4 files to the Recycle Bin?", title);
        Assert.Equal("C:\\songs\n\nOther files stay.", body);
    }

    [Fact]
    public void Split_LastParagraphThatIsAQuestion_BecomesTheTitle()
    {
        var (title, body) = DialogText.Split("This will write 2,500 files into C:\\out.\n\nContinue?");

        Assert.Equal("Continue?", title);
        Assert.Equal("This will write 2,500 files into C:\\out.", body);
    }

    [Fact]
    public void Split_OneLineWithAQuestionInTheMiddle_SplitsAfterTheQuestion()
    {
        var (title, body) = DialogText.Split("Move 2 identical copies to the Recycle Bin? Kept: Alpha.atex");

        Assert.Equal("Move 2 identical copies to the Recycle Bin?", title);
        Assert.Equal("Kept: Alpha.atex", body);
    }

    [Fact]
    public void Split_OneSentence_IsOnlyATitle()
    {
        var (title, body) = DialogText.Split("Close ScoreShaper?");

        Assert.Equal("Close ScoreShaper?", title);
        Assert.Equal("", body);
    }

    [Fact]
    public void Split_WindowsLineEndings_AreHandled()
    {
        var (title, body) = DialogText.Split("Title line.\r\n\r\nBody line.");

        Assert.Equal("Title line.", title);
        Assert.Equal("Body line.", body);
    }
}
