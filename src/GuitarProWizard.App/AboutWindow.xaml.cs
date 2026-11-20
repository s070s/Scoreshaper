using System.Reflection;
using System.Windows;
using System.Windows.Documents;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App;

public partial class AboutWindow : Window
{
    public AboutWindow()
    {
        InitializeComponent();
        NameText.Text = ProductInfo.EditionName;
        VersionText.Text = $"Version {Assembly.GetExecutingAssembly().GetName().Version?.ToString(3)}";
        if (ProductInfo.IsDemo)
        {
            ShowDemoLine();
        }
    }

    /// <summary>"This is the free Demo: it saves 10 songs per run. Buy the full version" with the last part as a link.</summary>
    private void ShowDemoLine()
    {
        var buyLink = new Hyperlink(new Run("Buy the full version")) { NavigateUri = new Uri(ProductInfo.StoreLink), ToolTip = ProductInfo.BuyTooltip };
        buyLink.RequestNavigate += (sender, eventArgs) =>
        {
            eventArgs.Handled = true;
            OpenInBrowser(ProductInfo.StoreLink);
        };
        DemoLine.Inlines.Add(new Run($"This is the free Demo: it saves {ProductInfo.DemoSongsPerRun} songs per run. "));
        DemoLine.Inlines.Add(buyLink);
        DemoLine.Visibility = Visibility.Visible;
    }

    private void OnProductPageClick(object sender, RoutedEventArgs eventArgs) => OpenInBrowser(HelpTexts.GumroadPage);

    private void OnSupportClick(object sender, RoutedEventArgs eventArgs) => SupportPage.Show();

    private static void OpenInBrowser(string address)
    {
        string problem = HelpTexts.OpenWithWindows(address);
        if (problem.Length > 0)
        {
            Dialogs.ShowProblem(problem);
        }
    }
}
