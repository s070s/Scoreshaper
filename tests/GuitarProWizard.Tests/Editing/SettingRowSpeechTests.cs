using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Tests.Editing;

/// <summary>R1-C18-005: a screen reader gets a settings row's description, the reason it is greyed and the error.</summary>
public class SettingRowSpeechTests
{
    [Theory]
    [InlineData("Wrong.", "Greyed.", "Explains.", "Wrong.")]
    [InlineData("", "Greyed.", "Explains.", "Greyed.")]
    [InlineData("", "", "Explains.", "Explains.")]
    [InlineData(null, null, null, "")]
    public void TheHelpText_IsTheErrorElseTheReasonElseTheDescription(string? error, string? reason, string? description, string expected)
    {
        Assert.Equal(expected, SettingRowHelp.Of(error, reason, description));
    }

    [Fact]
    public void TheRow_GivesItsControlTheHelpText_AndSaysANewError()
    {
        string code = AppSource.File("SettingRow.cs");

        Assert.Contains("AutomationProperties.SetHelpText(control, SettingRowHelp.Of(Error, Reason, Description));", code);
        Assert.Contains("RaiseNotificationEvent(", code);
        Assert.Contains("LogicalTreeHelper.GetChildren(", code);
    }
}
