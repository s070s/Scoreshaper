using GuitarProWizard.Core.Help;

namespace GuitarProWizard.Tests.Help;

public sealed class OpenProblemTextTests
{
    [Fact]
    public void For_NoProgramForTheFileType_SaysWhatToDoWithoutThePathOrWindowsMessage()
    {
        string text = OpenProblemText.For(@"C:\songs\Song - 01 - Intro.gp", OpenProblemText.NoAssociationErrorCode);

        Assert.Equal("Windows has no program for .gp files. Use Open in the Editor, or install a program that opens them.", text);
    }

    [Fact]
    public void For_AnotherProblem_SaysWhatToDoWithoutWindowsMessage()
    {
        string text = OpenProblemText.For(@"C:\songs\a.gp", 5);

        Assert.Equal(@"Could not open C:\songs\a.gp. Check that it is still there, then try again.", text);
    }

    [Fact]
    public void For_NoProgramButNoFileEnding_SaysWhatToDoWithoutWindowsMessage()
    {
        string text = OpenProblemText.For(@"C:\songs\readme", OpenProblemText.NoAssociationErrorCode);

        Assert.Equal(@"Could not open C:\songs\readme. Check that it is still there, then try again.", text);
    }
}
