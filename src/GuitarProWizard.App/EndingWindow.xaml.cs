using System.Windows;
using System.Windows.Controls;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.App;

/// <summary>The Ending window: one tick for each time through the repeat, 1. to 8. What the ticks start with and what OK does is in <see cref="EndingWindowState"/>.</summary>
public partial class EndingWindow : Window
{
    private readonly List<CheckBox> boxes = [];

    public EndingWindow(EndingWindowState state)
    {
        InitializeComponent();
        HeadingText.Text = state.Heading;
        for (int pass = 1; pass <= EndingWindowState.HighestPass; pass++)
        {
            bool isTicked = (state.Ticks & (1 << (pass - 1))) != 0;
            var box = new CheckBox { Content = $"{pass}.", IsChecked = isTicked, MinWidth = 70, Margin = new Thickness(0, 4, 8, 4) };
            boxes.Add(box);
            TickPanel.Children.Add(box);
        }

        // The keyboard starts on the first tick that is set, so Enter alone takes the ticks as they are.
        Loaded += (sender, eventArgs) => (boxes.Find(box => box.IsChecked == true) ?? boxes[0]).Focus();
    }

    /// <summary>The ticks, one bit per pass, once the musician pressed OK.</summary>
    public int Ticks { get; private set; }

    private void OnOkClick(object sender, RoutedEventArgs eventArgs)
    {
        Ticks = boxes.Select((box, index) => box.IsChecked == true ? 1 << index : 0).Sum();
        DialogResult = true;
    }
}
