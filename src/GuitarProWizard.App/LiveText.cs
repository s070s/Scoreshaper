using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Threading;

namespace GuitarProWizard.App;

/// <summary>
/// Makes a TextBlock a live region: <c>app:LiveText.Announces="True"</c> sets its LiveSetting to Polite and tells a screen reader
/// whenever its text changes or it appears with text (WPF raises no live-region event by itself). For the status and error lines
/// of the Audio area; a notice with a bold first sentence is a NoticeText.
/// </summary>
public static class LiveText
{
    public static readonly DependencyProperty AnnouncesProperty = DependencyProperty.RegisterAttached(
        "Announces", typeof(bool), typeof(LiveText), new PropertyMetadata(false, OnAnnouncesChanged));

    // At most one announcement waits for a line, so a text emptied and set again is spoken once.
    private static readonly DependencyProperty IsWaitingProperty = DependencyProperty.RegisterAttached(
        "IsWaiting", typeof(bool), typeof(LiveText), new PropertyMetadata(false));

    /// <summary>
    /// Says a sentence once more on a line whose text is set in code. A line bound to a view model must not be set from outside, or it loses its
    /// binding: there the view model empties its text and sets it again.
    /// </summary>
    public static void SayAgain(TextBlock block, string sentence)
    {
        block.Text = "";
        block.Text = sentence;
    }

    public static bool GetAnnounces(DependencyObject element) => (bool)element.GetValue(AnnouncesProperty);

    public static void SetAnnounces(DependencyObject element, bool value) => element.SetValue(AnnouncesProperty, value);

    private static void OnAnnouncesChanged(DependencyObject sender, DependencyPropertyChangedEventArgs eventArgs)
    {
        if (sender is not TextBlock block)
        {
            return;
        }

        var textChanges = DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty, typeof(TextBlock));
        if ((bool)eventArgs.NewValue)
        {
            AutomationProperties.SetLiveSetting(block, AutomationLiveSetting.Polite);
            textChanges.AddValueChanged(block, OnTextChanged);
            block.IsVisibleChanged += OnVisibleChanged;
            return;
        }

        AutomationProperties.SetLiveSetting(block, AutomationLiveSetting.Off);
        textChanges.RemoveValueChanged(block, OnTextChanged);
        block.IsVisibleChanged -= OnVisibleChanged;
    }

    private static void OnTextChanged(object? sender, EventArgs eventArgs) => Announce((TextBlock)sender!);

    private static void OnVisibleChanged(object sender, DependencyPropertyChangedEventArgs eventArgs)
    {
        if (eventArgs.NewValue is true)
        {
            Announce((TextBlock)sender);
        }
    }

    private static void Announce(TextBlock block)
    {
        // The binding sets the text after the change that raised this, so the announcement waits until the text is there.
        if ((bool)block.GetValue(IsWaitingProperty))
        {
            return;
        }

        block.SetValue(IsWaitingProperty, true);
        block.Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            block.SetValue(IsWaitingProperty, false);
            if (block.IsVisible && block.Text.Length > 0)
            {
                UIElementAutomationPeer.CreatePeerForElement(block)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
            }
        });
    }
}
