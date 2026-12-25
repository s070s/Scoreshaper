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
/// of the Audio area and of every
/// line with the ErrorText style; a notice with a bold first sentence is a NoticeText.
/// </summary>
public static class LiveText
{
    public static readonly DependencyProperty AnnouncesProperty = DependencyProperty.RegisterAttached(
        "Announces", typeof(bool), typeof(LiveText), new PropertyMetadata(false, OnAnnouncesChanged));

    /// <summary>The bound text of a line made of several runs: such a line's Text stays empty, so this is watched in its place.</summary>
    public static readonly DependencyProperty WatchedProperty = DependencyProperty.RegisterAttached(
        "Watched", typeof(string), typeof(LiveText), new PropertyMetadata("", OnWatchedChanged));

    // At most one announcement waits for a line, so a text emptied and set again is spoken once.
    private static readonly DependencyProperty IsWaitingProperty = DependencyProperty.RegisterAttached(
        "IsWaiting", typeof(bool), typeof(LiveText), new PropertyMetadata(false));

    private static readonly DependencyPropertyDescriptor TextChanges = DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty, typeof(TextBlock));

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

    public static string GetWatched(DependencyObject element) => (string)element.GetValue(WatchedProperty);

    public static void SetWatched(DependencyObject element, string value) => element.SetValue(WatchedProperty, value);

    private static void OnWatchedChanged(DependencyObject sender, DependencyPropertyChangedEventArgs eventArgs)
    {
        if (sender is TextBlock { IsLoaded: true } block && GetAnnounces(block))
        {
            Announce(block);
        }
    }

    private static void OnAnnouncesChanged(DependencyObject sender, DependencyPropertyChangedEventArgs eventArgs)
    {
        if (sender is not TextBlock block)
        {
            return;
        }

        if ((bool)eventArgs.NewValue)
        {
            AutomationProperties.SetLiveSetting(block, AutomationLiveSetting.Polite);
            block.Loaded += OnLoaded;
            block.Unloaded += OnUnloaded;
            block.IsVisibleChanged += OnVisibleChanged;
            if (block.IsLoaded)
            {
                Watch(block);
            }

            return;
        }

        AutomationProperties.SetLiveSetting(block, AutomationLiveSetting.Off);
        block.Loaded -= OnLoaded;
        block.Unloaded -= OnUnloaded;
        block.IsVisibleChanged -= OnVisibleChanged;
        TextChanges.RemoveValueChanged(block, OnTextChanged);
    }

    // The descriptor keeps a watched line, and with it its whole closed window, in memory: a line is watched only while it is loaded.
    private static void Watch(TextBlock block)
    {
        // Loaded can come twice in a row; one handler is enough.
        TextChanges.RemoveValueChanged(block, OnTextChanged);
        TextChanges.AddValueChanged(block, OnTextChanged);
    }

    private static void OnLoaded(object sender, RoutedEventArgs eventArgs) => Watch((TextBlock)sender);

    private static void OnUnloaded(object sender, RoutedEventArgs eventArgs)
    {
        TextChanges.RemoveValueChanged((TextBlock)sender, OnTextChanged);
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
            if (block.IsVisible && (block.Text.Length > 0 || !string.IsNullOrEmpty(GetWatched(block))))
            {
                UIElementAutomationPeer.CreatePeerForElement(block)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
            }
        });
    }
}
