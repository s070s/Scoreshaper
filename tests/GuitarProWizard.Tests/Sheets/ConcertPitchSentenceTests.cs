using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Sheets;
using GuitarProWizard.Tests.Editing;

namespace GuitarProWizard.Tests.Sheets;

public class ConcertPitchSentenceTests
{
    [Theory]
    [InlineData(true, true, true, " Sheets are written at concert pitch (Editor, View menu).")]
    [InlineData(false, true, true, "")]
    [InlineData(true, false, true, "")]
    [InlineData(true, true, false, "")]
    public void TheResultLine_NamesConcertPitchOnlyForSheets(bool concertPitch, bool makeSheets, bool writesSongs, string expected)
    {
        var sheets = new SheetSettings { MakeSheets = makeSheets };

        Assert.Equal(expected, SheetWriter.ConcertPitchSentence(sheets, concertPitch, writesSongs));
    }

    [Fact]
    public void TheWindow_UsesTheSentenceAndMarksAPreview()
    {
        Assert.Contains("SheetWriter.ConcertPitchSentence(", AppSource.File("ViewModels", "SettingsTexts.cs"));
        Assert.Contains("IsPreview = previewOnly", AppSource.File("ViewModels", "MainViewModel.Run.cs"));
    }
}
