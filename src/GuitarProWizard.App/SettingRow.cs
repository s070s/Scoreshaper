using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App;

/// <summary>
/// One settings card of the All settings page (the look is the SettingRow style in SettingsPageStyles.xaml): the name and a
/// one-line description at the left, the control (its Content) at the right. A greyed card says why in Reason; a wrong value
/// shows Error in red. The control is named for screen readers by the card's Title and gets the card's other text as its help text.
/// </summary>
public sealed class SettingRow : ContentControl
{
    public static readonly DependencyProperty TitleProperty = Register(nameof(Title), OnTitleChanged);
    public static readonly DependencyProperty DescriptionProperty = Register(nameof(Description), OnHelpChanged);

    /// <summary>Why the card is greyed ("" when it is not); shown under the description.</summary>
    public static readonly DependencyProperty ReasonProperty = Register(nameof(Reason), OnHelpChanged);

    /// <summary>The problem with the value ("" when there is none); shown in red under the description.</summary>
    public static readonly DependencyProperty ErrorProperty = Register(nameof(Error), OnErrorChanged);

    static SettingRow()
    {
        DefaultStyleKeyProperty.OverrideMetadata(typeof(SettingRow), new FrameworkPropertyMetadata(typeof(SettingRow)));
    }

    public SettingRow()
    {
        IsTabStop = false;
        Loaded += (_, _) =>
        {
            NameTheControl();
            DescribeTheControl();
        };
    }

    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public string Description
    {
        get => (string)GetValue(DescriptionProperty);
        set => SetValue(DescriptionProperty, value);
    }

    public string Reason
    {
        get => (string)GetValue(ReasonProperty);
        set => SetValue(ReasonProperty, value);
    }

    public string Error
    {
        get => (string)GetValue(ErrorProperty);
        set => SetValue(ErrorProperty, value);
    }

    private static DependencyProperty Register(string name, PropertyChangedCallback? changed = null) =>
        DependencyProperty.Register(name, typeof(string), typeof(SettingRow), new PropertyMetadata("", changed));

    private static void OnTitleChanged(DependencyObject sender, DependencyPropertyChangedEventArgs eventArgs) =>
        ((SettingRow)sender).NameTheControl();

    private static void OnHelpChanged(DependencyObject sender, DependencyPropertyChangedEventArgs eventArgs) =>
        ((SettingRow)sender).DescribeTheControl();

    private static void OnErrorChanged(DependencyObject sender, DependencyPropertyChangedEventArgs eventArgs)
    {
        var row = (SettingRow)sender;
        row.DescribeTheControl();
        row.SayTheError();
    }

    // The card's texts are part of its template, which screen readers do not read.
    private void DescribeTheControl()
    {
        if (FirstFocusable(Content) is { } control)
        {
            AutomationProperties.SetHelpText(control, SettingRowHelp.Of(Error, Reason, Description));
        }
    }

    private void SayTheError()
    {
        if (string.IsNullOrEmpty(Error) || !IsVisible || FirstFocusable(Content) is not { } control)
        {
            return;
        }

        UIElementAutomationPeer.CreatePeerForElement(control)?.RaiseNotificationEvent(
            AutomationNotificationKind.Other, AutomationNotificationProcessing.ImportantMostRecent, Error, "SettingError");
    }

    /// <summary>The control the keyboard can be on: the content itself, or in a panel its first such child.</summary>
    private static UIElement? FirstFocusable(object? element)
    {
        if (element is UIElement { Focusable: true } control)
        {
            return control;
        }

        if (element is not DependencyObject parent)
        {
            return null;
        }

        return LogicalTreeHelper.GetChildren(parent).Cast<object>().Select(FirstFocusable).FirstOrDefault(found => found is not null);
    }

    /// <summary>A control that has no name of its own is named by the card's title (a switch has no text of its own).</summary>
    private void NameTheControl()
    {
        if (Content is DependencyObject control && Title.Length > 0 && AutomationProperties.GetName(control).Length == 0
            && AutomationProperties.GetLabeledBy(control) == null)
        {
            AutomationProperties.SetName(control, Title);
        }
    }
}
