using System.Reflection;
using System.Runtime.InteropServices;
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
        try
        {
            Clipboard.SetText(HelpTexts.SupportDetails());
        }
        catch (COMException)
        {
            // Another program is holding the clipboard.
            Dialogs.ShowProblem("Could not copy; select the text in Help > Support instead.");
            return;
        }

        Dialogs.ShowMessage("The support details are copied. Paste them into your message to the store page.");
    }
}
