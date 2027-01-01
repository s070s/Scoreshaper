using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App;

/// <summary>
/// The Export window (File menu): the file type, the parts to export (All tracks by default), the bars of a PDF or PNG, how a PDF is split, the resolution of a PNG
/// and the folder. Export runs <see cref="EditorExport"/> through the function it is given; a problem stays in the window, a finished export closes it. A cancelled one leaves no file and keeps the window.
/// </summary>
public partial class ExportWindow : Window
{
    private readonly Score score;
    private readonly string songName;
    private readonly Func<ExportRequest, Action<string>, CancellationToken, ExportResult> run;
    private readonly Func<ExportFormat, string, string> songsFolderLine;

    /// <summary>What the export did; the files are there when <see cref="ExportResult.Problem"/> is empty.</summary>
    public ExportResult Result { get; private set; } = new("", []);

    /// <summary>The folder the files went to.</summary>
    public string Folder => FolderPaths.Clean(FolderBox.Text);

    public ExportWindow(Score score, string songName, string folder, bool hasSelection, SongPart? onScreen, string hiddenTracksLine,
        Func<ExportRequest, Action<string>, CancellationToken, ExportResult> run, Func<ExportFormat, string, string> songsFolderLine)
    {
        this.songsFolderLine = songsFolderLine;
        this.score = score;
        this.songName = songName;
        this.run = run;
        InitializeComponent();
        FolderBox.Text = folder;
        LastBarBox.Text = score.MasterBars.Count.ToString(CultureInfo.InvariantCulture);
        SelectionButton.IsEnabled = hasSelection;
        ResolutionBox.ItemsSource = EditorExport.PictureResolutions.Select(dots => $"{dots} dpi").ToList();
        ResolutionBox.SelectedIndex = EditorExport.PictureResolutions.ToList().IndexOf(EditorExport.DefaultResolution);
        PartBoxes.Fill(PartList, score, new PartTicks([SongParts.AllTracksName], onScreen));
        HiddenTracksText.Text = hiddenTracksLine;
        HiddenTracksText.Visibility = hiddenTracksLine.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        ShowFormat();
        ClearProblemOnChange();
        FolderBox.TextChanged += (sender, eventArgs) => ShowSongsFolderLine();
        Loaded += (sender, eventArgs) => PartList.Children[0].Focus();
    }

    private ExportFormat Format =>
        MidiButton.IsChecked == true ? ExportFormat.Midi : PdfButton.IsChecked == true ? ExportFormat.Pdf : PngButton.IsChecked == true ? ExportFormat.Png : ExportFormat.GuitarPro;

    /// <summary>Only a PDF or PNG has bars to choose, only a PDF has a split, only a PNG has a resolution.</summary>
    private void ShowFormat()
    {
        bool isSheet = Format is ExportFormat.Pdf or ExportFormat.Png;
        RangePanel.Visibility = isSheet ? Visibility.Visible : Visibility.Collapsed;
        PdfPanel.Visibility = Format == ExportFormat.Pdf ? Visibility.Visible : Visibility.Collapsed;
        PngPanel.Visibility = Format == ExportFormat.Png ? Visibility.Visible : Visibility.Collapsed;
        ProblemText.Text = "";
        ShowSongsFolderLine();
    }

    private void ShowSongsFolderLine()
    {
        string line = songsFolderLine(Format, Folder);
        SongsFolderText.Text = line;
        SongsFolderText.Visibility = line.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>A refusal spoke of the parts, the bars and the folder as they were.</summary>
    private void ClearProblemOnChange()
    {
        RoutedEventHandler clicked = (sender, eventArgs) => ProblemText.Text = "";
        TextChangedEventHandler typed = (sender, eventArgs) => ProblemText.Text = "";
        PartList.AddHandler(ButtonBase.ClickEvent, clicked);
        RangePanel.AddHandler(ButtonBase.ClickEvent, clicked);
        RangePanel.AddHandler(TextBoxBase.TextChangedEvent, typed);
        FolderBox.TextChanged += typed;
    }

    private void OnFormatChanged(object sender, RoutedEventArgs eventArgs)
    {
        if (IsLoaded)
        {
            ShowFormat();
        }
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

    private void OnBrowseClick(object sender, RoutedEventArgs eventArgs)
    {
        string? chosen = Dialogs.PickFolder("Export to", Folder);
        if (chosen is not null)
        {
            FolderBox.Text = chosen;
        }
    }

    private static int NumberIn(TextBox box) =>
        int.TryParse(box.Text, NumberStyles.None, CultureInfo.InvariantCulture, out int number) ? number : 0;

    private void OnExportClick(object sender, RoutedEventArgs eventArgs)
    {
        var parts = PartList.Children.OfType<CheckBox>().Where(box => box.IsChecked == true).Select(box => box.Tag as SongPart).ToList();
        var range = SelectionButton.IsChecked == true ? ExportRange.Selection : BarRangeButton.IsChecked == true ? ExportRange.BarRange : ExportRange.AllBars;
        int resolution = EditorExport.PictureResolutions[Math.Max(ResolutionBox.SelectedIndex, 0)];
        var request = new ExportRequest(Format, Folder, songName, parts, range, NumberIn(FirstBarBox), NumberIn(LastBarBox), OnePdfButton.IsChecked == true, resolution);

        Result = Dialogs.RunWithProgress("Export", (show, cancel) => run(request, show, cancel));

        ProblemText.Text = Result.Problem;
        if (Result.Problem.Length == 0 && !Result.WasStopped)
        {
            DialogResult = true;
        }
    }
}
