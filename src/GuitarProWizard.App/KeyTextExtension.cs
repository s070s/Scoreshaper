using System.Windows.Data;
using System.Windows.Markup;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Help;

namespace GuitarProWizard.App;

/// <summary>
/// The key of an action for XAML, taken from AppKeys (main window) or EditorKeys (Editor), so the text and the key cannot drift apart.
/// With Text it gives a tooltip that ends with the key: ToolTip="{local:KeyText Text='Play', App=PlayOrStop}" is "Play (Space)".
/// Without Text it gives the key alone, for a menu item: InputGestureText="{local:KeyText Editor=RenameSong}" is "F2".
/// An Editor key can be changed by the person, so its text is bound and follows the change.
/// </summary>
public sealed class KeyTextExtension : MarkupExtension
{
    public string Text { get; set; } = "";

    public AppKeyAction? App { get; set; }

    public EditorAction? Editor { get; set; }

    public override object ProvideValue(IServiceProvider serviceProvider)
    {
        if (Editor is { } editorAction)
        {
            var live = new Binding(nameof(LiveKeyText.Value)) { Source = LiveKeyText.For(Text, editorAction), Mode = BindingMode.OneWay };
            return live.ProvideValue(serviceProvider);
        }

        string key = KeyCaption();
        return key.Length == 0 ? Text : Text.Length == 0 ? key : $"{Text} ({key})";
    }

    private string KeyCaption()
    {
        if (App is { } appAction)
        {
            return AppKeys.CaptionOf(appAction);
        }

        throw new InvalidOperationException("KeyText needs App or Editor.");
    }
}
