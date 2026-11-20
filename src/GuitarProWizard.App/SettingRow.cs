using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace GuitarProWizard.App;

/// <summary>
/// One settings card of the All settings page (the look is the SettingRow style in SettingsPageStyles.xaml): the name and a
/// one-line description at the left, the control (its Content) at the right. A greyed card says why in Reason; a wrong value
/// shows Error in red. The control is named for screen readers by the card's Title.
/// </summary>
public sealed class SettingRow : ContentControl
{
    public static readonly DependencyProperty TitleProperty = Register(nameof(Title), OnTitleChanged);
    public static readonly DependencyProperty DescriptionProperty = Register(nameof(Description));

    /// <summary>Why the card is greyed ("" when it is not); shown under the description.</summary>
    public static readonly DependencyProperty ReasonProperty = Register(nameof(Reason));

    /// <summary>The problem with the value ("" when there is none); shown in red under the description.</summary>
    public static readonly DependencyProperty ErrorProperty = Register(nameof(Error));

    static SettingRow()
    {
        DefaultStyleKeyProperty.OverrideMetadata(typeof(SettingRow), new FrameworkPropertyMetadata(typeof(SettingRow)));
    }

    public SettingRow()
    {
        IsTabStop = false;
        Loaded += (_, _) => NameTheControl();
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
