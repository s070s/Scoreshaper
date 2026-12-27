using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Root lists with both names of a black key, one sentence for the ticks, the last five time signatures, and Go to taking the next section.</summary>
[Collection(AlphaTabCollection.Name)]
public class RootNamesAndTimeSignaturesTests
{
    private const string RestBars = "\\title \"T\" . \\track \"G\" r.1 | r.1";
    private const string SixBars = "\\title \"T\" . \\track \"G\" :4 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 |";

    private static EditorScreen Open(string alphaTex) => new(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], []));

    [Fact]
    public void EveryRootList_HoldsBothNamesOfABlackKey_AndReadsThemBack()
    {
        Assert.Equal("A#/Bb", PaneHighlight.RootChoices[10]);
        Assert.Equal("D#/Eb", ChordLibraryState.RootChoices[3]);
        Assert.Equal([10, 10, 10], [PaneHighlight.RootOf("A#/Bb"), PaneHighlight.RootOf("A#"), PaneHighlight.RootOf("Bb")]);
        Assert.Equal("A#/Bb Major", new ScaleFit(new ScaleChoice(ScaleCatalog.Find("Major")!, 10), 1, 1).Name);
        Assert.Contains("Select(KeyNames.PitchClassNameBothWays)", AppSource.File("ViewModels", "PianoRollViewModel.Scale.cs"));
    }

    [Theory]
    [InlineData("4 4", "1.1.960", "A beat here is 960 ticks long; a quarter note is 960. The tick goes from 0 to 959.")]
    [InlineData("6 8", "1.1.1440", "A beat here is 1440 ticks long; a quarter note is 960. The tick goes from 0 to 1439.")]
    public void ATickPastTheBeat_SaysHowLongTheBeatAndTheQuarterAre(string signature, string place, string sentence)
    {
        var screen = Open($"\\title \"T\" . \\track \"G\" \\ts {signature} :8 0.6 r r r r r |");
        screen.Selection.SelectSong(screen.Score);
        var tool = EditorTools.Registry.ForId("exact-nudge")!;
        var values = ToolValues.Defaults(tool.Fields).With("unit", "Exact position").With("position", place);

        var result = tool.Run(screen, values);

        Assert.False(result.Success);
        Assert.Equal(sentence, result.Message);
    }

    private static (EditorSidePanel Panel, EditorSettings Settings) PanelOn(EditorScreen screen)
    {
        var settings = new EditorSettings();
        var panel = new EditorSidePanel(screen, new EditorToolbar(screen)) { SettingsSource = () => settings };
        return (panel, settings);
    }

    [Fact]
    public void TheTimeSignatureBox_ListsTheLastFive_NewestFirst()
    {
        var (panel, settings) = PanelOn(Open(RestBars));
        Assert.Empty(panel.Choices(PanelField.TimeSignature));

        foreach (string signature in (string[])["3/4", "5/4", "6/8", "7/8", "2/4", "12/8"])
        {
            Assert.True(panel.Set(PanelField.TimeSignature, signature).Success, signature);
        }

        Assert.Equal(["12/8", "2/4", "7/8", "6/8", "5/4"], settings.RecentTimeSignatures);
        Assert.Equal(settings.RecentTimeSignatures, panel.Choices(PanelField.TimeSignature));
    }

    [Fact]
    public void ASignatureSetAgain_StandsOnceInFront_AndARefusedOneIsNotKept()
    {
        var (panel, settings) = PanelOn(Open(RestBars));

        Assert.True(panel.Set(PanelField.TimeSignature, "3/4").Success);
        Assert.True(panel.Set(PanelField.TimeSignature, "5/4").Success);
        Assert.True(panel.Set(PanelField.TimeSignature, "3/4").Success);
        Assert.False(panel.Set(PanelField.TimeSignature, "33/4").Success);
        Assert.False(panel.Set(PanelField.TimeSignature, "waltz").Success);

        Assert.Equal(["3/4", "5/4"], settings.RecentTimeSignatures);
    }

    [Fact]
    public void TheRecentSignatures_AreNeededInASettingsFile_AndAResetKeepsThem()
    {
        var settings = new WizardSettings();
        Assert.Empty(settings.Editor.RecentTimeSignatures);
        settings.Editor.RecentTimeSignatures = ["7/8"];

        Assert.Equal(["7/8"], SettingsReset.Fresh(settings).Editor.RecentTimeSignatures);

        settings.Editor.RecentTimeSignatures = null!;
        Assert.False(settings.HasAllParts());
    }

    [Fact]
    public void TheWindow_GivesThePanelTheSettings_AndItsListCanBeTypedIn()
    {
        Assert.Contains("SettingsSource = editorSettings", AppSource.File("ViewModels", "EditorViewModel.cs"));
        Assert.Contains("local:TypedList.KeepsTypedText=\"{Binding CanBeTyped}\"", AppSource.File("EditorView.xaml"));
        Assert.Contains("GetBindingExpression(ComboBox.TextProperty)?.UpdateSource();", AppSource.Method(AppSource.File("EditorView.xaml.cs"), "private void OnPanelTypedFocusLost("));
    }

    private static int GoTo(EditorScreen screen, string text)
    {
        var result = EditorGoTo.Run(screen, text);
        Assert.True(result.Success, result.Message);
        return screen.Cursor.Bar;
    }

    private static EditorScreen WithSections(params (int Bar, string Name)[] sections)
    {
        var screen = Open(SixBars);
        foreach (var (bar, name) in sections)
        {
            screen.Score.MasterBars[bar].Section = new Section { Marker = "", Text = name };
        }

        return screen;
    }

    [Fact]
    public void GoTo_TheSameNameAgain_GoesToTheNextOne_ThenFromTheStart()
    {
        var screen = WithSections((2, "Chorus"), (4, "Chorus"), (5, "Outro"));

        Assert.Equal([2, 4, 2], [GoTo(screen, "Chorus"), GoTo(screen, "Chorus"), GoTo(screen, "Chorus")]);
        Assert.Equal([5, 5], [GoTo(screen, "Outro"), GoTo(screen, "Outro")]);
    }

    [Fact]
    public void GoTo_TheWholeName_IgnoresTheSignsAroundIt()
    {
        var screen = WithSections((1, "[Pre-Chorus]"), (3, "[Chorus]"), (5, "Chorus:"));

        Assert.Equal([3, 5, 3], [GoTo(screen, "chorus"), GoTo(screen, "chorus"), GoTo(screen, "chorus")]);
    }
}
