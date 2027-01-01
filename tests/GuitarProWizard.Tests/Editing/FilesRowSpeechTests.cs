using GuitarProWizard.Core.Library;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A song of the files panel: its menu opens with the keyboard, and a screen reader hears that it is pinned or has notes to check (R1-U09-007).</summary>
public class FilesRowSpeechTests
{
    [Theory]
    [InlineData(false, "", "Waltz.gp")]
    [InlineData(true, "", "Waltz.gp, pinned")]
    [InlineData(false, "12 to check", "Waltz.gp, 12 to check")]
    [InlineData(true, "12 to check", "Waltz.gp, pinned, 12 to check")]
    public void TheSpokenName_HoldsBothStates(bool isPinned, string toCheck, string expected)
    {
        Assert.Equal(expected, FilesRowText.Spoken("Waltz.gp", isPinned, toCheck));
    }

    [Fact]
    public void TheRow_IsNamedBySpokenName_WhichGroupsKeepPlain()
    {
        string rows = AppSource.File("ViewModels", "FileNodes.cs");

        Assert.Contains("Property=\"AutomationProperties.Name\" Value=\"{Binding SpokenName}\"", AppSource.File("EditorView.xaml"));
        Assert.Contains("public override string SpokenName => Name;", rows);
        Assert.Contains("FilesRowText.Spoken(Name, IsPinned, ToCheckText, FolderHint)", rows);
        Assert.Equal(3, rows.Split("[NotifyPropertyChangedFor(nameof(SpokenName))]").Length - 1);
    }

    [Fact]
    public void TheMenuOfASong_HangsOnTheTreeRow_WhichHasTheKeyboard()
    {
        string view = AppSource.File("EditorView.xaml");
        int template = view.IndexOf("<DataTemplate DataType=\"{x:Type vm:SongEntry}\">", StringComparison.Ordinal);

        Assert.DoesNotContain("ContextMenu", view[template..view.IndexOf("</DataTemplate>", template, StringComparison.Ordinal)]);
        Assert.Contains("<DataTrigger Binding=\"{Binding IsSong}\" Value=\"True\">", view);
        Assert.Contains("<Setter Property=\"ContextMenu\" Value=\"{StaticResource SongMenu}\" />", view);
    }
}
