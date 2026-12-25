using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Menus and tooltips show a changed key at once (SS-QB-C14-B18).</summary>
[Collection(LiveKeysCollection.Name)]
public class LiveKeyTextTests
{
    [Fact]
    public void AfterTheKeysChange_TheTextGivesTheNewKey_AndSaysThatItChanged()
    {
        var tooltip = LiveKeyText.For("Print the song", EditorAction.Print);
        var gesture = LiveKeyText.For("", EditorAction.Print);
        Assert.Equal("Print the song (Ctrl+P)", tooltip.Value);
        var changes = new List<string?>();
        tooltip.PropertyChanged += (_, change) => changes.Add(change.PropertyName);
        try
        {
            EditorKeys.UseOverrides(new Dictionary<string, string> { ["Print"] = "Alt+X" });

            Assert.Equal("Print the song (Alt+X)", tooltip.Value);
            Assert.Equal("Alt+X", gesture.Value);
            Assert.Equal([nameof(LiveKeyText.Value)], changes);
        }
        finally
        {
            EditorKeys.UseOverrides(new Dictionary<string, string>());
        }

        Assert.Equal("Print the song (Ctrl+P)", tooltip.Value);
    }

    [Fact]
    public void TheSameTextAndAction_IsOneObject() =>
        Assert.Same(LiveKeyText.For("Print the song", EditorAction.Print), LiveKeyText.For("Print the song", EditorAction.Print));

    [Fact]
    public void ThePage_BindsTheKeyWords_AndAMenuReadsItsKeyWhenItOpens()
    {
        Assert.Contains("LiveKeyText.For(", AppSource.File("KeyTextExtension.cs"));
        Assert.Contains("line.InputGestureText = item.KeyText;", AppSource.Method(AppSource.File("EditorView.xaml.cs"), "private void RefreshMenuBar("));
        Assert.DoesNotMatch(@"x:Static vm:EditorViewModel\.(Save|Play|Stop|Loop|Metronome|CountIn)ToolTip", AppSource.File("EditorView.xaml"));
        Assert.DoesNotContain("{Binding NextToCheckToolTip}", AppSource.File("EditorView.xaml"));
        Assert.Contains("EditorKeys.KeysChanged +=", AppSource.File("ViewModels", "EditorViewModel.cs"));
        Assert.Contains("EditorKeys.KeysChanged +=", AppSource.File("ViewModels", "PianoRollViewModel.cs"));
    }
}
