using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Threading;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App;

/// <summary>
/// The text of a notice: the first sentence in bold, and the store address in it becomes a link inside its sentence; no other
/// text is turned into a link. A screen reader is told when the text appears or changes.
/// </summary>
public sealed class NoticeText : TextBlock
{
    public static readonly DependencyProperty MessageProperty = DependencyProperty.Register(
        nameof(Message), typeof(string), typeof(NoticeText), new PropertyMetadata("", OnMessageChanged));

    /// <summary>A change says the same text came again: the screen stays, a screen reader is told once more.</summary>
    public static readonly DependencyProperty RepeatsProperty = DependencyProperty.Register(
        nameof(Repeats), typeof(int), typeof(NoticeText), new PropertyMetadata(0, OnRepeatsChanged));

    public NoticeText()
    {
        TextWrapping = TextWrapping.Wrap;
        AutomationProperties.SetLiveSetting(this, AutomationLiveSetting.Polite);
        Loaded += (_, _) => Announce();
    }

    public string Message
    {
        get => (string)GetValue(MessageProperty);
        set => SetValue(MessageProperty, value);
    }

    public int Repeats
    {
        get => (int)GetValue(RepeatsProperty);
        set => SetValue(RepeatsProperty, value);
    }

    private static void OnRepeatsChanged(DependencyObject sender, DependencyPropertyChangedEventArgs eventArgs) => ((NoticeText)sender).Announce();

    private static void OnMessageChanged(DependencyObject sender, DependencyPropertyChangedEventArgs eventArgs)
    {
        var text = (NoticeText)sender;
        text.ShowMessage();
        text.Announce();
    }

    private void ShowMessage()
    {
        Inlines.Clear();
        int headEnd = FirstSentenceEnd(Message);
        AddText(Message[..headEnd], isBold: true);
        AddText(Message[headEnd..], isBold: false);
    }

    /// <summary>The end of the first sentence: after its full stop, or at the end of its line, or of the whole text.</summary>
    private static int FirstSentenceEnd(string notice)
    {
        int stop = notice.IndexOf(". ", StringComparison.Ordinal);
        int lineEnd = notice.IndexOfAny(['\r', '\n']);
        if (stop >= 0 && (lineEnd < 0 || stop < lineEnd))
        {
            return stop + 1;
        }

        return lineEnd >= 0 ? lineEnd : notice.Length;
    }

    private void AddText(string text, bool isBold)
    {
        int position = 0;
        int found;
        while ((found = text.IndexOf(ProductInfo.StoreLink, position, StringComparison.Ordinal)) >= 0)
        {
            AddRun(new Run(text[position..found]), isBold);
            var link = new Hyperlink(new Run(ProductInfo.StoreLink)) { NavigateUri = new Uri(ProductInfo.StoreLink), ToolTip = "Opens this page in your web browser." };
            link.RequestNavigate += OnLinkClick;
            Inlines.Add(link);
            position = found + ProductInfo.StoreLink.Length;
        }

        AddRun(new Run(text[position..]), isBold);
    }

    private void AddRun(Run run, bool isBold)
    {
        run.FontWeight = isBold ? FontWeights.SemiBold : FontWeights.Normal;
        Inlines.Add(run);
    }

    private static void OnLinkClick(object sender, System.Windows.Navigation.RequestNavigateEventArgs eventArgs)
    {
        eventArgs.Handled = true;
        string problem = HelpTexts.OpenWithWindows(ProductInfo.StoreLink);
        if (problem.Length > 0)
        {
            Dialogs.ShowProblem(problem);
        }
    }

    /// <summary>Tells a screen reader that the text of this live region has changed; it speaks it at the next pause.</summary>
    private void Announce()
    {
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            if (IsVisible)
            {
                UIElementAutomationPeer.CreatePeerForElement(this)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
            }
        });
    }
}
