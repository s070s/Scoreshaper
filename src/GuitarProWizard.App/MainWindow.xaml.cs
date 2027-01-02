using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;
using GuitarProWizard.App.ViewModels;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Help;
using GuitarProWizard.Core.Layout;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App;

[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001", Justification = "The view model is disposed when the window has closed (Closed event).")]
public partial class MainWindow : Window
{
    private readonly MainViewModel viewModel = new();
    private readonly Core.Settings.WindowPlacementStore windowStore = new();

    private const string TitlePart = "Title";

    private readonly string productTitle;
    private const string HintPart = "Hint";
    private const string BodyPart = "Body";
    private const string ExtraPart = "Extra";
    private const string DropZonePart = "DropZone";

    private const double DropZoneHeight = 56;
    private const double CompactDropZoneHeight = 36;
    /// <summary>The table keeps at least its column header and this many rows in the one-line layout.</summary>
    private const int CompactMinimumRows = 3;
    private const double TableHeaderHeight = 30;
    private const double TableRowHeight = 28;
    /// <summary>The faint example row above the first-run text (MainWindow.xaml); the text and the Get started list sit under it.</summary>
    private const double FirstRunExampleHeight = 72;
    private const double BarHeight = 64;
    private const double CompactBarHeight = 52;
    private const double DetailsHeight = 96;
    private const double CompactDetailsHeight = 44;
    private const string CompactCountPart = "CompactCount";

    /// <summary>True while the one-line layout shows the page (not All settings): the results table then keeps at least its minimum height.</summary>
    private bool isCompactPage;

    private bool fitQueued;

    /// <summary>The height of the Now playing bar for one line of controls (it is taller by WindowLayout.PracticeLineHeight with two lines).</summary>
    private double nowPlayingOneLineHeight = BarHeight;

    /// <summary>True while the results card is too narrow for the one-line Now playing bar (WindowLayout.NowPlayingNeedsTwoLines).</summary>
    private bool nowPlayingHasTwoLines;

    /// <summary>The layout the window has now (null before the first one), for the pages that are built later.</summary>
    private LayoutMode? layoutMode;

    /// <summary>True after the musician chose to close during a run; the window closes when the run has stopped.</summary>
    private bool closeWhenStopped;
    private readonly EditorCloseGuard closeGuard;
    private WindowStyle styleBeforeFullScreen = WindowStyle.SingleBorderWindow;
    private WindowState stateBeforeFullScreen = WindowState.Normal;
    private ResizeMode resizeBeforeFullScreen = ResizeMode.CanResize;
    private readonly ReturnPlace settingsKeyboard;
    private readonly ReturnPlace keysViewKeyboard;
    private readonly RunKeyboard runKeyboard;

    public MainWindow()
    {
        InitializeComponent();
        runKeyboard = new RunKeyboard(this, StopRunButton, ProcessButton, ResultsGrid, () => viewModel.IsRunning);
        // The gear that is in sight: the header's, or the rail's while the header is hidden.
        settingsKeyboard = new ReturnPlace(() => RailFoot.Visibility == Visibility.Visible ? RailSettingsButton : SettingsButton);
        keysViewKeyboard = new ReturnPlace(() => ResultsGrid);
        // The Editor, Audio and All settings pages are built when first shown; a page built later takes the layout the window has by then.
        EditorArea.CreatePage = CreateEditorPage;
        AudioArea.CreatePage = CreateAudioPage;
        SettingsArea.CreatePage = () => new SettingsPage();
        // The version in the title helps when someone asks for help with a problem.
        var version = typeof(MainWindow).Assembly.GetName().Version;
        productTitle = $"{Core.Settings.ProductInfo.EditionName} {version?.ToString(3)}";
        ShowWindowTitle();
        DataContext = viewModel;
        BindEverywhereKeys();
        viewModel.PropertyChanged += OnViewModelChanged;
        viewModel.Editor.PropertyChanged += OnEditorChanged;
        viewModel.Settings.PropertyChanged += OnBackupMinutesChanged;
        viewModel.ToastRequested += ResultsToast.Show;
        viewModel.ToastDismissRequested += ResultsToast.EndNote;
        ResultsToast.UndoClicked += (_, _) => viewModel.UndoDeleteCommand.Execute(null);
        // The narrow page is as tall as the window needs, so the parts that size themselves (steps, notices) are measured again when they change.
        ContentScroll.SizeChanged += (_, _) => QueueFitCompactPage();
        LeftPanel.SizeChanged += (_, _) => QueueFitCompactPage();
        RunArea.SizeChanged += (_, _) => QueueFitCompactPage();
        ResultsArea.SizeChanged += (_, _) => PlaceDragTip();
        // Scrolling, filtering and opening a song move the rows under the tip.
        ResultsGrid.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((_, _) => PlaceDragTip()));
        NowPlayingBar.SizeChanged += (_, _) => OnNowPlayingBarResized();
        ResultsHeader.SizeChanged += (_, _) => QueueFitCompactPage();
        DetailsStrip.SizeChanged += (_, _) => QueueFitCompactPage();
        GettingStartedBody.SizeChanged += (_, _) => QueueFitCompactPage();
        closeGuard = new EditorCloseGuard(() => this.viewModel.Editor.CommitPendingInput?.Invoke(), () => this.viewModel.Editor.ConfirmLeave());
        Closing += OnClosing;
        Application.Current.SessionEnding += OnSessionEnding;
        StateChanged += (_, _) => viewModel.SetWindowMinimised(WindowState == WindowState.Minimized);
        PartStrip.SeekRequested += viewModel.SeekPreview;
        Closed += (_, _) => viewModel.Dispose();
        // A drive may have been connected, or songs copied in, while another window was in front.
        Activated += (_, _) => viewModel.WindowActivated();
        ContentRendered += OnFirstRendered;
    }

    /// <summary>A new "Minutes between backups" counts at once for the song that is open; an empty name says that all settings are new (Reset all settings).</summary>
    private void OnBackupMinutesChanged(object? sender, PropertyChangedEventArgs eventArgs)
    {
        if (eventArgs.PropertyName is "" or nameof(SettingsViewModel.BackupMinutes))
        {
            viewModel.Editor.ApplyBackupInterval();
        }
    }

    /// <summary>The title names the open file while the Editor is on show; a screen reader reads it when asked where it is.</summary>
    private void ShowWindowTitle()
    {
        var editor = viewModel.Editor;
        Title = Core.Editing.EditorSaving.WindowTitle(viewModel.ShowEditorArea && editor.HasSong, editor.ShownFilePath, editor.SongTitle, productTitle);
    }

    /// <summary>Full screen (the Editor's View menu): the window loses its frame and covers the screen; turned off, it gets its frame, size and state back.</summary>
    private void OnEditorChanged(object? sender, PropertyChangedEventArgs eventArgs)
    {
        if (eventArgs.PropertyName is nameof(EditorViewModel.HasSong) or nameof(EditorViewModel.SongTitle) or nameof(EditorViewModel.ShownFilePath))
        {
            ShowWindowTitle();
        }

        if (eventArgs.PropertyName != nameof(EditorViewModel.IsFullScreen))
        {
            return;
        }

        if (viewModel.Editor.IsFullScreen)
        {
            styleBeforeFullScreen = WindowStyle;
            stateBeforeFullScreen = WindowState;
            resizeBeforeFullScreen = ResizeMode;
            // Back to Normal first, so the window is maximised over the whole screen (the taskbar too) once the frame is gone.
            WindowState = WindowState.Normal;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            WindowState = WindowState.Maximized;
            return;
        }

        // Normal first: a window that stays "maximised" is not sized for the work area again, so it would go on covering the taskbar.
        WindowState = WindowState.Normal;
        WindowStyle = styleBeforeFullScreen;
        ResizeMode = resizeBeforeFullScreen;
        WindowState = stateBeforeFullScreen;
    }

    /// <summary>Full screen ends before the window's place is saved, so the saved place is the window's own and not the whole screen.</summary>
    private void LeaveFullScreen() => viewModel.Editor.IsFullScreen = false;

    private EditorView CreateEditorPage()
    {
        var page = new EditorView();
        if (layoutMode is { } mode)
        {
            page.ApplyLayout(mode, isLowWindow);
        }

        return page;
    }

    private AudioView CreateAudioPage()
    {
        var page = new AudioView();
        if (layoutMode is { } mode)
        {
            page.ApplyLayout(mode);
        }

        return page;
    }

    /// <summary>Once the window is on screen: offers the backup copies a crash left behind (a question needs a window to sit on).</summary>
    private void OnFirstRendered(object? sender, EventArgs eventArgs)
    {
        ContentRendered -= OnFirstRendered;
        PerfLog.StartupMark("first window shown");
        PerfProbes.StartHeartbeat(Dispatcher);
        // What the first window does not need is made now, beside it: the Editor's key table (about 40 ms) and the look for MIDI keyboards (about 100 ms).
        _ = Task.Run(() => EditorKeys.All);
        viewModel.Midi.StartLooking();
        if (CrashLog.TakeUnseenCloseLog().Length > 0)
        {
            Dialogs.ShowClosedLastTime();
        }

        viewModel.OfferBackups();
    }

    /// <summary>The window is sized and placed here, once it exists and before it is shown (see WindowPlacementKeeper).</summary>
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        WindowPlacementKeeper.Restore(this, windowStore);
        // Another screen, or another scaling of this one, allows another smallest size.
        DpiChanged += (_, _) => WindowPlacementKeeper.FitMinimum(this);
        LocationChanged += (_, _) => WindowPlacementKeeper.FitMinimum(this);
        ApplyLayout(Width, Height);
        SizeChanged += (_, sizeEvent) => ApplyLayout(sizeEvent.NewSize.Width, sizeEvent.NewSize.Height);
    }

    /// <summary>
    /// A wide window has the steps in a column of 440 px next to the results (400 px under 1400 px). Under 1100 px the results go below the
    /// steps, each step is one line (the hints and quick choices are left out) and, while All settings is open, the settings take the whole
    /// window. Under 800 px high the step cards drop their descriptions. The sizes are in WindowLayout; the other areas follow the same mode.
    /// </summary>
    private void ApplyLayout(double windowWidth, double windowHeight)
    {
        LayoutMode mode = WindowLayout.ModeForWidth(windowWidth);
        bool isCompact = mode == LayoutMode.Compact;
        bool hideDescriptions = WindowLayout.HidesStepDescriptions(mode, windowHeight);
        bool settingsFillWindow = isCompact && viewModel.IsSettingsOpen;

        // The stacked (compact) page spans all three columns, so they take no width of their own there: the page is as wide as the window.
        StartColumn.Width = new GridLength(isCompact ? 0 : WindowLayout.StartColumnWidth(mode));
        StartGapColumn.Width = new GridLength(isCompact ? 0 : WindowLayout.StartGapWidth);
        ResultsColumn.MinWidth = isCompact ? 0 : WindowLayout.ResultsMinimumWidth;
        layoutMode = mode;
        isLowWindow = WindowLayout.IsLow(windowHeight);
        FitHeader();
        (EditorArea.Page as EditorView)?.ApplyLayout(mode, isLowWindow);
        (AudioArea.Page as AudioView)?.ApplyLayout(mode);

        Grid.SetColumn(LeftPanel, 0);
        Grid.SetColumnSpan(LeftPanel, isCompact ? 3 : 1);
        Grid.SetRow(LeftPanel, 0);
        Grid.SetRowSpan(LeftPanel, isCompact ? 1 : 3);
        Grid.SetColumn(RunArea, isCompact ? 0 : 2);
        Grid.SetColumnSpan(RunArea, isCompact ? 3 : 1);
        Grid.SetRow(RunArea, isCompact ? 2 : 0);
        Grid.SetRowSpan(RunArea, isCompact ? 1 : 3);
        ContentTopRow.Height = isCompact && !settingsFillWindow ? GridLength.Auto : new GridLength(1, GridUnitType.Star);
        ContentGapRow.Height = new GridLength(isCompact ? 12 : 0);
        ContentBottomRow.Height = isCompact && !settingsFillWindow ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        StepsRow.Height = isCompact && !settingsFillWindow ? GridLength.Auto : new GridLength(1, GridUnitType.Star);
        RunArea.Visibility = settingsFillWindow ? Visibility.Collapsed : Visibility.Visible;
        // A narrow window fits the window; only when the steps, notices and a table of 3 rows and the Now playing bar do not fit, the page scrolls.
        isCompactPage = isCompact && !settingsFillWindow;
        ContentScroll.VerticalScrollBarVisibility = isCompactPage ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
        ResultsCard.MinHeight = isCompactPage ? LeastResultsCardHeight() : 0;
        ArrangeBars(isCompact);
        FitCompactPage();

        foreach (Border card in StepsPanel.Children.OfType<Border>())
        {
            ArrangeStepCard(card, isCompact, hideDescriptions);
        }

        // The last card has no space under it, so the steps need no scroll bar when they fit.
        StepsPanel.Children.OfType<Border>().Last().Margin = new Thickness(0);
    }

    /// <summary>
    /// One line each: the action bar loses its card and caption (it sits under the steps, as in the narrow mock-up), and the
    /// progress card that still says "No run yet" is one line.
    /// </summary>
    private void ArrangeBars(bool isCompact)
    {
        if (isCompact)
        {
            ActionBar.Background = System.Windows.Media.Brushes.Transparent;
            ActionBar.BorderThickness = new Thickness(0);
            ActionBar.Padding = new Thickness(0);
            ActionBar.Margin = new Thickness(0, 8, 0, 0);
            ResultsHeader.Margin = new Thickness(12, 6, 12, 2);
            ChipsRow.Margin = new Thickness(0, 4, 0, 0);
            DetailsFooter.Visibility = Visibility.Collapsed;
            BarDetailsLink.Visibility = Visibility.Visible;
            BarDetailsHyperlink.Focusable = true;
            CardTitleText.FontSize = (double)FindResource("BodyFontSize");
            nowPlayingOneLineHeight = CompactBarHeight;
            DetailsStrip.MaxHeight = CompactDetailsHeight;
            DetailsStrip.Margin = new Thickness(16, 4, 16, 0);
            NowPlayingBar.Margin = new Thickness(0);
            JumpHintText.Visibility = Visibility.Collapsed;
        }
        else
        {
            ActionBar.ClearValue(Border.BackgroundProperty);
            ActionBar.ClearValue(Border.BorderThicknessProperty);
            ActionBar.Padding = new Thickness(12);
            ActionBar.Margin = new Thickness(0, 12, 0, 0);
            ResultsHeader.Margin = new Thickness(16, 12, 16, 8);
            ChipsRow.Margin = new Thickness(0, 12, 0, 0);
            DetailsFooter.Visibility = Visibility.Visible;
            BarDetailsLink.Visibility = Visibility.Collapsed;
            BarDetailsHyperlink.Focusable = false;
            CardTitleText.FontSize = (double)FindResource("SubtitleFontSize");
            nowPlayingOneLineHeight = BarHeight;
            DetailsStrip.MaxHeight = DetailsHeight;
            DetailsStrip.Margin = new Thickness(16, 8, 16, 0);
            NowPlayingBar.Margin = new Thickness(0, 8, 0, 0);
            JumpHintText.Visibility = Visibility.Visible;
        }

        // The notices above the table sit closer together in the narrow layout.
        foreach (InfoBar notice in NoticesPanel.Children.OfType<InfoBar>()
            .Concat(RunArea.Children.OfType<InfoBar>()))
        {
            notice.Margin = new Thickness(0, 0, 0, isCompact ? 6 : 12);
        }

        ActionBarCaptionText.Visibility = isCompact ? Visibility.Collapsed : Visibility.Visible;
        ArrangeNowPlayingBar();
    }

    private void OnNowPlayingBarResized()
    {
        if (WindowLayout.NowPlayingNeedsTwoLines(NowPlayingBar.ActualWidth) == nowPlayingHasTwoLines)
        {
            return;
        }

        ArrangeNowPlayingBar();
        QueueFitCompactPage();
    }

    /// <summary>
    /// A narrow results card puts Loop, Speed and Count-in on a second line under the title and notes, gives the title less width and drops
    /// the drag hint above the table, so no part is cut off. A wide card keeps the one-line bar.
    /// </summary>
    private void ArrangeNowPlayingBar()
    {
        nowPlayingHasTwoLines = WindowLayout.NowPlayingNeedsTwoLines(NowPlayingBar.ActualWidth);
        NowPlayingBar.Height = nowPlayingOneLineHeight + (nowPlayingHasTwoLines ? WindowLayout.PracticeLineHeight : 0);
        NowPlayingTitleColumn.Width = new GridLength(WindowLayout.NowPlayingTitleColumnWidth(nowPlayingHasTwoLines));
        DragHint.Margin = new Thickness(nowPlayingHasTwoLines ? 0 : 12, 0, 0, 0);
        DragHint.MaxWidth = nowPlayingHasTwoLines ? 0 : double.PositiveInfinity;
        Grid.SetRow(PracticeControls, nowPlayingHasTwoLines ? 1 : 0);
        Grid.SetColumn(PracticeControls, nowPlayingHasTwoLines ? 1 : 3);
        Grid.SetColumnSpan(PracticeControls, nowPlayingHasTwoLines ? 3 : 1);
        PracticeControls.Margin = nowPlayingHasTwoLines ? new Thickness(52, 0, 0, 8) : new Thickness(0, 0, 12, 0);
    }

    /// <summary>The height of one notice: the notices never get less than this, however small the window is.</summary>
    private const double LeastNoticesHeight = 90;

    /// <summary>In the wide layout the notices leave the results card its least height; the narrow page scrolls as a whole instead.</summary>
    private void LimitNoticesHeight() => NoticesScroll.MaxHeight = isCompactPage
        ? double.PositiveInfinity
        : Math.Max(LeastNoticesHeight, RunArea.ActualHeight - LeastResultsCardHeight());

    /// <summary>Notices with nothing to scroll hand the wheel on, so it still moves the narrow page.</summary>
    private void OnNoticesMouseWheel(object sender, System.Windows.Input.MouseWheelEventArgs eventArgs)
    {
        if (NoticesScroll.ScrollableHeight > 0)
        {
            return;
        }

        eventArgs.Handled = true;
        ContentScroll.ScrollToVerticalOffset(ContentScroll.VerticalOffset - eventArgs.Delta);
    }

    /// <summary>
    /// The narrow page is as tall as the window, or taller when the steps, the notices and a table of 3 rows need more
    /// (then it scrolls and nothing is cut off). The table fills what is left.
    /// </summary>
    private void QueueFitCompactPage()
    {
        if (fitQueued)
        {
            return;
        }

        // The row heights are final only after the layout pass that reported the change.
        fitQueued = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            fitQueued = false;
            FitCompactPage();
        });
    }

    /// <summary>
    /// The card at its smallest: its header, the table header with 3 rows (or the first-run text and Get started list, when they show), the details
    /// strip when it shows, and the Now playing bar, which is never cut off (the page scrolls instead).
    /// </summary>
    private double LeastResultsCardHeight()
    {
        double header = ResultsHeader.ActualHeight + ResultsHeader.Margin.Top + ResultsHeader.Margin.Bottom;
        double details = DetailsStrip.IsVisible ? DetailsStrip.ActualHeight + DetailsStrip.Margin.Top : 0;
        double footer = DetailsFooter.IsVisible ? DetailsFooter.ActualHeight : 0;
        double rows = CompactMinimumRows * TableRowHeight;
        if (GettingStartedPanel.IsVisible)
        {
            double marginAround = GettingStartedBody.Margin.Top + GettingStartedBody.Margin.Bottom;
            rows = Math.Max(rows, FirstRunExampleHeight + GettingStartedBody.ActualHeight + marginAround);
        }

        return header + TableHeaderHeight + rows + details + NowPlayingBar.Height + NowPlayingBar.Margin.Top + footer;
    }

    private void FitCompactPage()
    {
        LimitNoticesHeight();
        if (!isCompactPage)
        {
            ContentGrid.ClearValue(HeightProperty);
            return;
        }

        double sizedByContent = RunArea.RowDefinitions.Take(1).Sum(row => row.ActualHeight);
        double cardMinHeight = LeastResultsCardHeight();
        ResultsCard.MinHeight = cardMinHeight;
        double needed = LeftPanel.ActualHeight + ContentGapRow.Height.Value + sizedByContent + cardMinHeight;
        double viewport = ContentScroll.ViewportHeight > 0 ? ContentScroll.ViewportHeight : ContentScroll.ActualHeight;
        double height = Math.Max(viewport, needed);
        if (double.IsNaN(ContentGrid.Height) || Math.Abs(ContentGrid.Height - height) > 0.5)
        {
            ContentGrid.Height = height;
        }
    }

    /// <summary>A folder box shows the end of its path (the part that tells folders apart) while nobody is typing in it.</summary>
    private void OnFolderBoxChanged(object sender, RoutedEventArgs eventArgs)
    {
        if (sender is not System.Windows.Controls.TextBox box)
        {
            return;
        }

        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (!box.IsKeyboardFocused)
            {
                box.ScrollToHorizontalOffset(double.MaxValue);
            }
        });
    }

    /// <summary>A songs folder typed into the box counts as chosen when the box is left.</summary>
    private void OnSongsFolderBoxLostFocus(object sender, RoutedEventArgs eventArgs)
    {
        _ = viewModel.FollowMovedSongs();
        OnFolderBoxChanged(sender, eventArgs);
    }

    /// <summary>A save folder box left empty gets the default folder again, so the box always holds a usable folder.</summary>
    private void OnSaveFolderBoxLostFocus(object sender, RoutedEventArgs eventArgs)
    {
        viewModel.FillInEmptySaveFolder();
        OnFolderBoxChanged(sender, eventArgs);
    }

    private static void ArrangeStepCard(Border card, bool isCompact, bool hideDescription)
    {
        var grid = (Grid)card.Child;
        card.Padding = isCompact ? new Thickness(12, 6, 12, 6) : new Thickness(16, 12, 16, 12);
        card.Margin = new Thickness(0, 0, 0, isCompact ? 8 : 12);
        grid.ColumnDefinitions[1].Width = isCompact ? new GridLength(112) : GridLength.Auto;
        foreach (FrameworkElement part in grid.Children.OfType<FrameworkElement>())
        {
            // The number circle (28 px) and the title line up with the 36 px box beside them.
            if (part is ContentControl badge)
            {
                badge.Margin = new Thickness(0, isCompact ? 4 : 0, 12, 0);
            }

            switch (part.Tag as string)
            {
                case TitlePart:
                    Grid.SetColumnSpan(part, isCompact ? 1 : 2);
                    part.VerticalAlignment = isCompact ? VerticalAlignment.Top : VerticalAlignment.Center;
                    part.Margin = new Thickness(0, isCompact ? 8 : 0, 0, 0);
                    SetVisible(part, HintPart, !hideDescription);
                    SetVisible(part, CompactCountPart, isCompact);
                    break;
                case BodyPart:
                    Grid.SetRow(part, isCompact ? 0 : 1);
                    Grid.SetColumn(part, isCompact ? 2 : 1);
                    Grid.SetColumnSpan(part, isCompact ? 1 : 2);
                    part.Margin = new Thickness(0, isCompact ? 0 : 12, 0, 0);
                    part.VerticalAlignment = VerticalAlignment.Top;
                    SetVisible(part, ExtraPart, !isCompact);
                    SetDropZoneHeight(part, isCompact);
                    break;
            }
        }
    }

    /// <summary>Shows or hides the parts of a card (one level down) that carry the given tag.</summary>
    private static void SetVisible(FrameworkElement container, string tag, bool isVisible)
    {
        if (container is not Panel panel)
        {
            return;
        }

        foreach (FrameworkElement child in panel.Children.OfType<FrameworkElement>().Where(child => child.Tag as string == tag))
        {
            // Shown means "as the part decides itself" (the song count is empty, so it stays hidden), not a forced Visible.
            if (isVisible)
            {
                child.ClearValue(VisibilityProperty);
            }
            else
            {
                child.Visibility = Visibility.Collapsed;
            }
        }
    }

    private static void SetDropZoneHeight(FrameworkElement body, bool isCompact)
    {
        if (body is Panel panel && panel.Children.OfType<System.Windows.Controls.Button>().FirstOrDefault(button => button.Tag as string == DropZonePart) is { } zone)
        {
            zone.Height = isCompact ? CompactDropZoneHeight : DropZoneHeight;
        }
    }

    private bool isLowWindow;

    /// <summary>
    /// The header hides behind All settings, and while the Editor shows in a low window; its Help and All settings buttons then stand at the
    /// foot of the rail. A button that had the keyboard hands it to its twin.
    /// </summary>
    private void FitHeader()
    {
        bool isOnRail = isLowWindow && viewModel.ShowEditorArea;
        var twin = TwinOfFocusedButton(isOnRail);
        Header.Visibility = viewModel.ShowSteps && !isOnRail ? Visibility.Visible : Visibility.Collapsed;
        RailFoot.Visibility = isOnRail ? Visibility.Visible : Visibility.Collapsed;
        if (twin is not null)
        {
            UpdateLayout();
            twin.Focus();
        }
    }

    private System.Windows.Controls.Button? TwinOfFocusedButton(bool isOnRail)
    {
        var focused = System.Windows.Input.Keyboard.FocusedElement;
        var help = isOnRail ? HeaderHelpButton : RailHelpButton;
        var settings = isOnRail ? SettingsButton : RailSettingsButton;
        if (ReferenceEquals(focused, help))
        {
            return isOnRail ? RailHelpButton : HeaderHelpButton;
        }

        if (ReferenceEquals(focused, settings))
        {
            return isOnRail ? RailSettingsButton : SettingsButton;
        }

        return null;
    }

    /// <summary>A button with a menu (Help, More, the three dots) opens it below itself (a menu outside the window's tree needs its data set here).</summary>
    private void OnMenuButtonClick(object sender, RoutedEventArgs eventArgs)
    {
        if (sender is not System.Windows.Controls.Button { ContextMenu: { } menu } button)
        {
            return;
        }

        menu.PlacementTarget = button;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        menu.DataContext = DataContext;
        menu.IsOpen = true;
    }

    /// <summary>The keys of the Everywhere group of AppKeys (help, settings, the areas, this list) work wherever the keyboard is in the window.</summary>
    private void BindEverywhereKeys()
    {
        foreach (AppKey appKey in AppKeys.All.Where(appKey => appKey.Group == AppKeys.EverywhereGroup).Append(AppKeys.ShortcutsSecondKey))
        {
            var key = Enum.Parse<System.Windows.Input.Key>(appKey.KeyName);
            var modifiers = appKey.Ctrl ? System.Windows.Input.ModifierKeys.Control : System.Windows.Input.ModifierKeys.None;
            InputBindings.Add(new System.Windows.Input.KeyBinding(CommandOf(appKey.Action), key, modifiers));
        }
    }

    private System.Windows.Input.ICommand CommandOf(AppKeyAction action) => action switch
    {
        AppKeyAction.Guide => viewModel.OpenGuideHereCommand,
        AppKeyAction.Settings => viewModel.ToggleSettingsCommand,
        AppKeyAction.Shortcuts => viewModel.ShowShortcutsCommand,
        AppKeyAction.StartArea => viewModel.SelectStartCommand,
        AppKeyAction.EditorArea => viewModel.SelectEditorCommand,
        AppKeyAction.AudioArea => viewModel.SelectAudioCommand,
        _ => throw new ArgumentOutOfRangeException(nameof(action), action, "This key is not bound by the window."),
    };

    /// <summary>
    /// F5 runs Preview and Ctrl+Enter runs Process (the Start keys of AppKeys), wherever the keyboard focus is. This is checked while
    /// the key tunnels down, because a focused button or the results table would otherwise take Enter before a key binding saw it.
    /// </summary>
    protected override void OnPreviewKeyDown(System.Windows.Input.KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        // While the Editor keys page waits for a new key, no key is a command of the window.
        if (viewModel.EditorKeyList.IsChanging)
        {
            return;
        }

        // A held key of the window acts once: the repeated message goes no further.
        if (e.IsRepeat && AppKeys.ActsOncePerPress(e.Key.ToString(), System.Windows.Input.Keyboard.Modifiers == System.Windows.Input.ModifierKeys.Control))
        {
            e.Handled = true;
            return;
        }

        // The Editor's keys for Open and Save also work while the keyboard is on a button of the window's header or nowhere.
        if (viewModel.ShowEditorArea && !EditorArea.IsKeyboardFocusWithin && EditorArea.Page is EditorView editor && editor.RunFileKey(e))
        {
            e.Handled = true;
            return;
        }

        var modifiers = System.Windows.Input.Keyboard.Modifiers;
        AppKey? appKey = modifiers is System.Windows.Input.ModifierKeys.None or System.Windows.Input.ModifierKeys.Control
            ? AppKeys.Find(e.Key.ToString(), modifiers == System.Windows.Input.ModifierKeys.Control)
            : null;
        bool isPreviewKey = appKey?.Action == AppKeyAction.Preview;
        bool isProcessKey = appKey?.Action == AppKeyAction.Process;
        // F5 and Ctrl+Enter belong to the Start area; elsewhere they must not start a run on the hidden page.
        if (!viewModel.ShowStartArea || e.IsRepeat || !(isPreviewKey || isProcessKey))
        {
            return;
        }

        e.Handled = true;
        System.Windows.Input.ICommand command = isPreviewKey ? viewModel.PreviewCommand : viewModel.ProcessCommand;
        if (command.CanExecute(null))
        {
            command.Execute(null);
            return;
        }

        SayWhyNotReady();
    }

    // A key that cannot run says why, as the greyed button's tooltip does, and goes to the folder that is missing.
    private void SayWhyNotReady()
    {
        string reason = viewModel.NotReadyText;
        if (reason.Length == 0)
        {
            return;
        }

        ResultsToast.Show(reason, canUndo: false);
        if (viewModel.IsSongsFolderWrong)
        {
            UIElement songs = ChooseSongsFolderButton.IsVisible ? ChooseSongsFolderButton : SongsFolderBox;
            songs.Focus();
        }
        else if (viewModel.IsSaveFolderWrong)
        {
            SaveFolderBox.Focus();
        }
    }

    private void OnEditorTipGotIt(object? sender, EventArgs eventArgs) => viewModel.DismissEditorTipCommand.Execute(null);

    private void OnAudioTipGotIt(object? sender, EventArgs eventArgs) => viewModel.DismissAudioTipCommand.Execute(null);

    /// <summary>A folder (or a song file, which stands for its folder) dragged over the first step is accepted while nothing is running.</summary>
    private void OnSongsFolderDragOver(object sender, DragEventArgs eventArgs)
    {
        // Parts dragged out of the results table are never a new songs folder.
        bool canDrop = viewModel.IsIdle && eventArgs.Data.GetDataPresent(DataFormats.FileDrop) && !eventArgs.Data.GetDataPresent(OwnDragFormat);
        eventArgs.Effects = canDrop ? DragDropEffects.Link : DragDropEffects.None;
        eventArgs.Handled = true;
    }

    private void OnSongsFolderDrop(object sender, DragEventArgs eventArgs)
    {
        eventArgs.Handled = true;
        if (!viewModel.IsIdle || eventArgs.Data.GetData(DataFormats.FileDrop) is not string[] { Length: > 0 } paths)
        {
            return;
        }

        ShowSongsFolderDrop(false);
        var (folder, note) = DroppedSongsFolder.Take(paths, Directory.Exists);
        if (folder.Length > 0)
        {
            AfterDrop.Run(this, () => SongsFolderBox.Focus(), () => viewModel.UseDroppedFolder(folder, note));
        }
        else
        {
            viewModel.SayDropNotTaken(note);
        }
    }

    private void OnSongsFolderDragEnter(object sender, DragEventArgs eventArgs)
    {
        bool canDrop = viewModel.IsIdle && eventArgs.Data.GetDataPresent(DataFormats.FileDrop) && !eventArgs.Data.GetDataPresent(OwnDragFormat);
        // The border shows only for a drop that gives a folder; other files can still be dropped, and the line under the box says why not.
        ShowSongsFolderDrop(canDrop && GivesAFolder(eventArgs.Data));
    }

    /// <summary>The answer for the files dragged in last: the drag enters every part of the card, and the disk is asked only once.</summary>
    private (string Paths, bool GivesAFolder) dragAnswer = ("", false);

    private bool GivesAFolder(IDataObject data)
    {
        if (data.GetData(DataFormats.FileDrop) is not string[] { Length: > 0 } paths)
        {
            return false;
        }

        string key = string.Join('|', paths);
        if (key != dragAnswer.Paths)
        {
            dragAnswer = (key, DroppedSongsFolder.Take(paths, Directory.Exists).Folder.Length > 0);
        }

        return dragAnswer.GivesAFolder;
    }

    private void OnSongsFolderDragLeave(object sender, DragEventArgs eventArgs) => ShowSongsFolderDrop(false);

    /// <summary>While a folder is dragged over the first card it gets the accent border and the hover tint, so it shows it takes the drop.</summary>
    private void ShowSongsFolderDrop(bool isOver) => DropHighlight.Show(SongsCard, isOver);

    /// <summary>Ctrl+F in the results area (the search box, the chips, the table) moves the keyboard to "Find a song or part".</summary>
    private void OnResultsAreaKeyDown(object sender, System.Windows.Input.KeyEventArgs eventArgs)
    {
        bool isFindKey = eventArgs.Key == System.Windows.Input.Key.F && System.Windows.Input.Keyboard.Modifiers == System.Windows.Input.ModifierKeys.Control;
        if (!isFindKey || !ResultSearchBox.IsVisible)
        {
            return;
        }

        eventArgs.Handled = true;
        ResultSearchBox.Focus();
        ResultSearchBox.SelectAll();
    }

    /// <summary>The search box gets the keyboard as soon as the preset list opens, so typing starts at once.</summary>
    private void OnPresetListOpened(object? sender, EventArgs eventArgs)
    {
        // A search or arrow keys in an earlier opening may have moved the selection away from the chosen preset.
        System.Windows.Data.BindingOperations.GetBindingExpression(PresetList, System.Windows.Controls.Primitives.Selector.SelectedValueProperty)?.UpdateTarget();
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            PresetSearchBox.Focus();
            System.Windows.Input.Keyboard.Focus(PresetSearchBox);
        });
    }

    // The cross hides the list it sits in: a keyboard on it goes to the search box, or to Process before there are results.
    private void OnGetStartedCloseClick(object sender, RoutedEventArgs eventArgs)
    {
        if (sender is Button { IsKeyboardFocused: true })
        {
            Control next = ResultSearchBox.IsVisible ? ResultSearchBox : ProcessButton;
            Dispatcher.BeginInvoke(DispatcherPriority.Background, () => next.Focus());
        }
    }

    // A preset list that closed under the keyboard gives it back to the button that opens the list.
    private void ChoosePresetAndReturn(PresetInfo preset)
    {
        viewModel.ChoosePreset(preset);
        PresetButton.Focus();
    }

    private void ClosePresetListAndReturn()
    {
        viewModel.IsPresetListOpen = false;
        PresetButton.Focus();
    }

    /// <summary>In the search box: Enter picks the first preset in the list, Down moves into the list, Esc closes it.</summary>
    private void OnPresetSearchKeyDown(object sender, System.Windows.Input.KeyEventArgs eventArgs)
    {
        switch (eventArgs.Key)
        {
            case System.Windows.Input.Key.Enter:
                eventArgs.Handled = true;
                if (viewModel.PresetView.Cast<PresetInfo>().FirstOrDefault() is { } first)
                {
                    ChoosePresetAndReturn(first);
                }

                break;
            case System.Windows.Input.Key.Down:
                eventArgs.Handled = true;
                FocusPresetListItem();
                break;
            case System.Windows.Input.Key.Escape:
                eventArgs.Handled = true;
                ClosePresetListAndReturn();
                break;
        }
    }

    /// <summary>Puts the keyboard on the chosen preset in the list (or the first one), so the arrow keys go on from there.</summary>
    private void FocusPresetListItem()
    {
        if (PresetList.Items.Count == 0)
        {
            return;
        }

        int index = Math.Max(PresetList.SelectedIndex, 0);
        PresetList.SelectedIndex = index;
        PresetList.UpdateLayout();
        // The list is grouped, so its own generator hands out the group headers; the row is found in the visual tree.
        FindListBoxItem(PresetList, PresetList.SelectedItem)?.Focus();
    }

    private static ListBoxItem? FindListBoxItem(DependencyObject parent, object? item)
    {
        for (int position = 0; position < VisualTreeHelper.GetChildrenCount(parent); position++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(parent, position);
            if (child is ListBoxItem row && ReferenceEquals(row.DataContext, item))
            {
                return row;
            }

            ListBoxItem? found = FindListBoxItem(child, item);
            if (found != null)
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>In the list: Enter picks the preset the arrow keys stopped on, Esc closes the list. Space stays with the list, where it belongs to a typed name.</summary>
    private void OnPresetListKeyDown(object sender, System.Windows.Input.KeyEventArgs eventArgs)
    {
        if (eventArgs.Key == System.Windows.Input.Key.Escape)
        {
            eventArgs.Handled = true;
            ClosePresetListAndReturn();
            return;
        }

        if (eventArgs.Key == System.Windows.Input.Key.Enter && PresetList.SelectedItem is PresetInfo preset)
        {
            eventArgs.Handled = true;
            ChoosePresetAndReturn(preset);
        }
    }

    /// <summary>A click on a preset picks it (arrow keys only move the mark, so they never change the settings).</summary>
    private void OnPresetItemClick(object sender, System.Windows.Input.MouseButtonEventArgs eventArgs)
    {
        if (sender is ListBoxItem { DataContext: PresetInfo preset })
        {
            eventArgs.Handled = true;
            ChoosePresetAndReturn(preset);
        }
    }

    /// <summary>
    /// In the table: Space on a part does what the Play button does; on a song row it opens or closes the song. Right opens
    /// a song, Left closes it (on a part it goes back to its song row). Enter opens the row's file in the Editor.
    /// </summary>
    private void OnPartsKeyDown(object sender, System.Windows.Input.KeyEventArgs eventArgs)
    {
        // Tab puts the keyboard on a cell of the first row without choosing the row; the keys then work on that row.
        if (viewModel.SelectedResult == null && System.Windows.Input.Keyboard.FocusedElement is FrameworkElement { DataContext: ResultRow focusedRow }
            && eventArgs.Key is System.Windows.Input.Key.Space or System.Windows.Input.Key.Right or System.Windows.Input.Key.Left
                or System.Windows.Input.Key.Enter or System.Windows.Input.Key.Apps)
        {
            viewModel.SelectedResult = focusedRow;
        }

        ResultRow? row = viewModel.SelectedResult;
        switch (eventArgs.Key)
        {
            case System.Windows.Input.Key.Space when row is { IsSongRow: true }:
                eventArgs.Handled = true;
                viewModel.SetSongOpen(row, !row.IsExpanded);
                KeepFocusOn(row);
                break;
            case System.Windows.Input.Key.Space:
                OnPlayKeyDown(sender, eventArgs);
                break;
            case System.Windows.Input.Key.Enter when System.Windows.Input.Keyboard.Modifiers == System.Windows.Input.ModifierKeys.None:
                // Handled in every case: the grid's own Enter would only move to the next row (the table is read-only, there is no cell to edit).
                eventArgs.Handled = true;
                if (viewModel.OpenInEditorCommand.CanExecute(null))
                {
                    viewModel.OpenInEditorCommand.Execute(null);
                }

                break;
            case System.Windows.Input.Key.Right when row is { IsSongRow: true }:
                eventArgs.Handled = true;
                viewModel.SetSongOpen(row, true);
                KeepFocusOn(row);
                break;
            case System.Windows.Input.Key.Left when row != null:
                eventArgs.Handled = true;
                if (viewModel.SongRowOf(row) is { } songRow)
                {
                    viewModel.SetSongOpen(songRow, false);
                    viewModel.SelectedResult = songRow;
                    KeepFocusOn(songRow);
                }

                break;
        }
    }

    /// <summary>Opening or closing a song redraws the rows; the keyboard stays on the row it was on, in view.</summary>
    private void KeepFocusOn(ResultRow row)
    {
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            ResultsGrid.SelectedItem = row;
            ResultsGrid.ScrollIntoView(row);
            ResultsGrid.UpdateLayout();
            ResultsGrid.CurrentCell = new DataGridCellInfo(row, ResultsGrid.Columns[1]);
            // The keyboard goes to a cell of the row, so the arrow keys go on from there (the grid itself would hand them to the next control).
            if (ResultsGrid.ItemContainerGenerator.ContainerFromItem(row) is DataGridRow gridRow && FindCell(gridRow, 1) is { } cell)
            {
                cell.Focus();
            }
            else
            {
                ResultsGrid.Focus();
            }
        });
    }

    private static DataGridCell? FindCell(DependencyObject parent, int index)
    {
        var cells = new List<DataGridCell>();
        CollectCells(parent, cells);
        return index < cells.Count ? cells[index] : null;
    }

    private static void CollectCells(DependencyObject parent, List<DataGridCell> cells)
    {
        for (int position = 0; position < VisualTreeHelper.GetChildrenCount(parent); position++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(parent, position);
            if (child is DataGridCell cell)
            {
                cells.Add(cell);
                continue;
            }

            CollectCells(child, cells);
        }
    }

    /// <summary>Space plays the selected part, like the Play button.</summary>
    private void OnPlayKeyDown(object sender, System.Windows.Input.KeyEventArgs eventArgs)
    {
        if (eventArgs.Key != System.Windows.Input.Key.Space)
        {
            return;
        }

        eventArgs.Handled = true;
        if (viewModel.PlayCommand.CanExecute(null))
        {
            viewModel.PlayCommand.Execute(null);
        }
        else if (!eventArgs.IsRepeat)
        {
            // Why Play is off stands on the screen only, so a screen reader is told.
            Announce(viewModel.PlayToolTip, "PlayOff");
        }
    }

    // ----- Dragging parts out of the table, Copy as MIDI -----

    /// <summary>Marks a drag that starts in the table, so the songs folder card does not take the parts as a new songs folder.</summary>
    private const string OwnDragFormat = "ScoreShaper.PartDrag";

    /// <summary>Where the left button went down, and the row it went down on (null for a press that cannot start a drag).</summary>
    private Point pressPoint;
    private ResultRow? pressedRow;

    /// <summary>A press on a chosen row is held back, so the selection stays for a drag (<see cref="ResultsClick.PressOf"/>); this is what a release without a drag does.</summary>
    private RowPress heldPress;

    /// <summary>True while the chosen rows are put back in another order; the view model is then told once, at the end.</summary>
    private bool isReordering;

    /// <summary>The viewmodel gets the selected rows in table order (the grid lists them in the order they were clicked).</summary>
    private void OnResultsSelectionChanged(object sender, SelectionChangedEventArgs eventArgs)
    {
        if (!isReordering)
        {
            TellChosenRows();
        }
    }

    private void TellChosenRows()
    {
        List<ResultRow> selected = ResultsGrid.SelectedItems.OfType<ResultRow>().ToList();
        if (selected.Count > 1)
        {
            var selectedSet = selected.ToHashSet();
            selected = ResultsGrid.Items.OfType<ResultRow>().Where(selectedSet.Contains).ToList();
        }

        viewModel.SetSelectedRows(selected);
    }

    private void OnResultsMouseDown(object sender, System.Windows.Input.MouseButtonEventArgs eventArgs)
    {
        pressedRow = null;
        heldPress = RowPress.PassOn;
        var source = eventArgs.OriginalSource as DependencyObject;
        // The arrow and play icons, the column header and the scroll bars keep their own clicks.
        bool isOwnClick = FindAncestor<System.Windows.Controls.Button>(source) != null || FindAncestor<System.Windows.Controls.Primitives.DataGridColumnHeader>(source) != null
            || FindAncestor<System.Windows.Controls.Primitives.ScrollBar>(source) != null;
        if (isOwnClick || FindAncestor<DataGridRow>(source) is not { Item: ResultRow row } gridRow)
        {
            return;
        }

        if (ResultsClick.Opens(eventArgs.ClickCount, isOwnClick, row.IsSongRow))
        {
            // Handled, and before the press is noted, so the second press starts no drag.
            eventArgs.Handled = true;
            OpenResultRow(row);
            return;
        }

        pressedRow = row;
        pressPoint = eventArgs.GetPosition(ResultsGrid);
        var modifiers = System.Windows.Input.Keyboard.Modifiers;
        heldPress = ResultsClick.PressOf(gridRow.IsSelected, ResultsGrid.SelectedItems.Count,
            modifiers.HasFlag(System.Windows.Input.ModifierKeys.Control), modifiers.HasFlag(System.Windows.Input.ModifierKeys.Shift));
        eventArgs.Handled = heldPress != RowPress.PassOn;
    }

    /// <summary>A double-click does what Enter does; a row without a file does nothing.</summary>
    private void OpenResultRow(ResultRow row)
    {
        viewModel.SelectedResult = row;
        if (viewModel.OpenInEditorCommand.CanExecute(null))
        {
            viewModel.OpenInEditorCommand.Execute(null);
        }
    }

    /// <summary>A held press that did not turn into a drag does now what a normal click or Ctrl+click does.</summary>
    private void OnResultsMouseUp(object sender, System.Windows.Input.MouseButtonEventArgs eventArgs)
    {
        ResultRow? row = pressedRow;
        RowPress press = heldPress;
        pressedRow = null;
        heldPress = RowPress.PassOn;
        if (row == null)
        {
            return;
        }

        if (press == RowPress.ChooseAloneAtRelease)
        {
            KeepFocusOn(row);
        }
        else if (press == RowPress.TakeOutAtRelease)
        {
            ResultsGrid.SelectedItems.Remove(row);
        }
    }

    private void OnResultsMouseMove(object sender, System.Windows.Input.MouseEventArgs eventArgs)
    {
        if (pressedRow == null || eventArgs.LeftButton != System.Windows.Input.MouseButtonState.Pressed)
        {
            return;
        }

        // Not for the table: it would add the rows the mouse passes to the choice before the drag starts.
        eventArgs.Handled = true;
        Point position = eventArgs.GetPosition(ResultsGrid);
        bool movedFarEnough = Math.Abs(position.X - pressPoint.X) >= SystemParameters.MinimumHorizontalDragDistance
            || Math.Abs(position.Y - pressPoint.Y) >= SystemParameters.MinimumVerticalDragDistance;
        if (movedFarEnough)
        {
            StartDrag();
        }
    }

    /// <summary>Drags the MIDI files of the selected rows; with none to drag the cursor shows "not allowed" and the notice says why.</summary>
    private void StartDrag()
    {
        pressedRow = null;
        heldPress = RowPress.PassOn;
        DragList list = viewModel.GetDragList();
        viewModel.ShowDragNotice(list.LeftOutText);
        if (list.Paths.Count == 0)
        {
            DragDrop.DoDragDrop(ResultsGrid, new DataObject(), DragDropEffects.None);
            return;
        }

        DataObject data = MainViewModel.FileDataOf(list.Paths);
        data.SetData(OwnDragFormat, true);
        DragDropEffects effect = DragDrop.DoDragDrop(ResultsGrid, data, DragDropEffects.Copy);
        if (effect != DragDropEffects.None)
        {
            viewModel.MarkPartsDragged();
        }
    }

    private void OnDragTipGotIt(object? sender, EventArgs eventArgs) => viewModel.DismissDragTipCommand.Execute(null);

    /// <summary>The row whose drag handle the tip points at (the first one that can be dragged), so its handle shows while the tip does.</summary>
    private ResultRow? dragTipRow;

    private ResultRow? FirstDragRow() =>
        viewModel.ShowDragTip ? ResultsGrid.Items.OfType<ResultRow>().FirstOrDefault(row => row.CanDrag) : null;

    /// <summary>Brings the row into sight when the tip appears, and only then: the table must not jump while it is used.</summary>
    private void ShowDragTipRow()
    {
        if (FirstDragRow() is { } row)
        {
            ResultsGrid.ScrollIntoView(row);
            ResultsGrid.UpdateLayout();
        }

        PlaceDragTip();
    }

    /// <summary>Puts the "New: drag parts out" tip under the drag handle of the first part that can be dragged, or hides it while that row is out of sight.</summary>
    private void PlaceDragTip()
    {
        // Scrolling costs nothing once the tip is gone.
        if (!viewModel.ShowDragTip && dragTipRow == null)
        {
            return;
        }

        ResultRow? firstRow = FirstDragRow();
        if (dragTipRow != firstRow)
        {
            if (dragTipRow != null)
            {
                dragTipRow.IsDragTipTarget = false;
            }

            dragTipRow = firstRow;
            if (dragTipRow != null)
            {
                dragTipRow.IsDragTipTarget = true;
            }
        }

        // Hidden on the wrapper, so the binding on the tip itself stays.
        DragTipPlace.Visibility = Visibility.Hidden;
        if (firstRow == null || ResultsGrid.ItemContainerGenerator.ContainerFromItem(firstRow) is not DataGridRow { IsVisible: true } gridRow)
        {
            return;
        }

        Point belowRow = gridRow.TransformToAncestor(ResultsArea).Transform(new Point(0, gridRow.ActualHeight));
        double tableTop = ResultsGrid.TransformToAncestor(ResultsArea).Transform(new Point(0, 0)).Y;
        if (belowRow.Y <= tableTop || belowRow.Y > tableTop + ResultsGrid.ActualHeight)
        {
            return;
        }

        DragTipPlace.Visibility = Visibility.Visible;
        DragTip.Margin = new Thickness(Math.Max(0, belowRow.X), belowRow.Y, 0, 0);
    }

    /// <summary>A right-click on a row that is not selected chooses it first; inside a many-row selection the selection stays.</summary>
    private void OnResultsRightMouseDown(object sender, System.Windows.Input.MouseButtonEventArgs eventArgs)
    {
        if (FindAncestor<DataGridRow>(eventArgs.OriginalSource as DependencyObject) is { Item: ResultRow row })
        {
            ChooseForTheMenu(row);
        }
    }

    /// <summary>
    /// The menu's commands work on the selected item, which the table takes from the row chosen first. So the row the menu is for is chosen
    /// first and the others are added again; a row that is not chosen is chosen alone.
    /// </summary>
    private void ChooseForTheMenu(ResultRow row)
    {
        if (ReferenceEquals(ResultsGrid.SelectedItem, row))
        {
            return;
        }

        if (!ResultsGrid.SelectedItems.Contains(row))
        {
            ResultsGrid.SelectedItem = row;
            return;
        }

        List<ResultRow> order = ResultsClick.ClickedFirst(row, ResultsGrid.SelectedItems.OfType<ResultRow>());
        isReordering = true;
        ResultsGrid.SelectedItems.Clear();
        order.ForEach(chosen => ResultsGrid.SelectedItems.Add(chosen));
        isReordering = false;
        TellChosenRows();
    }

    /// <summary>The menu belongs to the rows: right-click on the header or on empty space opens nothing.</summary>
    private void OnResultsContextMenuOpening(object sender, ContextMenuEventArgs eventArgs)
    {
        if (FindAncestor<DataGridRow>(eventArgs.OriginalSource as DependencyObject) is not { Item: ResultRow row })
        {
            eventArgs.Handled = true;
            return;
        }

        // The menu key (and Shift+F10) gives no place of the mouse: the menu is for the row that has the keyboard.
        if (eventArgs.CursorLeft < 0)
        {
            ChooseForTheMenu(row);
        }
    }

    private void OnResultsCopyCanExecute(object sender, System.Windows.Input.CanExecuteRoutedEventArgs eventArgs)
    {
        // Handled in every case: the grid's own Ctrl+C would copy the cell texts.
        eventArgs.CanExecute = viewModel.CopyAsMidiCommand.CanExecute(null);
        eventArgs.Handled = true;
    }

    private void OnResultsCopyExecuted(object sender, System.Windows.Input.ExecutedRoutedEventArgs eventArgs)
    {
        eventArgs.Handled = true;
        viewModel.CopyAsMidiCommand.Execute(null);
    }

    /// <summary>The nearest element of the given kind at or above the start (text runs have no visual parent, so the logical tree is used for them).</summary>
    private static T? FindAncestor<T>(DependencyObject? start) where T : DependencyObject
    {
        DependencyObject? current = start;
        while (current != null)
        {
            if (current is T match)
            {
                return match;
            }

            current = current is Visual ? VisualTreeHelper.GetParent(current) : LogicalTreeHelper.GetParent(current);
        }

        return null;
    }

    /// <summary>The Audio area's question, by the same rule for closing and signing out; false keeps the window open.</summary>
    private bool ConfirmLeaveAudio()
    {
        if (viewModel.Audio.ConfirmLeave(closeWhenStopped))
        {
            return true;
        }

        // The reason a song could not be saved stands on the Audio page.
        if (viewModel.Audio.HasSaveProblem)
        {
            viewModel.SelectedArea = AppArea.Audio;
        }

        return false;
    }

    /// <summary>
    /// Windows is shutting down or logging off: WPF does not raise Closing then, so the closing steps run here. The Editor question
    /// can cancel the shutdown; a run and watching are stopped, and the settings and window place are saved either way.
    /// </summary>
    private void OnSessionEnding(object sender, SessionEndingCancelEventArgs eventArgs)
    {
        // First, because Windows may restart while a question below still waits for its answer.
        viewModel.SaveLastSettings();
        if (!viewModel.Editor.ConfirmLeaveAtSessionEnd() || !ConfirmLeaveAudio())
        {
            eventArgs.Cancel = true;
            return;
        }

        // Both questions were answered with yes: closing asks nothing more, and this session's backup copies go, as at any close.
        closeGuard.AgreeLeaving();
        viewModel.Editor.RemoveCopiesOnLeaving();
        if (viewModel.IsWatching)
        {
            viewModel.ToggleWatchCommand.Execute(null);
        }

        if (viewModel.IsRunning)
        {
            viewModel.CancelCommand.Execute(null);
        }

        viewModel.SaveLastSettings();
        LeaveFullScreen();
        WindowPlacementKeeper.Save(this, windowStore);
        // Last, after everything is saved: the stopped run still writes its report and riff list.
        viewModel.WaitForRunningBatch();
    }

    private void OnClosing(object? sender, CancelEventArgs eventArgs)
    {
        // Windows ends the session: everything was asked and saved there.
        if (closeGuard.IsLeavingAgreed)
        {
            return;
        }

        // Unsaved changes in the Editor are asked about first, on every close; Cancel keeps the window open.
        bool isRecording = viewModel.Editor.IsScoreTakeRunning || viewModel.Editor.PianoRoll.IsRecording;
        if (!closeGuard.ConfirmClose(closeWhenStopped, isRecording))
        {
            closeWhenStopped = false;
            eventArgs.Cancel = true;
            return;
        }

        if (!ConfirmLeaveAudio())
        {
            // The window stays, so the next closing is a new one and asks everything again.
            closeWhenStopped = false;
            eventArgs.Cancel = true;
            return;
        }

        // While a run is going, the run question below also covers watching.
        if (viewModel.IsWatching && !viewModel.IsRunning && !closeWhenStopped)
        {
            if (!Dialogs.Ask("Stop watching and close?\n\nWatching is on. Closing ScoreShaper stops it.", "Stop and close"))
            {
                eventArgs.Cancel = true;
                return;
            }

            viewModel.ToggleWatchCommand.Execute(null);
        }

        if (!viewModel.IsRunning)
        {
            viewModel.SaveLastSettings();
            LeaveFullScreen();
            WindowPlacementKeeper.Save(this, windowStore);
            return;
        }

        // Closing in the middle of a run would cut files off and lose the report, so stop properly first.
        eventArgs.Cancel = true;
        if (closeWhenStopped)
        {
            return;
        }

        string watchingText = viewModel.IsWatching ? " Watching stops too." : "";
        string question = viewModel.IsMovingResults
            ? "Stop moving the results and close?\n\nThe move stops after the current group of files. Files already moved stay in the Recycle Bin."
            : $"Stop the run and close?\n\nThe run stops {MainViewModel.AfterThePartBeingWritten}. Files already written and the report are kept.{watchingText}";
        if (viewModel.IsPuttingBack)
        {
            question = "Stop putting the files back and close?\n\nThe files not put back yet stay in the Recycle Bin.";
        }
        bool stop = Dialogs.Ask(question, "Stop and close");
        if (!stop)
        {
            return;
        }

        if (viewModel.IsWatching)
        {
            viewModel.ToggleWatchCommand.Execute(null);
        }

        closeWhenStopped = true;
        if (!viewModel.IsRunning)
        {
            // The run ended while the question was open, so there is nothing left to stop.
            Dispatcher.BeginInvoke(Close);
            return;
        }

        viewModel.CancelCommand.Execute(null);
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs eventArgs)
    {
        // A run or Delete results starts: the toast of the last one is out of date.
        if (eventArgs.PropertyName == nameof(MainViewModel.IsRunning) && viewModel.IsRunning)
        {
            ResultsToast.Dismiss();
            runKeyboard.RunStarts();
        }

        if (eventArgs.PropertyName is nameof(MainViewModel.ShowSteps) or nameof(MainViewModel.ShowEditorArea))
        {
            FitHeader();
        }

        if (eventArgs.PropertyName == nameof(MainViewModel.ShowEditorArea))
        {
            ShowWindowTitle();
        }

        // The View menu that ends full screen is the Editor's, so leaving the Editor ends it.
        if (eventArgs.PropertyName == nameof(MainViewModel.SelectedArea) && viewModel.SelectedArea != AppArea.Editor)
        {
            LeaveFullScreen();
        }

        if (eventArgs.PropertyName == nameof(MainViewModel.IsSettingsOpen))
        {
            ApplyLayout(ActualWidth, ActualHeight);
            KeepKeyboardForSettings();
        }

        if (eventArgs.PropertyName == nameof(MainViewModel.IsKeysViewOpen))
        {
            KeepKeyboardForKeysView();
        }

        bool isKeysViewClosed = eventArgs.PropertyName == nameof(MainViewModel.IsKeysViewOpen) && !viewModel.IsKeysViewOpen;
        if (eventArgs.PropertyName == nameof(MainViewModel.ShowDragTip) || isKeysViewClosed)
        {
            // The tip could not be placed while the table was hidden.
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, ShowDragTipRow);
        }

        if (eventArgs.PropertyName == nameof(MainViewModel.PlayProblem) && viewModel.PlayProblem.Length > 0)
        {
            Announce(viewModel.PlayProblem, "PlayFailed");
        }

        if (eventArgs.PropertyName == nameof(MainViewModel.RunSizeNotice))
        {
            AnnounceChangeOf(RunSizeNoticeText);
        }

        if (eventArgs.PropertyName == nameof(MainViewModel.IsWatching) && viewModel.IsWatching)
        {
            AnnounceChangeOf(WatchingNoticeText);
        }

        if (eventArgs.PropertyName == nameof(MainViewModel.IsStopping) && viewModel.IsStopping)
        {
            AnnounceChangeOf(StoppingNoticeText);
        }

        if (eventArgs.PropertyName == nameof(MainViewModel.IsRunning) && !IsKeyboardFocusWithin && IsActive)
        {
            // A focused control that greys out at the start of a run takes the keyboard focus away; keep it in this window.
            Focus();
        }

        bool runEnded = eventArgs.PropertyName == nameof(MainViewModel.IsRunning) && !viewModel.IsRunning;
        if (runEnded)
        {
            // Delete results ends the same switch; it is no run, and the old run's counts must not be told again.
            if (!viewModel.IsMovingResults)
            {
                AnnounceRunEnd();
            }

            runKeyboard.RunEnded();
        }

        if (runEnded && closeWhenStopped)
        {
            // Close after the run has finished updating the window.
            Dispatcher.BeginInvoke(Close);
        }
    }

    /// <summary>
    /// Closing All settings hides the page that had the keyboard. Back on the front page, the keyboard goes to the gear that
    /// opened the page, so the Tab key goes on from there instead of starting again at the top of the window.
    /// </summary>
    /// <summary>All settings covers the page: what had the keyboard gets it back when the settings close, else the gear.</summary>
    private void KeepKeyboardForSettings()
    {
        if (viewModel.IsSettingsOpen)
        {
            settingsKeyboard.Remember();
            return;
        }

        if (IsLoaded)
        {
            settingsKeyboard.GiveBack(viewModel.IsChoosingArea);
        }
    }

    /// <summary>Choose keys covers the results table: the button that opened it gets the keyboard back, else the table.</summary>
    private void KeepKeyboardForKeysView()
    {
        if (viewModel.IsKeysViewOpen)
        {
            keysViewKeyboard.Remember();
            return;
        }

        keysViewKeyboard.GiveBack(closedForArea: false);
    }

    /// <summary>
    /// The big "Choose a folder" button is replaced by the folder box once a folder is chosen. When the keyboard was on the button,
    /// it goes to the box, so the Tab key goes on from step 1 instead of starting again at the top of the window.
    /// </summary>
    private void OnChooseSongsFolderButtonVisibleChanged(object sender, DependencyPropertyChangedEventArgs eventArgs)
    {
        if (eventArgs.NewValue is false && ChooseSongsFolderButton.IsKeyboardFocusWithin)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Input, () => SongsFolderBox.Focus());
        }
    }

    private void OnSongsFolderPanelGotFocus(object sender, RoutedEventArgs eventArgs) => viewModel.IsSongsFolderInUse = true;

    /// <summary>
    /// Looked at afterwards, as the focus may only move from the box to Change…. The window's focused element is asked, not the keyboard's:
    /// a look into Explorer to copy a path takes the keyboard away, and the empty box must still be there on the way back.
    /// </summary>
    private void OnSongsFolderPanelLostFocus(object sender, RoutedEventArgs eventArgs) =>
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            viewModel.IsSongsFolderInUse = System.Windows.Input.FocusManager.GetFocusedElement(this) is Visual focused
                && (focused == SongsFolderPanel || SongsFolderPanel.IsAncestorOf(focused));
        });

    /// <summary>Tells a screen reader that the text of a live region (a notice) has changed; it speaks it at the next pause.</summary>
    private void AnnounceChangeOf(FrameworkElement notice)
    {
        // The text is set by its binding after this event, so the announcement waits until the text has changed.
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            if (notice.IsVisible)
            {
                UIElementAutomationPeer.CreatePeerForElement(notice)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
            }
        });
    }

    /// <summary>Tells a screen reader a sentence that stands on the screen only.</summary>
    private void Announce(string sentence, string activity) =>
        UIElementAutomationPeer.CreatePeerForElement(this)?.RaiseNotificationEvent(
            AutomationNotificationKind.ActionCompleted, AutomationNotificationProcessing.ImportantMostRecent, sentence, activity);

    /// <summary>The end of a run is told to a screen reader in one sentence, for example "10 songs. Done 9. Failed 1."</summary>
    private void AnnounceRunEnd()
    {
        if (!viewModel.ShowCounts)
        {
            return;
        }

        string summary = $"{viewModel.CardTitle}. {viewModel.DoneLabel} {viewModel.SuccessfulCount}. Failed {viewModel.FailedCount}.";
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
            // The card title is hidden while All settings is open; the window then carries the announcement.
            UIElementAutomationPeer.CreatePeerForElement(CardTitleText.IsVisible ? CardTitleText : this)?.RaiseNotificationEvent(
                AutomationNotificationKind.ActionCompleted, AutomationNotificationProcessing.ImportantMostRecent, summary, "RunFinished"));
    }
}
