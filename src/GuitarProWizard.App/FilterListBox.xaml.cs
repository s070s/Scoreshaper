using System.Collections;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace GuitarProWizard.App;

/// <summary>A filter box with a drop-down of the values found in the songs (the tunings or the keys); see FilterListBox.xaml.</summary>
public partial class FilterListBox : UserControl
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text), typeof(string), typeof(FilterListBox),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));

    public static readonly DependencyProperty ChoicesProperty = DependencyProperty.Register(
        nameof(Choices), typeof(IEnumerable), typeof(FilterListBox), new PropertyMetadata(null));

    /// <summary>What the list holds, in the words of the accessible names: "tunings" or "keys".</summary>
    public static readonly DependencyProperty ListNameProperty = DependencyProperty.Register(
        nameof(ListName), typeof(string), typeof(FilterListBox), new PropertyMetadata(""));

    /// <summary>The line above the list: "Reading songs... 12 of 40" while busy, or what the reading found.</summary>
    public static readonly DependencyProperty StatusTextProperty = DependencyProperty.Register(
        nameof(StatusText), typeof(string), typeof(FilterListBox), new PropertyMetadata(""));

    public FilterListBox()
    {
        InitializeComponent();
    }

    /// <summary>The keyboard moves to the first tick box as soon as the list opens (a pop-up is outside the window's Tab order).</summary>
    private void OnChoicesOpened(object? sender, EventArgs eventArgs)
    {
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () => ChoiceItems.MoveFocus(new TraversalRequest(FocusNavigationDirection.First)));
    }

    /// <summary>Esc closes the list and gives the keyboard back to the arrow button.</summary>
    private void OnChoicesKeyDown(object sender, KeyEventArgs eventArgs)
    {
        if (eventArgs.Key != Key.Escape)
        {
            return;
        }

        eventArgs.Handled = true;
        ChoicesPopup.IsOpen = false;
        Opener.Focus();
    }

    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public IEnumerable? Choices
    {
        get => (IEnumerable?)GetValue(ChoicesProperty);
        set => SetValue(ChoicesProperty, value);
    }

    public string ListName
    {
        get => (string)GetValue(ListNameProperty);
        set => SetValue(ListNameProperty, value);
    }

    public string StatusText
    {
        get => (string)GetValue(StatusTextProperty);
        set => SetValue(StatusTextProperty, value);
    }
}
