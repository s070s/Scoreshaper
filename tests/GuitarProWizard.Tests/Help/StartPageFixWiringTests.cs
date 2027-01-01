using System.Xml.Linq;
using GuitarProWizard.Tests.Editing;

namespace GuitarProWizard.Tests.Help;

/// <summary>The App cannot be used by the tests: how the window is wired to these fixes is read from its source.</summary>
public class StartPageFixWiringTests
{
    private static string FrontPage => AppSource.File("ViewModels", "MainViewModel.FrontPage.cs");

    [Fact]
    public void OpeningAllSettings_StopsTheResultsSound_ByTheSameRuleAsAnotherArea()
    {
        Assert.Contains("StopSoundOffTheStartPage();", AppSource.Method(FrontPage, "partial void OnIsSettingsOpenChanged("));
        Assert.Contains("StopSoundOffTheStartPage();", AppSource.Method(FrontPage, "partial void OnSelectedAreaChanged("));
        Assert.Contains("AreaSound.StopsResultsSound(ShowStartArea, PlayingRow is not null)", AppSource.Method(FrontPage, "private void StopSoundOffTheStartPage("));
    }

    [Fact]
    public void NoTable_LosesARowToTheDeleteKey_OrLetsItsColumnsBeMoved()
    {
        var tables = AppSource.XamlFiles().SelectMany(file => file.Document.Descendants().Where(element => element.Name.LocalName == "DataGrid")).ToList();

        Assert.True(tables.Count >= 5);
        Assert.All(tables, table => Assert.True(
            (string?)table.Attribute("CanUserDeleteRows") == "False" || (string?)table.Attribute("IsReadOnly") == "True"));
        Assert.All(tables, table => Assert.Equal("False", (string?)table.Attribute("CanUserReorderColumns")));
    }

    [Fact]
    public void ACutSongNameOfChooseKeys_HasATooltip_AndItsColumnCanBeWidened()
    {
        string window = AppSource.File("MainWindow.xaml");

        Assert.Contains("Header=\"Song\" IsReadOnly=\"True\" Width=\"360\" MinWidth=\"230\"", window);
        Assert.Contains("<TextBlock Text=\"{Binding File}\" TextTrimming=\"CharacterEllipsis\" ToolTip=\"{Binding File}\" />", window);
    }

    [Fact]
    public void TheNotesStrip_TellsWordsAfterAKey_AndNothingWhileThePartPlays()
    {
        string strip = AppSource.File("PartPreview.cs");

        Assert.DoesNotContain("RaisePropertyChangedEvent", AppSource.Method(strip, "private void ShowLineAt("));
        Assert.DoesNotContain("RaiseValueChanged", strip);
        Assert.Contains("RaisePropertyChangedEvent(", AppSource.Method(strip, "        public void SetValue("));
        Assert.Contains("Tell(StripWords.Marked(MarkedBars));", strip);
        Assert.Contains("Tell(Preview.PlaceText(shownSeconds));", strip);
        Assert.Contains("AutomationProperties.ItemStatus=\"{Binding PreviewStatusText}\"", AppSource.File("MainWindow.xaml"));
    }

    [Theory]
    [InlineData("MainWindow.xaml", "Property=\"AutomationProperties.HelpText\" Value=\"{Binding Description}\"")]
    [InlineData("SettingsPageStyles.xaml", "Property=\"AutomationProperties.HelpText\" Value=\"{Binding Meaning}\"")]
    [InlineData("AudioView.xaml", "AutomationProperties.HelpText=\"{x:Static audio:AudioChoice.OneInstrumentText}\"")]
    [InlineData("AudioView.xaml", "AutomationProperties.HelpText=\"{x:Static audio:AudioChoice.ChordsHelpText}\"")]
    [InlineData("AudioView.xaml", "AutomationProperties.HelpText=\"{x:Static audio:AudioChoice.DrumsText}\"")]
    public void TheExplanationOfAChoice_IsGivenToAScreenReader(string file, string wiring)
    {
        Assert.Contains(wiring, AppSource.File(file));
    }

    [Fact]
    public void AFingerScrollsEveryArea_ButTheOnesThatMustNotTakeIt()
    {
        string app = AppSource.File("App.xaml");
        string editor = AppSource.File("EditorView.xaml");

        Assert.Contains("<Style TargetType=\"ScrollViewer\" BasedOn=\"{StaticResource DefaultScrollViewerStyle}\">", app);
        Assert.Contains("<Setter Property=\"PanningMode\" Value=\"VerticalFirst\" />", app);
        Assert.Contains("Focusable=\"False\" PanningMode=\"None\"", AppSource.File("MainWindow.xaml"));
        Assert.Equal(2, editor.Split("PanningMode=\"None\"").Length - 1);
        Assert.Contains("e.Cancel();", AppSource.Method(AppSource.File("BendGraphControl.cs"), "protected override void OnManipulationStarting("));
    }

    [Fact]
    public void BothQuestionsOfARunningJob_AreAskedAsSuch()
    {
        string runSize = AppSource.File("ViewModels", "MainViewModel.RunSize.cs");

        Assert.Equal(2, runSize.Split("isAskedByJob: true").Length - 1);
        Assert.Contains("QuestionKeys.IsIgnored(sinceShown, eventArgs.IsRepeat)", AppSource.File("DialogWindow.xaml.cs"));
        Assert.Contains("IsAskedByJob = isAskedByJob", AppSource.File("Dialogs.cs"));
    }

    [Fact]
    public void TheDoubleClickRule_IsRegisteredOnce_AndTheNoteButtonsIgnoreASecondPress()
    {
        string editor = AppSource.File("EditorView.xaml");

        Assert.Contains("SecondPressGuard.Register();", AppSource.File("App.xaml.cs"));
        Assert.Contains("<Button Content=\"Keep note\" local:SecondPressGuard.IsIgnored=\"True\"", editor);
        Assert.Contains("<Button Content=\"Delete note\" local:SecondPressGuard.IsIgnored=\"True\"", editor);
        Assert.Contains("SavedNotice = AudioChoice.StoppedText;", AppSource.File("ViewModels", "AudioViewModel.Job.cs"));
    }

    [Fact]
    public void TheWindow_HandsUnreadSongsToTheWatcher_AndCallsInLeftOutSongs()
    {
        string watch = AppSource.File("ViewModels", "MainViewModel.Watch.cs");
        string followUp = AppSource.Method(watch, "private void FollowUpWatchGroup(");

        Assert.Contains("FollowUpWatchGroup(session, batch);", watch);
        Assert.Contains("folderWatcher?.TryAgain(", followUp);
        Assert.Contains("waitingSongs.Add(session.SongsLeftOutFor(made));", followUp);
    }
}
