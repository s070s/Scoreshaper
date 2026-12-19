using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using GuitarProWizard.Core.Help;

namespace GuitarProWizard.App;

/// <summary>A link button of a page: its text and what it opens.</summary>
public sealed record PageLink(string Text, Action Open);

/// <summary>What a page has besides its text: link buttons, a box of details with a Copy button, and an extra button at the bottom.</summary>
public sealed class PageExtras
{
    public IReadOnlyList<PageLink> Links { get; init; } = [];

    /// <summary>The link buttons go after this many blocks of the text; by default after all of them.</summary>
    public int LinksAfterBlock { get; init; } = int.MaxValue;

    public string DetailsHeading { get; init; } = "";
    public string Details { get; init; } = "";
    public string ExtraButtonText { get; init; } = "";
    public Action? ExtraAction { get; init; }
}

/// <summary>A formatted read-only page (quick start, version history, support, license, notices); Esc closes it.</summary>
public partial class TextWindow : Window
{
    private const double BlockGap = 10;
    private const double IndentPerLevel = 24;
    private const double TablePadding = 8;

    private readonly Action? extraAction;

    public TextWindow(string title, IReadOnlyList<HelpBlock> blocks, PageExtras extras)
    {
        InitializeComponent();
        Title = title;
        PageTitle.Text = title;
        AddBlocksAndLinks(blocks, extras);
        AddDetails(extras);
        extraAction = extras.ExtraAction;
        if (extras.ExtraAction != null)
        {
            ExtraButton.Content = extras.ExtraButtonText;
            ExtraButton.Visibility = Visibility.Visible;
        }

        // The page scrolls with the arrow and page keys as soon as it opens.
        Loaded += (sender, eventArgs) => PageScroll.Focus();
    }

    /// <summary>True when the page is shown beside the app (Show, not ShowDialog), as Compare songs is. A Cancel button ends only a modal window by
    /// itself, so such a page closes here on Close and Esc.</summary>
    public bool IsBeside { get; init; }

    private void OnExtraClick(object sender, RoutedEventArgs eventArgs) => extraAction?.Invoke();

    private void OnCloseClick(object sender, RoutedEventArgs eventArgs)
    {
        if (IsBeside)
        {
            Close();
        }
    }

    private void AddBlocksAndLinks(IReadOnlyList<HelpBlock> blocks, PageExtras extras)
    {
        int shown = 0;
        bool linksAdded = false;
        foreach (HelpBlock block in blocks.Where(block => block.Kind != HelpBlockKind.Title))
        {
            AddBlock(block);
            shown++;
            if (shown == extras.LinksAfterBlock)
            {
                AddLinks(extras.Links);
                linksAdded = true;
            }
        }

        if (!linksAdded)
        {
            AddLinks(extras.Links);
        }
    }

    private void AddBlock(HelpBlock block)
    {
        switch (block.Kind)
        {
            case HelpBlockKind.Heading:
                PageContent.Children.Add(new TextBlock
                {
                    Text = block.Text,
                    FontSize = 16,
                    FontWeight = FontWeights.SemiBold,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 14, 0, 6),
                });
                break;
            case HelpBlockKind.Item:
                PageContent.Children.Add(BuildItem(block));
                break;
            case HelpBlockKind.Table:
                PageContent.Children.Add(BuildTable(block.Text));
                break;
            default:
                var paragraph = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, BlockGap) };
                AddText(paragraph, block.Text);
                PageContent.Children.Add(paragraph);
                break;
        }
    }

    private static Grid BuildItem(HelpBlock block)
    {
        var grid = new Grid { Margin = new Thickness(block.Level * IndentPerLevel, 0, 0, 6) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        string marker = block.Marker == "-" ? "•" : block.Marker;
        grid.Children.Add(new TextBlock { Text = marker });
        var text = new TextBlock { TextWrapping = TextWrapping.Wrap };
        AddText(text, block.Text);
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);
        return grid;
    }

    /// <summary>A table written with | between its columns; the first line is the header, a line of dashes is left out.</summary>
    private static Grid BuildTable(string tableText)
    {
        var rows = tableText.Split('\n')
            .Where(line => line.Contains('|', StringComparison.Ordinal))
            .Select(line => line.Split('|').Select(cell => cell.Trim()).ToList())
            .ToList();
        var grid = new Grid { Margin = new Thickness(0, 0, 0, BlockGap) };
        int columns = rows.Max(row => row.Count);
        for (int column = 0; column < columns; column++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(column == 0 ? 2.2 : 1, GridUnitType.Star) });
        }

        for (int rowNumber = 0; rowNumber < rows.Count; rowNumber++)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            for (int column = 0; column < rows[rowNumber].Count; column++)
            {
                var cell = new Border
                {
                    BorderThickness = new Thickness(0, 0, 0, 1),
                    Padding = new Thickness(0, TablePadding / 2, TablePadding, TablePadding / 2),
                    Child = new TextBlock
                    {
                        Text = rows[rowNumber][column],
                        TextWrapping = TextWrapping.Wrap,
                        FontWeight = rowNumber == 0 ? FontWeights.SemiBold : FontWeights.Normal,
                    },
                };
                cell.SetResourceReference(Border.BorderBrushProperty, "CardStrokeColorDefaultBrush");
                Grid.SetRow(cell, rowNumber);
                Grid.SetColumn(cell, column);
                grid.Children.Add(cell);
            }
        }

        return grid;
    }

    /// <summary>Adds the text to the block; a web address in it becomes a link, and a kept line break a new line.</summary>
    private static void AddText(TextBlock block, string text)
    {
        foreach (HelpTextPart part in HelpPage.SplitByLinks(text))
        {
            if (part.IsLink && Uri.TryCreate(part.Text, UriKind.Absolute, out Uri? address))
            {
                var link = new Hyperlink(new Run(part.Text)) { NavigateUri = address, ToolTip = "Opens this page in your web browser." };
                link.RequestNavigate += OnLinkClick;
                block.Inlines.Add(link);
                continue;
            }

            string[] lines = part.Text.Split('\n');
            for (int index = 0; index < lines.Length; index++)
            {
                if (index > 0)
                {
                    block.Inlines.Add(new LineBreak());
                }

                block.Inlines.Add(new Run(lines[index]));
            }
        }
    }

    private static void OnLinkClick(object sender, System.Windows.Navigation.RequestNavigateEventArgs eventArgs)
    {
        eventArgs.Handled = true;
        string problem = HelpTexts.OpenWithWindows(eventArgs.Uri.AbsoluteUri);
        if (problem.Length > 0)
        {
            Dialogs.ShowProblem(problem);
        }
    }

    private void AddLinks(IReadOnlyList<PageLink> links)
    {
        if (links.Count == 0)
        {
            return;
        }

        var row = new WrapPanel { Margin = new Thickness(0, 0, 0, BlockGap) };
        foreach (PageLink link in links)
        {
            var button = new Button { Content = link.Text, Style = (Style)FindResource("LinkButton"), Margin = new Thickness(0, 0, 16, 0) };
            button.Click += (sender, eventArgs) => link.Open();
            row.Children.Add(button);
        }

        PageContent.Children.Add(row);
    }

    private void AddDetails(PageExtras extras)
    {
        if (extras.Details.Length == 0)
        {
            return;
        }

        AddBlock(new HelpBlock(HelpBlockKind.Heading, extras.DetailsHeading));
        var box = new TextBox
        {
            Text = extras.Details,
            IsReadOnly = true,
            TextWrapping = TextWrapping.Wrap,
            FontFamily = new FontFamily("Cascadia Mono, Consolas"),
            Margin = new Thickness(0, 0, 0, BlockGap),
        };
        System.Windows.Automation.AutomationProperties.SetName(box, extras.DetailsHeading);
        PageContent.Children.Add(box);
        var copyButton = new Button { Content = "Copy support details", HorizontalAlignment = HorizontalAlignment.Left };
        copyButton.Click += (sender, eventArgs) => Dialogs.CopyText(extras.Details, copyButton);
        PageContent.Children.Add(copyButton);
    }
}
