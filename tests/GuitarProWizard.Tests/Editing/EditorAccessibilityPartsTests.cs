using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Help;

namespace GuitarProWizard.Tests.Editing;

/// <summary>The active track, the pan, the tables and the F6 round without sight or a mouse (R1-U09-011, R1-U09-020, R2-U09-004, R3-U09-005).</summary>
public class EditorAccessibilityPartsTests
{
    [Theory]
    [InlineData(true, "Bass, active track")]
    [InlineData(false, "Bass")]
    public void TheSpokenNameOfATrack_SaysWhenItIsTheActiveOne(bool isActive, string expected) =>
        Assert.Equal(expected, TrackStripWords.SpokenName("Bass", isActive));

    [Theory]
    [InlineData(-38, "Left 38")]
    [InlineData(0, "Centre")]
    [InlineData(38, "Right 38")]
    public void ThePan_IsSaidInFullWords(int pan, string expected) => Assert.Equal(expected, TrackStripWords.Pan(pan));

    [Theory]
    [InlineData("EditorView.xaml", "AutomationProperties.Name=\"{Binding SpokenName}\"")]
    [InlineData("EditorView.xaml", "<Setter TargetName=\"TrackName\" Property=\"FontWeight\" Value=\"SemiBold\" />")]
    [InlineData("EditorView.xaml", "AutomationProperties.ItemStatus=\"{Binding PanWords}\"")]
    [InlineData("PianoRollView.xaml", "AutomationProperties.Name=\"{Binding SpokenName}\"")]
    [InlineData("KitMapWindow.xaml", "KeyboardNavigation.TabNavigation=\"Once\"")]
    [InlineData("SongCheckWindow.xaml", "KeyboardNavigation.TabNavigation=\"Once\"")]
    [InlineData("TempoChangesWindow.xaml", "KeyboardNavigation.TabNavigation=\"Once\"")]
    [InlineData("MainWindow.xaml", "<Setter Property=\"IsTabStop\" Value=\"False\" />\n                      </Style>\n                    </DataGrid.CellStyle>")]
    public void TheWindows_AreWiredForIt(string file, string text) => Assert.Contains(text, AppSource.File(file));

    [Theory]
    [InlineData("([NoticeRows]")]
    [InlineData("([TrackStrip, AudioCard]")]
    [InlineData("([StatusRow]")]
    public void TheF6Round_HasTheNoticesTheAudioCardAndTheStatusLine(string part) =>
        Assert.Contains(part, AppSource.File("EditorView.xaml.cs"));

    [Theory]
    [InlineData("To give every one-bar riff its own number, set this and Longest repeat to 1.")]
    [InlineData("{title} song title (the file name when the song has none)")]
    [InlineData("{pattern} main repeat (P1, P2 ...), empty for music that does not come back")]
    public void TheSettingsHints_TellTheWholeTruth(string words) => Assert.Contains(words, AppSource.File("SettingsPage.xaml"));

    [Fact]
    public void TheWordsOfF6_NameEveryPart_AndNoRowSaysSidePanel()
    {
        Assert.Contains("status line, details panel", AppKeys.EditorPartRows[0].Words);
        Assert.DoesNotContain(AppKeys.Rows(), row => row.Words.Contains("side panel", StringComparison.OrdinalIgnoreCase));
    }
}
