using GuitarProWizard.Core.Help;

namespace GuitarProWizard.Tests.Help;

public sealed class OpenProblemTextTests
{
    [Fact]
    public void For_NoProgramForTheFileType_SaysWhatToDoWithoutThePathOrWindowsMessage()
    {
        string text = OpenProblemText.For(@"C:\songs\Song - 01 - Intro.gp", OpenProblemText.NoAssociationErrorCode, "No application is associated with the specified file for this operation.");

        Assert.Equal("Windows has no program for .gp files. Use Open in the Editor, or install a program that opens them.", text);
    }

    [Fact]
    public void For_AnotherProblem_KeepsTheTargetAndWindowsMessage()
    {
        string text = OpenProblemText.For(@"C:\songs\a.gp", 5, "Access is denied.");

        Assert.Equal(@"Could not open C:\songs\a.gp: Access is denied.", text);
    }

    [Fact]
    public void For_NoProgramButNoFileEnding_KeepsTheTargetAndWindowsMessage()
    {
        string text = OpenProblemText.For(@"C:\songs\readme", OpenProblemText.NoAssociationErrorCode, "No application.");

        Assert.Equal(@"Could not open C:\songs\readme: No application.", text);
    }
}
