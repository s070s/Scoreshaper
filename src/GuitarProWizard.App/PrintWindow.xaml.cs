using System.Globalization;
using System.Windows;
using System.Windows.Controls;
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

    public PrintWindow(Score score, bool hasSelection, ToolValues? remembered)
    {
        InitializeComponent();
        var (partNames, usesBarRange) = EditorPrint.Recall(remembered, score);
        PartList.Children.Add(PartBox(SongParts.AllTracksName, null, partNames));
        foreach (var part in SongParts.Of(score))
        {
            PartList.Children.Add(PartBox(part.Name, part, partNames));
        }

        LastBarBox.Text = score.MasterBars.Count.ToString(CultureInfo.InvariantCulture);
        SelectionButton.IsEnabled = hasSelection;
        BarRangeButton.IsChecked = usesBarRange;
        AllBarsButton.IsChecked = !usesBarRange;
    }

    private static CheckBox PartBox(string name, SongPart? part, IReadOnlyList<string> tickedNames) =>
        new() { Content = name, Tag = part, IsChecked = tickedNames.Contains(name) };

    private void OnBarBoxFocus(object sender, RoutedEventArgs eventArgs) => BarRangeButton.IsChecked = true;

    private static int NumberIn(TextBox box) =>
        int.TryParse(box.Text, NumberStyles.None, CultureInfo.InvariantCulture, out int number) ? number : 0;

    private void OnNextClick(object sender, RoutedEventArgs eventArgs)
    {
        var parts = PartList.Children.OfType<CheckBox>().Where(box => box.IsChecked == true).Select(box => box.Tag as SongPart).ToList();
        var range = SelectionButton.IsChecked == true ? ExportRange.Selection : BarRangeButton.IsChecked == true ? ExportRange.BarRange : ExportRange.AllBars;
        Request = new PrintRequest(parts, range, NumberIn(FirstBarBox), NumberIn(LastBarBox));
        DialogResult = true;
    }
}
