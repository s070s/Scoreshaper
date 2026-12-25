using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using GuitarProWizard.Core.Help;

namespace GuitarProWizard.App;

/// <summary>The keyboard shortcuts window: Everywhere, Start and results, the Editor and the piano roll (keys and mouse), each line with a key cap; the search box narrows the lines.</summary>
public partial class ShortcutsWindow : Window
{
    private const double CapMaxWidth = 230;
    private const double LineGap = 6;

    private readonly IReadOnlyList<ShortcutRow> allRows = AppKeys.Rows();

    /// <param name="search">Text typed in the search box when the window opens (the piano roll's help opens it with "Piano roll").</param>
    public ShortcutsWindow(string search = "")
    {
        InitializeComponent();
        SearchBox.Text = search;
        ShowRows(AppKeys.Filter(allRows, search));
        Loaded += (sender, eventArgs) => SearchBox.Focus();
    }

    private void OnSearchChanged(object sender, TextChangedEventArgs eventArgs)
    {
        SearchHint.Visibility = SearchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        ShowRows(AppKeys.Filter(allRows, SearchBox.Text));
    }

    /// <summary>Up, Down, Page up and Page down scroll the list, so the keyboard need not leave the search box.</summary>
    private void OnSearchKeyDown(object sender, KeyEventArgs eventArgs)
    {
        Action? scroll = eventArgs.Key switch
        {
            Key.Up => LinesScroll.LineUp,
            Key.Down => LinesScroll.LineDown,
            Key.PageUp => LinesScroll.PageUp,
            Key.PageDown => LinesScroll.PageDown,
            _ => null,
        };
        if (scroll is null)
        {
            return;
        }

        scroll();
        eventArgs.Handled = true;
    }

    /// <summary>Shows the groups in their fixed order; a group with no line left is not shown.</summary>
    private void ShowRows(IReadOnlyList<ShortcutRow> rows)
    {
        Lines.Children.Clear();
        string section = "";
        foreach (string group in AppKeys.Groups())
        {
            var groupRows = rows.Where(row => row.Group == group).ToList();
            if (groupRows.Count > 0)
            {
                string groupSection = AppKeys.SectionOf(group);
                if (groupSection.Length > 0 && groupSection != section)
                {
                    Lines.Children.Add(BuildSectionHeading(groupSection));
                }

                section = groupSection;
                Lines.Children.Add(BuildHeading(group));
                Lines.Children.Add(BuildGroup(groupRows));
            }
        }

        if (rows.Count == 0)
        {
            Lines.Children.Add(new TextBlock { Text = "No shortcut matches.", Margin = new Thickness(0, 12, 0, 0) });
        }
    }

    private static TextBlock BuildSectionHeading(string text) => new()
    {
        Text = text,
        FontSize = 22,
        FontWeight = FontWeights.Bold,
        Margin = new Thickness(0, 24, 0, 0),
    };

    private static TextBlock BuildHeading(string text) => new()
    {
        Text = text,
        FontSize = 16,
        FontWeight = FontWeights.SemiBold,
        Margin = new Thickness(0, 14, 0, 6),
    };

    /// <summary>The lines of a group in two columns, filled left to right.</summary>
    private static Grid BuildGroup(List<ShortcutRow> rows)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (int index = 0; index < rows.Count; index++)
        {
            if (index % 2 == 0)
            {
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            }

            UIElement line = BuildLine(rows[index]);
            Grid.SetRow(line, index / 2);
            Grid.SetColumn(line, index % 2 == 0 ? 0 : 2);
            grid.Children.Add(line);
        }

        return grid;
    }

    /// <summary>What the key does at the left, the key cap at the right, a thin line under it.</summary>
    private static Border BuildLine(ShortcutRow row)
    {
        var words = new TextBlock { Text = row.Words, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        // A mouse gesture is a sentence ("Drag the start or end of a note"), so the cap may wrap.
        // The key cap is the KeyCap style of App.xaml; it grows in height, so a sentence wraps inside it.
        var cap = new ContentControl
        {
            Style = (Style)Application.Current.FindResource("KeyCap"),
            MaxWidth = CapMaxWidth,
            VerticalAlignment = VerticalAlignment.Center,
            Content = new TextBlock { Text = row.Caption, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center },
        };
        var content = new DockPanel { Margin = new Thickness(0, LineGap, 0, LineGap) };
        DockPanel.SetDock(cap, Dock.Right);
        content.Children.Add(cap);
        content.Children.Add(words);
        var line = new Border { BorderThickness = new Thickness(0, 0, 0, 1), Child = content };
        line.SetResourceReference(Border.BorderBrushProperty, "CardStrokeColorDefaultBrush");
        return line;
    }
}
