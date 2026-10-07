using System.Windows;

namespace GuitarProWizard.App;

/// <summary>A read-only text (quick start, version history, license, notices, support) with an optional extra button.</summary>
public partial class TextWindow : Window
{
    private readonly Action? extraAction;

    public TextWindow(string title, string text, string extraButtonText = "", Action? extraAction = null)
    {
        InitializeComponent();
        Title = title;
        TextBox.Text = text;
        this.extraAction = extraAction;
        if (extraAction != null)
        {
            ExtraButton.Content = extraButtonText;
            ExtraButton.Visibility = Visibility.Visible;
        }
    }

    private void OnExtraClick(object sender, RoutedEventArgs eventArgs) => extraAction?.Invoke();
}
