using System.Reflection;
using System.Windows;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App;

public partial class AboutWindow : Window
{
    public AboutWindow()
    {
        InitializeComponent();
        NameText.Text = ProductInfo.EditionName;
        VersionText.Text = $"Version {Assembly.GetExecutingAssembly().GetName().Version?.ToString(3)}";
    }

    private void OnCopyClick(object sender, RoutedEventArgs eventArgs)
    {
        Clipboard.SetText(HelpTexts.SupportDetails());
        Dialogs.ShowMessage("The support details are copied. Paste them into your message to the store page.");
    }
}
