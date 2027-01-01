using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.App;

/// <summary>
/// The Print window (File menu): the parts to print (the last choice is ticked) and the bars. Next gives back a <see cref="PrintRequest"/>; the Windows
/// print dialog that follows picks the printer, the pages and the copies.
/// </summary>
public partial class PrintWindow : Window
{
    /// <summary>What the musician chose, set when Next is pressed.</summary>
    public PrintRequest Request { get; private set; } = new([]);

    private readonly Func<PrintRequest, string> check;

    public PrintWindow(Score score, bool hasSelection, ToolValues? remembered, SongPart? onScreen, string hiddenTracksLine, Func<PrintRequest, string> check)
    {
        this.check = check;
        InitializeComponent();
        var (partNames, usesBarRange) = EditorPrint.Recall(remembered, score);
        PartBoxes.Fill(PartList, score, new PartTicks(partNames, onScreen));
        HiddenTracksText.Text = hiddenTracksLine;
        HiddenTracksText.Visibility = hiddenTracksLine.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        LastBarBox.Text = score.MasterBars.Count.ToString(CultureInfo.InvariantCulture);
        SelectionButton.IsEnabled = hasSelection;
        BarRangeButton.IsChecked = usesBarRange;
        AllBarsButton.IsChecked = !usesBarRange;
        Loaded += (sender, eventArgs) => PartList.Children[0].Focus();
    }

    // Only typing and clicking choose Bars: Tab and Shift+Tab walk past the boxes. The window's own first texts come before it is loaded.
    private void OnBarBoxTyped(object sender, TextChangedEventArgs eventArgs)
    {
        if (IsLoaded)
        {
            BarRangeButton.IsChecked = true;
        }
    }

    private void OnBarBoxClicked(object sender, MouseButtonEventArgs eventArgs) => BarRangeButton.IsChecked = true;

    private static int NumberIn(TextBox box) =>
        int.TryParse(box.Text, NumberStyles.None, CultureInfo.InvariantCulture, out int number) ? number : 0;

    private void OnNextClick(object sender, RoutedEventArgs eventArgs)
    {
        var parts = PartList.Children.OfType<CheckBox>().Where(box => box.IsChecked == true).Select(box => box.Tag as SongPart).ToList();
        var range = SelectionButton.IsChecked == true ? ExportRange.Selection : BarRangeButton.IsChecked == true ? ExportRange.BarRange : ExportRange.AllBars;
        Request = new PrintRequest(parts, range, NumberIn(FirstBarBox), NumberIn(LastBarBox));
        // A choice that cannot be printed keeps the window open with the reason, so nothing has to be chosen again.
        ProblemText.Text = check(Request);
        if (ProblemText.Text.Length == 0)
        {
            DialogResult = true;
        }
    }
}
