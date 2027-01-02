using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using GuitarProWizard.App.Sound;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.App;

/// <summary>
/// The Chord box window: the name, a grid of the track's strings and five frets (click a cell for a dot, again to remove it; click above the nut for open or muted; arrow keys
/// move the cell, Space clicks), the first fret, one barre, a "Looks like" line, From notes, From name and Hear. ChordBoxWindowState holds the logic; the window only shows it.
/// OK closes the window with true after the state accepts the box; the Editor then writes it as one undo step.
/// </summary>
public partial class ChordBoxWindow : Window, IDisposable
{
    private const string NoBarreText = "No barre";

    private static readonly Core.Settings.WindowPlacementStore placeStore = new(fileName: "chord-box-window.json");

    private readonly ChordBoxWindowState state;
    private readonly SongPlayer player = new() { LogsPlays = false };
    private bool isRefreshing;

    // The frets of the barre list as it is on screen: line 1 is the first of them.
    private List<int> listedBarres = [];

    public ChordBoxWindow(ChordBoxWindowState state)
    {
        this.state = state;
        InitializeComponent();
        TrackText.Text = state.TrackName;
        TuningText.Visibility = state.TuningChanged ? Visibility.Visible : Visibility.Collapsed;
        WrittenKeyText.Text = state.WrittenKeyLine;
        WrittenKeyText.Visibility = state.WrittenKeyLine.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        NameBox.Text = state.Name;
        BoxGrid.State = state;
        BoxGrid.Changed += Refresh;
        BoxGrid.Changed += () => ProblemText.Text = "";
        BoxGrid.Changed += () => LiveText.SayAgain(CellText, state.CellSentence());
        player.Finished += _ => player.Stop();
        Closed += (sender, eventArgs) => Dispose();
        Loaded += (sender, eventArgs) => NameBox.Focus();
        Refresh();
    }

    /// <summary>The window opens where it was closed last time (see WindowPlacementKeeper).</summary>
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        WindowPlacementKeeper.RestoreDialog(this, placeStore, restoreSize: false);
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        base.OnClosing(e);
        WindowPlacementKeeper.Save(this, placeStore);
    }

    /// <summary>Stops a shape that is still sounding and deletes its temporary MIDI.</summary>
    public void Dispose()
    {
        player.Dispose();
        GC.SuppressFinalize(this);
    }

    /// <summary>Shows what the state holds: the first fret, the barre choices, the "Looks like" line and the grid.</summary>
    private void Refresh()
    {
        isRefreshing = true;
        FirstFretBox.Text = state.FirstFret.ToString(CultureInfo.CurrentCulture);
        listedBarres = [.. state.BarreChoices];
        BarreBox.ItemsSource = new[] { NoBarreText }.Concat(listedBarres.Select(fret => $"Barre on fret {fret}")).ToList();
        BarreBox.SelectedIndex = state.Barre is { } barre ? listedBarres.IndexOf(barre) + 1 : 0;
        LooksLikeText.Text = state.LooksLike();
        BoxGrid.InvalidateVisual();
        isRefreshing = false;
    }

    private void OnNameChanged(object sender, TextChangedEventArgs eventArgs)
    {
        if (!isRefreshing)
        {
            state.Name = NameBox.Text;
            ProblemText.Text = "";
        }
    }

    // Not in Refresh: the sentence of a wrong first fret is written just before it runs.
    private void OnFirstFretTyped(object sender, TextChangedEventArgs eventArgs)
    {
        if (!isRefreshing)
        {
            ProblemText.Text = "";
        }
    }

    private void OnFirstFretCommit(object sender, RoutedEventArgs eventArgs) => CommitFirstFret();

    /// <summary>
    /// The typed first fret: a number from 1 to 24, else the sentence is shown and false. The refused text stays in the box, so OK cannot close
    /// the window with the old fret.
    /// </summary>
    private bool CommitFirstFret()
    {
        if (isRefreshing)
        {
            return true;
        }

        var result = state.SetFirstFretText(FirstFretBox.Text);
        ProblemText.Text = result.Success ? "" : result.Message;
        if (result.Success)
        {
            Refresh();
        }

        return result.Success;
    }

    private void OnBarreChanged(object sender, SelectionChangedEventArgs eventArgs)
    {
        if (isRefreshing || BarreBox.SelectedIndex < 0)
        {
            return;
        }

        // Looked up in the list that is on screen; it is filled again, as the line of a barre outside the frets goes once another is chosen.
        state.SetBarre(BarreBox.SelectedIndex == 0 ? null : listedBarres[BarreBox.SelectedIndex - 1]);
        Refresh();
    }

    private void OnFromNotesClick(object sender, RoutedEventArgs eventArgs)
    {
        ProblemText.Text = "";
        state.FillFromNotes();
        Refresh();
    }

    private void OnFromNameClick(object sender, RoutedEventArgs eventArgs)
    {
        var result = state.FillFromName();
        ProblemText.Text = result.Success ? "" : result.Message;
        Refresh();
    }

    /// <summary>Plays the played strings together as they sound, at once.</summary>
    private void OnHearClick(object sender, RoutedEventArgs eventArgs)
    {
        byte[]? bytes = state.HearMidi();
        if (bytes is null)
        {
            ProblemText.Text = "No string is played yet: click a dot or an open string first.";
            return;
        }

        ProblemText.Text = "";
        player.Play(SoundTimeline.From(bytes), TimeSpan.Zero, []);
    }

    private void OnOkClick(object sender, RoutedEventArgs eventArgs)
    {
        if (!CommitFirstFret())
        {
            return;
        }

        string problem = state.Problem();
        ProblemText.Text = problem;
        if (problem.Length == 0)
        {
            DialogResult = true;
        }
    }
}

/// <summary>
/// The grid of the Chord box window: one column for each string (lowest on the left), a row above the nut for the open and muted marks and five fret rows. It draws the state and
/// tells the window when a click or a key changed it (<see cref="Changed"/>). Colours are the score colours of App.xaml, looked up at each drawing.
/// </summary>
public sealed class ChordBoxGrid : FrameworkElement
{
    private const double CellWidth = 36;
    private const double FretHeight = 30;
    private const double NutRowHeight = 28;
    private const double LeftMargin = 40;
    private const double StringThickness = 1.2;
    private const double FretThickness = 1;
    private const double NutThickness = 5;
    private const double DotRadius = 10;
    private const double MarkSize = 12;
    private const double MarkThickness = 1.8;
    private const double LabelSize = 12;
    private const double CursorThickness = 2;
    private const double BarreHeight = 14;

    public ChordBoxGrid()
    {
        Focusable = true;
        FocusVisualStyle = null;
        GotKeyboardFocus += (sender, eventArgs) => InvalidateVisual();
        LostKeyboardFocus += (sender, eventArgs) => InvalidateVisual();
    }

    /// <summary>The state the grid shows and changes; set once by the window.</summary>
    public ChordBoxWindowState? State { get; set; }

    /// <summary>A click or a key changed the state.</summary>
    public event Action? Changed;

    protected override Size MeasureOverride(Size availableSize) =>
        new(LeftMargin + ((State?.StringCount ?? 0) * CellWidth), NutRowHeight + (ChordBox.ShownFrets * FretHeight));

    protected override AutomationPeer OnCreateAutomationPeer() => new DrawnElementPeer(this, AutomationControlType.Custom);

    protected override void OnRender(DrawingContext drawingContext)
    {
        if (State is not { } state)
        {
            return;
        }

        Brush ink = PaneDrawing.Resource("ScoreNoteBrush", Brushes.Black);
        Brush line = PaneDrawing.Resource("ScoreStaffLineBrush", Brushes.Gray);
        double width = state.StringCount * CellWidth;
        drawingContext.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, LeftMargin + width, NutRowHeight + (ChordBox.ShownFrets * FretHeight)));
        DrawFrame(drawingContext, state, ink, line);
        foreach (int barre in state.DrawnBarres)
        {
            DrawBarre(drawingContext, state, ink, barre);
        }

        for (int index = 0; index < state.StringCount; index++)
        {
            DrawString(drawingContext, state, index, ink);
        }

        if (IsKeyboardFocused)
        {
            double cursorTop = state.CursorRow == ChordBoxWindowState.NutRow ? 0 : NutRowHeight + ((state.CursorRow - 1) * FretHeight);
            double cursorHeight = state.CursorRow == ChordBoxWindowState.NutRow ? NutRowHeight : FretHeight;
            drawingContext.DrawRectangle(null, new Pen(PaneDrawing.Resource("ScoreCursorBoxBrush", Brushes.DodgerBlue), CursorThickness),
                new Rect(LeftMargin + (state.CursorString * CellWidth), cursorTop, CellWidth, cursorHeight));
        }
    }

    private void DrawFrame(DrawingContext drawingContext, ChordBoxWindowState state, Brush ink, Brush line)
    {
        double width = state.StringCount * CellWidth;
        double gridLeft = LeftMargin + (CellWidth / 2);
        double gridRight = LeftMargin + width - (CellWidth / 2);
        double bottom = NutRowHeight + (ChordBox.ShownFrets * FretHeight);
        var linePen = new Pen(line, FretThickness);
        for (int row = 0; row <= ChordBox.ShownFrets; row++)
        {
            double y = NutRowHeight + (row * FretHeight);
            bool isNut = row == 0 && state.FirstFret == ChordBox.LowestFirstFret;
            drawingContext.DrawLine(isNut ? new Pen(ink, NutThickness) : linePen, new Point(gridLeft, y), new Point(gridRight, y));
        }

        for (int index = 0; index < state.StringCount; index++)
        {
            double x = LeftMargin + (index * CellWidth) + (CellWidth / 2);
            drawingContext.DrawLine(new Pen(line, StringThickness), new Point(x, NutRowHeight), new Point(x, bottom));
        }

        if (state.FirstFret > ChordBox.LowestFirstFret)
        {
            PaneDrawing.DrawText(drawingContext, this, $"{state.FirstFret}fr", ink, LabelSize, new Point(LeftMargin / 2, NutRowHeight + (FretHeight / 2)));
        }
    }

    /// <summary>A barre as a bar across the strings that have a dot on its fret.</summary>
    private void DrawBarre(DrawingContext drawingContext, ChordBoxWindowState state, Brush ink, int barre)
    {
        int row = barre - state.FirstFret + 1;
        var strings = Enumerable.Range(0, state.StringCount).Where(index => state.DotRow(index) == row).ToList();
        if (row < 1 || row > ChordBox.ShownFrets || strings.Count == 0)
        {
            return;
        }

        double centreY = NutRowHeight + ((row - 1) * FretHeight) + (FretHeight / 2);
        double left = LeftMargin + (strings.Min() * CellWidth) + (CellWidth / 2);
        double right = LeftMargin + (strings.Max() * CellWidth) + (CellWidth / 2);
        drawingContext.DrawRoundedRectangle(ink, null, new Rect(left - DotRadius, centreY - (BarreHeight / 2), right - left + (2 * DotRadius), BarreHeight), BarreHeight / 2, BarreHeight / 2);
    }

    private void DrawString(DrawingContext drawingContext, ChordBoxWindowState state, int index, Brush ink)
    {
        double x = LeftMargin + (index * CellWidth) + (CellWidth / 2);
        double markY = NutRowHeight / 2;
        var pen = new Pen(ink, MarkThickness);
        switch (state.MarkOf(index))
        {
            case NutMark.Open:
                drawingContext.DrawEllipse(null, pen, new Point(x, markY), MarkSize / 2, MarkSize / 2);
                break;
            case NutMark.Muted:
                drawingContext.DrawLine(pen, new Point(x - (MarkSize / 2), markY - (MarkSize / 2)), new Point(x + (MarkSize / 2), markY + (MarkSize / 2)));
                drawingContext.DrawLine(pen, new Point(x - (MarkSize / 2), markY + (MarkSize / 2)), new Point(x + (MarkSize / 2), markY - (MarkSize / 2)));
                break;
        }

        if (state.DotRow(index) is { } row)
        {
            drawingContext.DrawEllipse(ink, null, new Point(x, NutRowHeight + ((row - 1) * FretHeight) + (FretHeight / 2)), DotRadius, DotRadius);
        }
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        Focus();
        if (State is not { } state)
        {
            return;
        }

        var point = e.GetPosition(this);
        int stringIndex = (int)Math.Floor((point.X - LeftMargin) / CellWidth);
        int row = point.Y < NutRowHeight ? ChordBoxWindowState.NutRow : 1 + (int)Math.Floor((point.Y - NutRowHeight) / FretHeight);
        if (stringIndex < 0 || stringIndex >= state.StringCount || row > ChordBox.ShownFrets)
        {
            return;
        }

        state.Click(stringIndex, row);
        Changed?.Invoke();
        e.Handled = true;
    }

    /// <summary>Arrow keys move the cell; Space does what a click does.</summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (State is not { } state)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Left:
                state.MoveCursor(-1, 0);
                break;
            case Key.Right:
                state.MoveCursor(1, 0);
                break;
            case Key.Up:
                state.MoveCursor(0, -1);
                break;
            case Key.Down:
                state.MoveCursor(0, 1);
                break;
            case Key.Space:
                state.ToggleCursorCell();
                break;
            default:
                return;
        }

        Changed?.Invoke();
        InvalidateVisual();
        e.Handled = true;
    }
}
