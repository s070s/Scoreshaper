using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using GuitarProWizard.App.ViewModels;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Help;
using GuitarProWizard.Core.Layout;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Core.Playback;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App;

/// <summary>The Editor area of the window (see EditorView.xaml): passes the music area's size, wheel, clicks, drags and keys to the view model.</summary>
public partial class EditorView : UserControl
{
    private const int FloatingPanelLayer = 10;
    // The menu bar and the toolbar rows (file row, play row) stay in view; a floating panel covers the notices and the music only.
    private const int ToolbarRows = 3;
    private const int RowsUnderToolbar = 3;
    private const int AllRows = 6;
    private const string CheckMarkIcon = "";
    private const int SidePanelColumn = 2;

    private ButtonBase? pressedButton;
    private bool keyPressedButton;

    /// <summary>The button a key is pressing, and the one that waits for that key to come up.</summary>
    private ButtonBase? buttonPressedByKey;
    private ButtonBase? buttonWaitingForKeyUp;
    private bool menuLineTakesKeyboard;
    private readonly WheelNotches musicWheel = new();
    private LayoutMode? waitingMode;
    private bool filesFloat;
    private bool filesWereShown = true;
    private bool sideFloat;
    private bool sideWasShown = true;
    private bool filesNeedFirstLook;

    public EditorView()
    {
        InitializeComponent();
        SidePanel.GotKeyboardFocus += OnPanelGotKeyboardFocus;
        SidePanel.IsKeyboardFocusWithinChanged += (_, _) => ReleaseDetailsHoldUnlessInUse();
        BuildMenuBar();
        PopupKeyboard.Watch(TracksPopup, FocusMusic);
        BuildChoiceMenu(LineDelayMenu, EditorMenuBar.LineDelayChoices, EditorMenuBar.LineDelayLabel, model => model.LineDelayMilliseconds, (model, value) => model.LineDelayMilliseconds = value);
        BuildChoiceMenu(MetronomeVolumeMenu, EditorMenuBar.MetronomeVolumeChoices, EditorMenuBar.MetronomeVolumeLabel, model => model.MetronomeVolumePercent, (model, value) => model.MetronomeVolumePercent = value);
        BuildChoiceMenu(MetronomeSoundMenu, EditorMenuBar.MetronomeSoundChoices, choice => ClickSounds.Label((ClickSound)choice), model => (int)model.MetronomeSound, (model, value) => model.MetronomeSound = (ClickSound)value);
        BuildChoiceMenu(CountInLengthMenu, EditorMenuBar.CountInBarsChoices, ClickSounds.CountInLabel, model => model.CountInBars, (model, value) => model.CountInBars = value);
        Loaded += OnLoaded;
        IsVisibleChanged += OnVisibleChanged;
        PreviewKeyDown += OnEditorKeyDown;
        PreviewMouseLeftButtonDown += OnEditorMouseDown;
        PreviewMouseLeftButtonUp += OnEditorMouseUp;
        PreviewMouseMove += OnEditorMouseMove;
        LostMouseCapture += OnEditorLostCapture;
        AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler(OnEditorButtonClick));
        // The button itself handles Enter and Space and runs its command there, so these hear the key after the command has run.
        AddHandler(KeyDownEvent, new KeyEventHandler(OnButtonKeyDone), handledEventsToo: true);
        AddHandler(KeyUpEvent, new KeyEventHandler(OnButtonKeyDone), handledEventsToo: true);
        AddHandler(ToggleButton.CheckedEvent, new RoutedEventHandler(OnEditorToggleChanged));
        AddHandler(ToggleButton.UncheckedEvent, new RoutedEventHandler(OnEditorToggleChanged));
        MusicArea.GotKeyboardFocus += (_, _) => RememberMusicPart(MusicPart.Score);
        RollView.GotKeyboardFocus += (_, _) => RememberMusicPart(MusicPart.Roll);
        PerfProbes.WatchInput(this, "Editor");
        // A tool bar that wraps onto a second line leaves the roll less room for notes.
        RollView.ToolBar.SizeChanged += OnSplitRoomChanged;
    }

    private EditorViewModel? Model => MusicArea.DataContext as EditorViewModel;

    // The part of the music that had the keyboard last.
    private MusicPart lastMusicPart = MusicPart.Score;

    // The view model needs it too: the marks of the Technique menu work on the cursor's note only in the score.
    private void RememberMusicPart(MusicPart part)
    {
        lastMusicPart = part;
        if (Model is { } model)
        {
            model.LastMusicPart = part;
        }
    }

    /// <summary>Gives the keyboard back to the music: the score or the piano roll, whichever had it (<see cref="MusicFocus"/>).</summary>
    private void FocusMusic() => FocusMusicFrom(null);

    /// <summary>The same after a click: a button of the piano roll gives the keys to the roll.</summary>
    private void FocusMusicFrom(object? source)
    {
        var musicView = Model?.MusicView ?? MusicViewKind.Score;
        if (MusicFocus.PartFor(musicView, lastMusicPart, IsInRoll(source as DependencyObject)) == MusicPart.Roll)
        {
            RollView.Focus();
            return;
        }

        MusicArea.Focus();
    }

    /// <summary>Whether the element is a part of the piano roll, a list that dropped out of it too.</summary>
    private bool IsInRoll(DependencyObject? element)
    {
        while (element is not null and not EditorView)
        {
            if (element == RollView)
            {
                return true;
            }

            var visualParent = element is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(element) : null;
            element = visualParent ?? LogicalTreeHelper.GetParent(element);
        }

        return false;
    }

    private void OnLoaded(object sender, RoutedEventArgs eventArgs)
    {
        SendSize();
        if (Model is { } model)
        {
            // Loaded can come again (the Editor is shown after another area), so the handlers are never added twice.
            model.SidePanel.FocusRequested -= OnFieldFocusRequested;
            model.SidePanel.FocusRequested += OnFieldFocusRequested;
            model.CommitPendingInput = CommitPanelInput;
            model.Files.TreeHasKeyboard = () => SongTree.IsKeyboardFocusWithin;
            model.PropertyChanged -= OnEditorPropertyChanged;
            model.PropertyChanged += OnEditorPropertyChanged;
            model.PianoRoll.MyScalesRequested -= OpenMyScales;
            model.PianoRoll.MyScalesRequested += OpenMyScales;
            model.PianoRoll.MyScalesPicked -= ChooseRollScale;
            model.PianoRoll.MyScalesPicked += ChooseRollScale;
            model.FretboardPane.MyScalesPicked -= ChoosePaneScale;
            model.FretboardPane.MyScalesPicked += ChoosePaneScale;
            ApplyMusicView();
            if (filesNeedFirstLook)
            {
                filesNeedFirstLook = false;
                _ = model.Files.RefreshAsync();
            }
        }

        if (waitingMode is { } mode)
        {
            ApplyLayout(mode, isLowWindow);
        }
    }

    /// <summary>
    /// The window size decides where the panels live (WindowLayout has the sizes). In a narrow window (1366 px) the files panel is behind the folder
    /// button and the side panel is behind its Details button too: such a panel floats over the music while it is
    /// open, and the music keeps the whole width otherwise. Back in a wider window the panels return to their columns as they were.
    /// </summary>
    public void ApplyLayout(LayoutMode mode, bool isLow)
    {
        bool isLowChanged = isLow != isLowWindow;
        isLowWindow = isLow;
        if (Model is not { } model)
        {
            waitingMode = mode;
            // isLowWindow is set already, so the layout below gets it when the model is there.
            return;
        }

        if (isLowChanged)
        {
            FitSplitView();
        }

        waitingMode = null;
        SidePanel.Width = WindowLayout.SidePanelWidth(mode);
        bool filesBehindButton = WindowLayout.FilesBehindButton(mode);
        FilesFolderToggle.Visibility = filesBehindButton ? Visibility.Visible : Visibility.Collapsed;
        FilesTextToggle.Visibility = filesBehindButton ? Visibility.Collapsed : Visibility.Visible;

        if (filesBehindButton != filesFloat)
        {
            filesFloat = filesBehindButton;
            FloatPanel(FilesHost, filesFloat, HorizontalAlignment.Left, 0, new Thickness(0, 0, 12, 0));
            FilesHost.BorderThickness = new Thickness(0, 0, filesFloat ? 1 : 0, 0);
            FilesHost.Padding = new Thickness(0, 0, filesFloat ? 12 : 0, 0);
            filesWereShown = KeepOrRestoreShown(filesFloat, filesWereShown, model.IsFilesPanelShown, shown => model.IsFilesPanelShown = shown);
        }

        bool sideBehindButton = WindowLayout.SidePanelBehindButton(mode);
        if (sideBehindButton != sideFloat)
        {
            sideFloat = sideBehindButton;
            FloatPanel(SidePanel, sideFloat, HorizontalAlignment.Right, SidePanelColumn, new Thickness(12, 0, 0, 0));
            sideWasShown = KeepOrRestoreShown(sideFloat, sideWasShown, model.IsSidePanelShown, shown => model.IsSidePanelShown = shown);
        }
    }

    /// <summary>A panel that floats over the music starts hidden (the music has the room); one that goes back to its column is shown as it was before.</summary>
    private static bool KeepOrRestoreShown(bool floats, bool wasShown, bool isShown, Action<bool> setShown)
    {
        if (floats)
        {
            setShown(false);
            return isShown;
        }

        setShown(wasShown);
        return wasShown;
    }

    /// <summary>Floating: the panel sits over the music (under the toolbar rows) with a solid background; otherwise it has its own column.</summary>
    private static void FloatPanel(Border panel, bool floats, HorizontalAlignment side, int column, Thickness columnMargin)
    {
        Grid.SetColumn(panel, floats ? 1 : column);
        Grid.SetRow(panel, floats ? ToolbarRows : 0);
        Grid.SetRowSpan(panel, floats ? RowsUnderToolbar : AllRows);
        Panel.SetZIndex(panel, floats ? FloatingPanelLayer : 0);
        panel.HorizontalAlignment = floats ? side : HorizontalAlignment.Stretch;
        panel.Margin = floats ? new Thickness(0) : columnMargin;
        if (floats)
        {
            panel.SetResourceReference(Border.BackgroundProperty, "SolidBackgroundFillColorBaseBrush");
        }
        else
        {
            panel.ClearValue(Border.BackgroundProperty);
        }
    }

    /// <summary>Opening a song from the floating files panel closes it, so the music shows.</summary>
    private void OnEditorPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs eventArgs)
    {
        if (eventArgs.PropertyName == nameof(EditorViewModel.MusicView))
        {
            ApplyMusicView();
            // The keyboard goes to the part that has just come on screen (BR-GA28); back at the score only, it goes to the score.
            Dispatcher.BeginInvoke(DispatcherPriority.Input, FocusMusicView);
        }

        if (eventArgs.PropertyName is nameof(EditorViewModel.SongTitle) or nameof(EditorViewModel.HasSong))
        {
            GiveKeyboardToPageLater();
        }

        // Each opened song has a new overview; a changed title (or closing the song) leaves the list open.
        if (filesFloat && eventArgs.PropertyName == nameof(EditorViewModel.Overview) && Model is { Overview: not null } model)
        {
            model.IsFilesPanelShown = false;
        }
    }

    /// <summary>Shows the parts of the music area that the view setting asks for and gives them their heights: the score or the roll alone, or both with the roll's share (BR-GA3 to GA6).</summary>
    private void ApplyMusicView()
    {
        if (Model is not { } model)
        {
            return;
        }

        var view = model.MusicView;
        bool showsScore = view != MusicViewKind.Roll;
        bool showsRoll = view != MusicViewKind.Score;
        bool isSplit = view == MusicViewKind.Split;
        double share = model.RollSplitShare;
        ScorePane.Visibility = showsScore ? Visibility.Visible : Visibility.Collapsed;
        RollView.Visibility = showsRoll ? Visibility.Visible : Visibility.Collapsed;
        RollSplitter.Visibility = isSplit ? Visibility.Visible : Visibility.Collapsed;
        ScoreRow.Height = showsScore ? new GridLength(isSplit ? 1 - share : 1, GridUnitType.Star) : new GridLength(0);
        RollRow.Height = showsRoll ? new GridLength(isSplit ? share : 1, GridUnitType.Star) : new GridLength(0);
        FitSplitView();
    }

    // A low window leaves the overview strip out (WindowLayout.IsLow).
    private bool isLowWindow;

    // The heights of the parts when they were last shown: what each gives back while it is hidden.
    private double overviewStripHeight;
    private double trackStripHeight;
    private double keyboardHeight;

    private void OnSplitRoomChanged(object sender, SizeChangedEventArgs eventArgs) => FitSplitView();

    /// <summary>
    /// In the split view the heights follow <see cref="WindowLayout.Split"/>: the roll keeps rows of notes, and on a low window the strips above
    /// and below give way. The other views show both strips, unless the Fretboard pane needs their room.
    /// </summary>
    private void FitSplitView()
    {
        var pane = FitFretboardPane();
        if (Model is not { MusicView: MusicViewKind.Split } model)
        {
            ShowStrip(OverviewStrips, !isLowWindow && (pane?.ShowsOverview ?? true));
            ShowStrip(TrackStripScroll, pane?.ShowsTrackStrip ?? true);
            return;
        }

        overviewStripHeight = StripHeight(OverviewStrips, overviewStripHeight);
        trackStripHeight = StripHeight(TrackStripScroll, trackStripHeight);
        double givenByTrackStrip = TrackStripScroll.Visibility == Visibility.Visible ? 0 : trackStripHeight;
        // The room the score and the roll have while both strips show.
        double overview = isLowWindow ? 0 : overviewStripHeight;
        double height = LayoutInformation.GetLayoutSlot(MusicColumn).Height - overview - givenByTrackStrip - RollSplitter.Height;
        if (height <= 0)
        {
            return; // not laid out yet
        }

        double smallestRoll = WindowLayout.SmallestRollHeight(RollView.BarsHeight);
        var room = WindowLayout.Split(height, model.RollSplitShare, smallestRoll, overview, trackStripHeight);
        ShowStrip(OverviewStrips, !isLowWindow && room.ShowsOverview && (pane?.ShowsOverview ?? true));
        ShowStrip(TrackStripScroll, room.ShowsTrackStrip && (pane?.ShowsTrackStrip ?? true));
        ScoreRow.Height = new GridLength(room.ScoreHeight, GridUnitType.Star);
        RollRow.Height = new GridLength(room.RollHeight, GridUnitType.Star);
    }

    /// <summary>
    /// While the Fretboard pane is open its keyboard and its height follow <see cref="WindowLayout.FretboardRoom"/>. Null while it is closed or
    /// not laid out yet: then nothing gives way to it.
    /// </summary>
    private PaneRoom? FitFretboardPane()
    {
        if (Model is not { IsFretboardShown: true } model || FretboardPanel.DesiredSize.Height <= 0 || MusicColumn.Parent is not FrameworkElement page)
        {
            PianoView.Visibility = Visibility.Visible;
            FretboardScroll.MaxHeight = double.PositiveInfinity;
            return null;
        }

        overviewStripHeight = StripHeight(OverviewStrips, overviewStripHeight);
        trackStripHeight = StripHeight(TrackStripScroll, trackStripHeight);
        keyboardHeight = StripHeight(PianoView, keyboardHeight);
        double paneNow = FretboardPanel.DesiredSize.Height;
        double othersUnderMusic = UnderMusic.DesiredSize.Height - paneNow - TrackStripScroll.DesiredSize.Height;
        double height = page.ActualHeight - LayoutInformation.GetLayoutSlot(MusicColumn).Top - othersUnderMusic - trackStripHeight;
        double hiddenKeyboard = PianoView.Visibility == Visibility.Visible ? 0 : keyboardHeight;
        double aboveScroll = paneNow - FretboardScroll.DesiredSize.Height;
        double paneWanted = aboveScroll + FretboardBody.DesiredSize.Height + hiddenKeyboard;
        int stringCount = model.FretboardPane.Board?.StringCount ?? 0;
        var room = WindowLayout.FretboardRoom(height, paneWanted, keyboardHeight, isLowWindow ? 0 : overviewStripHeight, trackStripHeight, stringCount);
        ShowStrip(PianoView, room.ShowsKeyboard);
        FretboardScroll.MaxHeight = room.PaneHeight < paneWanted ? Math.Max(0, room.PaneHeight - aboveScroll) : double.PositiveInfinity;
        return room;
    }

    private static double StripHeight(FrameworkElement strip, double lastHeight) => strip.DesiredSize.Height > 0 ? strip.DesiredSize.Height : lastHeight;

    /// <summary>A strip that has the keyboard stays, or the keyboard would be lost with it.</summary>
    private static void ShowStrip(UIElement strip, bool isShown) =>
        strip.Visibility = isShown || strip.IsKeyboardFocusWithin ? Visibility.Visible : Visibility.Collapsed;

    private void FocusMusicView()
    {
        if (Model?.ShowsRoll == true)
        {
            RollView.Focus();
            return;
        }

        MusicArea.Focus();
    }

    /// <summary>The splitter was released: the roll's share of the height is kept (BR-GA6).</summary>
    private void OnRollSplitterDragCompleted(object sender, DragCompletedEventArgs eventArgs)
    {
        double total = ScoreRow.ActualHeight + RollRow.ActualHeight;
        if (Model is { } model && total > 0)
        {
            model.RollSplitShare = RollRow.ActualHeight / total;
        }

        FitSplitView();
    }

    /// <summary>A click on a mark in the music opened its field: the keyboard goes into its box (after the panel has been shown, when it was hidden).</summary>
    private void OnFieldFocusRequested(PanelField field) =>
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            var box = FindFieldControl(SidePanel, field);
            box?.Focus();
            (box as TextBox)?.SelectAll();
            ReleaseDetailsHoldUnlessInUse(); // no box took the keyboard: nothing to hold the cursor for
        });

    /// <summary>The keyboard came into a box or a list of Details, however it got there: the playing song leaves the cursor alone while it is used.</summary>
    private void OnPanelGotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs eventArgs)
    {
        if (IsDetailsBox(eventArgs.NewFocus))
        {
            Model?.HoldForDetails();
            return;
        }

        ReleaseDetailsHoldUnlessInUse();
    }

    /// <summary>A text box or a list (the Technique menu too). Not a button: one pressed with Enter or Space keeps the keyboard, and the cursor would stay held.</summary>
    private static bool IsDetailsBox(IInputElement? element) => element is TextBox or ComboBox or ComboBoxItem or MenuItem;

    /// <summary>
    /// Gives the cursor back to the playing song once no box of Details has the keyboard. Looked at afterwards, when what the box committed on
    /// leaving is written and when a move to another box of Details has arrived.
    /// </summary>
    private void ReleaseDetailsHoldUnlessInUse() =>
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            if (!SidePanel.IsKeyboardFocusWithin || !IsDetailsBox(Keyboard.FocusedElement))
            {
                Model?.ReleaseDetailsHold();
            }
        });

    private static Control? FindFieldControl(DependencyObject parent, PanelField field)
    {
        for (int index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
        {
            var child = VisualTreeHelper.GetChild(parent, index);
            if (child is Control { IsVisible: true, Tag: PanelField tagged } control && tagged == field)
            {
                return control;
            }

            var found = FindFieldControl(child, field);
            if (found is not null)
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>Enter in a typed box hands its text over and Esc takes the typing back; both give the keyboard back to the music.</summary>
    private void OnPanelTextKeyDown(object sender, KeyEventArgs eventArgs)
    {
        if (sender is not TextBox box)
        {
            return;
        }

        if (eventArgs.Key == Key.Enter)
        {
            box.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
        }
        else if (eventArgs.Key == Key.Escape)
        {
            box.GetBindingExpression(TextBox.TextProperty)?.UpdateTarget();
        }
        else
        {
            return;
        }

        FocusMusic();
        eventArgs.Handled = true;
    }

    /// <summary>
    /// Enter or Esc in a drop-down (closed) gives the keyboard back to the music: Enter keeps the choice made with the arrows, Esc takes it
    /// back. A choice counts only then, when the list closes or when the keyboard leaves the list; so arrowing is one change, one undo step.
    /// </summary>
    private void OnPanelChoiceKeyDown(object sender, KeyEventArgs eventArgs)
    {
        if (sender is ComboBox { IsDropDownOpen: false } box && eventArgs.Key is Key.Enter or Key.Escape)
        {
            var binding = box.GetBindingExpression(Selector.SelectedItemProperty);
            if (eventArgs.Key == Key.Enter)
            {
                binding?.UpdateSource();
            }
            else
            {
                binding?.UpdateTarget();
            }

            FocusMusic();
            eventArgs.Handled = true;
        }
    }

    /// <summary>The same for a list that can be typed in: its typed text is what counts.</summary>
    private void OnPanelTypedKeyDown(object sender, KeyEventArgs eventArgs)
    {
        if (sender is not ComboBox { IsDropDownOpen: false } box || eventArgs.Key is not (Key.Enter or Key.Escape))
        {
            return;
        }

        var binding = box.GetBindingExpression(ComboBox.TextProperty);
        if (eventArgs.Key == Key.Enter)
        {
            binding?.UpdateSource();
        }
        else
        {
            binding?.UpdateTarget();
        }

        FocusMusic();
        eventArgs.Handled = true;
    }

    private void OnPanelTypedClosed(object sender, EventArgs eventArgs)
    {
        if (sender is ComboBox box)
        {
            box.GetBindingExpression(ComboBox.TextProperty)?.UpdateSource();
            GiveKeyboardBackAfterChoice(box);
        }
    }

    private void OnPanelTypedFocusLost(object sender, KeyboardFocusChangedEventArgs eventArgs)
    {
        if (sender is ComboBox box && !box.IsKeyboardFocusWithin)
        {
            box.GetBindingExpression(ComboBox.TextProperty)?.UpdateSource();
        }
    }

    /// <summary>A choice made in the list's drop-down counts when it closes, and the keyboard goes back to the music (only when the list still had it: a click elsewhere keeps its own target).</summary>
    private void OnPanelChoiceClosed(object sender, EventArgs eventArgs)
    {
        if (sender is not ComboBox box)
        {
            return;
        }

        box.GetBindingExpression(Selector.SelectedItemProperty)?.UpdateSource();
        GiveKeyboardBackAfterChoice(box);
    }

    /// <summary>The speed list and the line timing list give the keyboard back to the music once their drop-down closes, so Space and the arrows play and move again.</summary>
    private void OnToolbarChoiceClosed(object sender, EventArgs eventArgs)
    {
        if (sender is ComboBox box)
        {
            GiveKeyboardBackAfterChoice(box);
        }
    }

    private void GiveKeyboardBackAfterChoice(ComboBox box)
    {
        if (box.IsKeyboardFocusWithin)
        {
            FocusMusic();
        }
    }

    private void OnPanelChoiceFocusLost(object sender, KeyboardFocusChangedEventArgs eventArgs)
    {
        // Moving into the list's own drop-down is not leaving it.
        if (sender is ComboBox box && !box.IsKeyboardFocusWithin)
        {
            box.GetBindingExpression(Selector.SelectedItemProperty)?.UpdateSource();
        }
    }

    /// <summary>Before a save: the side-panel box that has the keyboard hands over what is typed or chosen in it.</summary>
    private void CommitPanelInput()
    {
        // The window's focus, not the keyboard's: an open menu has the keyboard while the typed box keeps the window's focus.
        var window = Window.GetWindow(this);
        if (window is null || FocusManager.GetFocusedElement(window) is not DependencyObject focused || !SidePanel.IsAncestorOf(focused))
        {
            return;
        }

        (focused as TextBox)?.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
        (focused as ComboBox)?.GetBindingExpression(Selector.SelectedItemProperty)?.UpdateSource();
        // A list that can be typed in has the keyboard in the text box inside it.
        ((focused as FrameworkElement)?.TemplatedParent as ComboBox)?.GetBindingExpression(ComboBox.TextProperty)?.UpdateSource();
    }

    /// <summary>
    /// A mouse press on a button does not take the keyboard from the music: the button is made unfocusable until the mouse is released
    /// (a button reached with F6 and the keys still takes it).
    /// </summary>
    private void OnEditorMouseDown(object sender, MouseButtonEventArgs eventArgs)
    {
        // First of all: a box that loses the keyboard by this press may write a refusal, which must not move the music yet.
        Model?.HoldMessageLine();
        keyPressedButton = false;
        if (ButtonOf(eventArgs.OriginalSource as DependencyObject) is { Focusable: true } button)
        {
            pressedButton = button;
            button.SetCurrentValue(FocusableProperty, false);
        }
    }

    private void OnEditorMouseUp(object sender, MouseButtonEventArgs eventArgs)
    {
        pressedButton?.SetCurrentValue(FocusableProperty, true);
        pressedButton = null;
        Model?.LetMessageLineGo();
    }

    // A release that went to a menu or another window is not heard here: the first move without the button ends the hold.
    private void OnEditorMouseMove(object sender, MouseEventArgs eventArgs)
    {
        if (eventArgs.LeftButton == MouseButtonState.Released)
        {
            Model?.LetMessageLineGo();
        }
    }

    private void OnEditorLostCapture(object sender, MouseEventArgs eventArgs) => Model?.LetMessageLineGo();

    /// <summary>After a click (mouse or UI Automation) the keys go to the music. The Tracks and Go to buttons open a box that takes the keyboard itself.</summary>
    private void OnEditorButtonClick(object sender, RoutedEventArgs eventArgs)
    {
        // A button pressed with Enter or Space keeps the keyboard, so the keys can press it again.
        if (!keyPressedButton)
        {
            GiveKeyboardToMusic(eventArgs.OriginalSource);
        }

        // OK of the save notice hides itself, also when it was pressed with a key.
        if (ReferenceEquals(eventArgs.OriginalSource, DismissSaveNoticeButton))
        {
            GiveKeyboardToPageLater();
            return;
        }

        // Noted before the command runs, while the button is surely still part of the page.
        buttonPressedByKey = keyPressedButton && eventArgs.OriginalSource is ButtonBase button && IsAncestorOf(button) ? button : null;
    }

    private void OnButtonKeyDone(object sender, KeyEventArgs eventArgs)
    {
        if (buttonPressedByKey is not { } button || eventArgs.Key is not (Key.Enter or Key.Space))
        {
            return;
        }

        buttonPressedByKey = null;
        // After the layout pass: what the command hides or switches off is so by then.
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () => LookAtPressedButton(button));
    }

    /// <summary>A button that hid or switched itself off (Remove, the last Undo) hands the keyboard to the music.</summary>
    private void LookAtPressedButton(ButtonBase button)
    {
        bool isKeyDown = Keyboard.IsKeyDown(Key.Enter) || Keyboard.IsKeyDown(Key.Space);
        if (isKeyDown && Window.GetWindow(this) is { } window)
        {
            buttonWaitingForKeyUp = button;
            window.PreviewKeyUp -= OnPressedKeyUp;
            window.PreviewKeyUp += OnPressedKeyUp;
            return;
        }

        if (GoneButtonFocus.MusicTakesIt(button.IsVisible, button.IsEnabled, isKeyDown))
        {
            FocusMusicView();
        }
    }

    private void OnPressedKeyUp(object sender, KeyEventArgs eventArgs)
    {
        ((Window)sender).PreviewKeyUp -= OnPressedKeyUp;
        if (buttonWaitingForKeyUp is { } button)
        {
            buttonWaitingForKeyUp = null;
            Dispatcher.BeginInvoke(DispatcherPriority.Input, () => LookAtPressedButton(button));
        }
    }

    /// <summary>UI Automation switches a toggle button without a click, and it takes the keyboard on the way.</summary>
    private void OnEditorToggleChanged(object sender, RoutedEventArgs eventArgs)
    {
        if (!keyPressedButton && eventArgs.OriginalSource is ButtonBase { IsKeyboardFocused: true })
        {
            GiveKeyboardToMusic(eventArgs.OriginalSource);
        }
    }

    private void GiveKeyboardToMusic(object source)
    {
        bool takesKeyboardItself = source is CheckBox || source == TracksButton || source == GoToButton || source == GoBarButton;
        if (source is ButtonBase button && !takesKeyboardItself && !IsPartOfAControl(button))
        {
            FocusMusicFrom(source);
        }
    }

    /// <summary>
    /// A button inside another control (the arrow of a drop-down list, a scroll bar's arrows, an expander's toggle) belongs to that control:
    /// taking the keyboard away on its click would close the list it just opened.
    /// </summary>
    private static bool IsPartOfAControl(ButtonBase button) => button.TemplatedParent is Control;

    /// <summary>A drop-down of the fretboard pane gives the keyboard back to the music once its list closes.</summary>
    private void OnPaneChoiceClosed(object sender, EventArgs eventArgs) => FocusMusic();

    /// <summary>Enter and Esc in the Find and Frets boxes of the fretboard pane give the keyboard back to the music; what was typed counts already.</summary>
    private void OnPaneTextKeyDown(object sender, KeyEventArgs eventArgs)
    {
        if (eventArgs.Key is Key.Enter or Key.Escape)
        {
            FocusMusic();
            eventArgs.Handled = true;
        }
    }

    /// <summary>The My scales button of the Fretboard pane: the scales window, then the Scale list read again.</summary>
    private void OnMyScalesClick(object sender, RoutedEventArgs eventArgs) => OpenMyScales();

    /// <summary>The My scales window of the button and of the roll's right-click menu.</summary>
    private void OpenMyScales() => OpenMyScales(_ => { });

    /// <summary>The line My scales… of the piano roll's Scale list: a scale saved in the window is chosen.</summary>
    private void ChooseRollScale() => Dispatcher.BeginInvoke(() => OpenMyScales(name => Model!.PianoRoll.ScaleChoice = name));

    /// <summary>The same for the Scale list of the Fretboard pane.</summary>
    private void ChoosePaneScale() => Dispatcher.BeginInvoke(() => OpenMyScales(name => Model!.FretboardPane.ChooseScale(name)));

    private void OpenMyScales(Action<string> choose)
    {
        string? saved = MyScalesWindow.Open(Window.GetWindow(this), Model?.FretboardPane.ShownRoot ?? 0);
        Model?.FretboardPane.RefreshScaleChoices();
        Model?.PianoRoll.RefreshScaleChoices();
        if (saved is not null && Model is not null)
        {
            choose(saved);
        }

        FocusMusic();
    }

    /// <summary>
    /// A click on a choice of the Layout, Tab/Staff or New/Add/Subtract switch. The click leaves the keyboard with the music: the choice is selected
    /// here, without the focus a ListBoxItem would take. Its binding stays.
    /// </summary>
    private void OnUnfocusableChoiceMouseDown(object sender, MouseButtonEventArgs eventArgs)
    {
        if (sender is ListBox list && eventArgs.OriginalSource is DependencyObject source
            && ItemsControl.ContainerFromElement(list, source) is ListBoxItem { IsEnabled: true } choice)
        {
            choice.SetCurrentValue(ListBoxItem.IsSelectedProperty, true);
            eventArgs.Handled = true;
        }
    }

    private static ButtonBase? ButtonOf(DependencyObject? element)
    {
        while (element is not null and not EditorView)
        {
            if (element is ButtonBase button && !IsPartOfAControl(button))
            {
                return button;
            }

            element = element is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(element) : LogicalTreeHelper.GetParent(element);
        }

        return null;
    }

    private void OnChangeTuningClick(object sender, RoutedEventArgs eventArgs) => Model?.SidePanel.ChangeTuningCommand.Execute(null);

    /// <summary>A click on a key of the keyboard puts that note at the cursor (or takes it away); the keys go back to the music after it.</summary>
    private void OnPianoKeyClicked(int pitch)
    {
        Model?.FretboardPane.ClickKey(pitch);
        FocusMusic();
    }

    /// <summary>A click on the fretboard puts a note at the cursor (or takes it away); the keys go back to the music after it.</summary>
    private void OnFretSpotClicked(FretSpot spot)
    {
        Model?.FretboardPane.ClickSpot(spot);
        FocusMusic();
    }

    /// <summary>The folders may have changed since the Editor was last shown (a run, a save), so the files panel looks again.</summary>
    private async void OnVisibleChanged(object sender, DependencyPropertyChangedEventArgs eventArgs)
    {
        Model?.SetPageShown(IsVisible);
        if (!IsVisible)
        {
            Model?.PauseOutOfReach();
            return;
        }

        GiveKeyboardToPageLater();
        if (Model is not { } model)
        {
            // The page was just built (see LazyArea) and its bindings are not applied yet: OnLoaded looks at the folders then.
            filesNeedFirstLook = true;
            return;
        }

        await model.Files.RefreshAsync();
    }

    // After the layout pass: what the change hides is hidden by then, and what it shows can take the keyboard.
    private void GiveKeyboardToPageLater() => Dispatcher.BeginInvoke(DispatcherPriority.Input, GiveKeyboardToPage);

    /// <summary>The page or a song has just come on screen: a lost keyboard goes to the music, or to Open song (<see cref="KeyboardReturn"/>).</summary>
    private void GiveKeyboardToPage()
    {
        if (!IsVisible)
        {
            return;
        }

        // A button pressed with Enter or Space: the music gets the keyboard when the key is up, or a repeating Enter would write a note.
        if (Keyboard.IsKeyDown(Key.Enter) || Keyboard.IsKeyDown(Key.Space))
        {
            GiveKeyboardWhenTheKeyIsUp();
            return;
        }

        switch (KeyboardReturn.AfterShown(WhereTheKeyboardIs(), Model?.HasSong == true))
        {
            case PageKeyboard.Music:
                FocusMusic();
                break;
            case PageKeyboard.OpenSongButton:
                OpenSongButton.Focus();
                break;
        }
    }

    private void GiveKeyboardWhenTheKeyIsUp()
    {
        if (Window.GetWindow(this) is { } window)
        {
            window.PreviewKeyUp -= OnHeldKeyReleased;
            window.PreviewKeyUp += OnHeldKeyReleased;
        }
    }

    private void OnHeldKeyReleased(object sender, KeyEventArgs eventArgs)
    {
        ((Window)sender).PreviewKeyUp -= OnHeldKeyReleased;
        GiveKeyboardToPageLater();
    }

    private KeyboardAt WhereTheKeyboardIs()
    {
        var focused = Keyboard.FocusedElement;
        // Ctrl+1 to Ctrl+3 are not a walk through the rail: Ctrl is still held then.
        bool walksWithKeys = InputManager.Current.MostRecentInputDevice is KeyboardDevice && !Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        if (focused is RadioButton { GroupName: "Rail" } && walksWithKeys)
        {
            return KeyboardAt.RailByKeys;
        }

        if (focused is not UIElement { IsVisible: true } element)
        {
            return KeyboardAt.Nothing;
        }

        bool isInMenuOrPopup = element is MenuItem || FocusedControl.Place(element) == KeyboardPlace.Popup;
        if (isInMenuOrPopup || Window.GetWindow(element) != Window.GetWindow(this))
        {
            return KeyboardAt.OnTop;
        }

        if (IsInSongTree(focused))
        {
            return KeyboardAt.FilesList;
        }

        return IsAncestorOf(element) ? KeyboardAt.EditorPage : KeyboardAt.Elsewhere;
    }

    private void OnSongDragOver(object sender, DragEventArgs eventArgs)
    {
        eventArgs.Effects = eventArgs.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        eventArgs.Handled = true;
    }

    // Only the border: the hover tint would change the colour of the music.
    private void OnSongDragEnter(object sender, DragEventArgs eventArgs) =>
        DropHighlight.Show(EditorRoot, eventArgs.Data.GetDataPresent(DataFormats.FileDrop), tints: false);

    private void OnSongDragLeave(object sender, DragEventArgs eventArgs) => DropHighlight.Show(EditorRoot, isOver: false);

    private void OnSongDrop(object sender, DragEventArgs eventArgs)
    {
        DropHighlight.Show(EditorRoot, isOver: false);
        if (eventArgs.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } paths)
        {
            var (first, sentence) = DroppedFiles.Take(paths);
            AfterDrop.Run(this, FocusMusicView, () => Model?.OpenDropped(first, sentence));
        }

        eventArgs.Handled = true;
    }

    /// <summary>A row selected again after the tree was updated is brought into view (a row the user clicked is already in view).</summary>
    private void OnSongTreeItemSelected(object sender, RoutedEventArgs eventArgs)
    {
        if (sender is TreeViewItem item && ReferenceEquals(eventArgs.OriginalSource, item))
        {
            item.BringIntoView();
            TakeKeyboardToChosenRow(item);
        }
    }

    // After a rename or a delete the keyboard goes to the row that was chosen for it.
    private void TakeKeyboardToChosenRow(TreeViewItem item)
    {
        if (Model is { } model && ReferenceEquals(model.Files.RowForKeyboard, item.DataContext))
        {
            model.Files.RowForKeyboard = null;
            item.Focus();
        }
    }

    private void OnSongTreeDoubleClick(object sender, MouseButtonEventArgs eventArgs)
    {
        if (eventArgs.ChangedButton == MouseButton.Left && (eventArgs.OriginalSource as FrameworkElement)?.DataContext is SongEntry song)
        {
            Model?.Files.Open(song);
            eventArgs.Handled = true;
        }
    }

    /// <summary>Enter opens the picked song, F2 renames it and Delete (also Ctrl+Shift+Delete, the key of Delete song) deletes it (each asks first; the Demo has neither). Delete is not in EditorKeys: there it deletes music.</summary>
    private void OnSongTreeKeyDown(object sender, KeyEventArgs eventArgs)
    {
        if (SongTree.SelectedItem is not SongEntry song)
        {
            return;
        }

        if (eventArgs.Key == Key.Enter)
        {
            Model?.Files.Open(song);
        }
        else if (eventArgs.Key == Key.F2 && EditorViewModel.CanChangeFiles)
        {
            Model?.RenameFile(song.Path);
        }
        else if (eventArgs.Key == Key.Delete && EditorViewModel.CanChangeFiles)
        {
            Model?.DeleteFile(song.Path);
        }
        else
        {
            return;
        }

        eventArgs.Handled = true;
    }

    private bool IsInSongTree(IInputElement? focused) => focused is DependencyObject element && (ReferenceEquals(element, SongTree) || SongTree.IsAncestorOf(element));

    private void OnTreeCanChangeFiles(object sender, CanExecuteRoutedEventArgs eventArgs)
    {
        eventArgs.CanExecute = Model?.CanChangeFilesNow == true && SongOfRow(eventArgs.OriginalSource) is not null;
        eventArgs.Handled = true;
    }

    private void OnTreeRenameExecuted(object sender, ExecutedRoutedEventArgs eventArgs)
    {
        if (SongOfRow(eventArgs.OriginalSource) is { } song)
        {
            Model?.RenameFile(song.Path);
        }
    }

    private void OnTreeDeleteExecuted(object sender, ExecutedRoutedEventArgs eventArgs)
    {
        if (SongOfRow(eventArgs.OriginalSource) is { } song)
        {
            Model?.DeleteFile(song.Path);
        }
    }

    /// <summary>The song of a tree row (the row is the command's target); null for a group.</summary>
    private static SongEntry? SongOfRow(object source) => (source as FrameworkElement)?.DataContext as SongEntry;

    private void OnSongMenuOpened(object sender, RoutedEventArgs eventArgs)
    {
        foreach (var item in ((ContextMenu)sender).Items.OfType<MenuItem>().Where(item => item.Tag is "ChangesFile"))
        {
            item.IsEnabled = Model?.CanChangeFilesNow == true;
        }
    }

    private void OnRenameSongClick(object sender, RoutedEventArgs eventArgs)
    {
        if ((sender as FrameworkElement)?.DataContext is SongEntry song)
        {
            Model?.RenameFile(song.Path);
        }
    }

    private void OnDeleteSongClick(object sender, RoutedEventArgs eventArgs)
    {
        if ((sender as FrameworkElement)?.DataContext is SongEntry song)
        {
            Model?.DeleteFile(song.Path);
        }
    }

    private void OnShowSongInFolderClick(object sender, RoutedEventArgs eventArgs)
    {
        if ((sender as FrameworkElement)?.DataContext is SongEntry song)
        {
            Model?.ShowInFolder(song.Path);
        }
    }

    private void OnOpenSongClick(object sender, RoutedEventArgs eventArgs)
    {
        if ((sender as FrameworkElement)?.DataContext is SongEntry song)
        {
            Model?.Files.Open(song);
        }
    }

    /// <summary>The Files panel's "Open in the piano roll" (FR-T15): the song opens with the roll alone on screen.</summary>
    private void OnOpenSongInRollClick(object sender, RoutedEventArgs eventArgs)
    {
        if ((sender as FrameworkElement)?.DataContext is SongEntry song)
        {
            Model?.OpenPathInRoll(song.Path);
        }
    }

    /// <summary>The Files panel's "Compare…": asks for a second song, then lists the bars that differ.</summary>
    private void OnCompareSongClick(object sender, RoutedEventArgs eventArgs)
    {
        if ((sender as FrameworkElement)?.DataContext is SongEntry song && Model is { } model)
        {
            _ = model.CompareAsync(song.Path);
        }
    }

    private void OnPinSongClick(object sender, RoutedEventArgs eventArgs)
    {
        if ((sender as FrameworkElement)?.DataContext is SongEntry song)
        {
            Model?.Files.TogglePin(song);
        }
    }

    /// <summary>Fills a list of the More menu ("Play line later", "Metronome volume") with one tick line per choice; the ticks follow the setting each time the list opens.</summary>
    private void BuildChoiceMenu(MenuItem list, IEnumerable<int> choices, Func<int, string> labelOf, Func<EditorViewModel, int> current, Action<EditorViewModel, int> change)
    {
        foreach (int choice in choices)
        {
            var line = new MenuItem { Header = labelOf(choice), Tag = choice, StaysOpenOnClick = false };
            line.SetResourceReference(StyleProperty, "IconMenuItem");
            line.Click += (sender, eventArgs) =>
            {
                if (Model is { } model)
                {
                    change(model, choice);
                }
            };
            list.Items.Add(line);
        }

        list.SubmenuOpened += (_, _) =>
        {
            foreach (MenuItem line in list.Items)
            {
                ShowOnOff(line, Model is { } model && line.Tag is int choice && choice == current(model));
            }
        };
    }

    private void OnMoreClick(object sender, RoutedEventArgs eventArgs)
    {
        if (sender is Button { ContextMenu: { } menu } button)
        {
            menu.PlacementTarget = button;
            menu.Placement = PlacementMode.Bottom;
            menu.IsOpen = true;
            // Handled: the editor's click handler would give the keys to the music, and the menu closes when it loses them.
            eventArgs.Handled = true;
        }
    }

    /// <summary>
    /// The menu bar is built once from EditorMenuBar (the fixed list): a real menu bar, so the mouse over another title switches menus, and Left/Right,
    /// Esc and Alt with the title's letter work. Which lines are on, and the check marks of the Play settings, are set when a menu opens, never while
    /// the music is drawn.
    /// </summary>
    private void BuildMenuBar()
    {
        var topStyle = (Style)FindResource("MenuBarTopItem");
        var lineStyle = (Style)FindResource("IconMenuItem");
        foreach (var menuModel in EditorMenuBar.Menus)
        {
            var top = new MenuItem { Header = menuModel.Title, Style = topStyle };
            System.Windows.Automation.AutomationProperties.SetName(top, $"{menuModel.Title} menu");
            var lines = new List<(MenuBarItem Item, MenuItem Line)>();
            AddMenuBarLines(top, menuModel.Items, lineStyle, lines);
            top.SubmenuOpened += (sender, eventArgs) =>
            {
                if (eventArgs.OriginalSource == top)
                {
                    RefreshMenuBar(lines);
                }
            };
            top.SubmenuClosed += OnMenuBarClosed;
            MenuBar.Items.Add(top);
        }
    }

    /// <summary>Adds the lines of a menu (and of its submenus) under <paramref name="parent"/>; every line is kept in <paramref name="lines"/> for the on/off check.</summary>
    private void AddMenuBarLines(MenuItem parent, IEnumerable<MenuBarItem> items, Style lineStyle, List<(MenuBarItem Item, MenuItem Line)> lines)
    {
        foreach (var item in items)
        {
            if (item.IsSeparator)
            {
                parent.Items.Add(new Separator());
                continue;
            }

            var line = new MenuItem { Header = item.Label, InputGestureText = item.KeyText, Style = lineStyle };
            if (item.IsGroup)
            {
                AddMenuBarLines(line, item.Children!, lineStyle, lines);
            }
            else
            {
                line.Click += (sender, eventArgs) => RunMenuBarItem(item);
            }

            parent.Items.Add(line);
            lines.Add((item, line));
        }
    }

    /// <summary>Alt with a menu's letter (MenuBarMenu.AccessLetter) opens that menu. Done here, not as a WPF access key, so no letter is underlined.</summary>
    private bool OpenMenuOnAltLetter(KeyEventArgs eventArgs)
    {
        var key = eventArgs.Key == Key.System ? eventArgs.SystemKey : eventArgs.Key;
        if (Keyboard.Modifiers != ModifierKeys.Alt || key is < Key.A or > Key.Z)
        {
            return false;
        }

        char letter = (char)('A' + (key - Key.A));
        int index = EditorMenuBar.Menus.ToList().FindIndex(menu => menu.AccessLetter == letter);
        if (index < 0 || MenuBar.Items[index] is not MenuItem top)
        {
            return false;
        }

        top.Focus();
        top.IsSubmenuOpen = true;
        return true;
    }

    private bool IsAnyMenuOpen() => MenuBar.Items.OfType<MenuItem>().Any(top => top.IsSubmenuOpen);

    /// <summary>A menu opened: its lines are on or off as their keys and buttons are (EditorMenuBar.IsEnabled), and the Play settings that are on show a check mark.</summary>
    private void RefreshMenuBar(List<(MenuBarItem Item, MenuItem Line)> lines)
    {
        if (Model is not { } model)
        {
            return;
        }

        var state = model.MenuBarState();
        foreach (var (item, line) in lines)
        {
            line.IsEnabled = EditorMenuBar.IsEnabled(item, state);
            string tip = line.IsEnabled ? EditorMenuBar.DisabledTip(item, state) : EditorMenuBar.OffReason(item, state);
            line.InputGestureText = item.KeyText;
            line.ToolTip = tip.Length > 0 ? tip : null;
            if (MenuTicks.IsOnOff(item.Setting))
            {
                ShowOnOff(line, model.IsLineOn(item));
            }

            if (item.Voice > 0)
            {
                ShowOnOff(line, model.IsActiveVoice(item.Voice));
            }

            if (item.Action == EditorAction.SelectionMode)
            {
                line.Header = model.SelectionModeLine;
            }

            if (EditorMenuBar.HasStateWords(item))
            {
                line.Header = model.MarkLineLabel(item);
            }

            if (item.Setting == MenuSetting.PartChoice)
            {
                FillPartLines(line, model);
            }
        }
    }

    /// <summary>
    /// A line that is on or off: the tick for the eyes, "On" or "Off" for a screen reader. Not a checkable line: a toggle through UI Automation
    /// would set its tick without running it.
    /// </summary>
    private static void ShowOnOff(MenuItem line, bool isOn)
    {
        line.Icon = isOn ? CheckMarkIcon : null;
        System.Windows.Automation.AutomationProperties.SetItemStatus(line, MenuTicks.StatusOf(isOn));
    }

    /// <summary>The View menu's Part list: All tracks and the song's parts, the one on screen ticked; choosing one shows only its tracks.</summary>
    private static void FillPartLines(MenuItem list, EditorViewModel model)
    {
        list.Items.Clear();
        foreach (var (name, isShown) in model.PartLines())
        {
            var line = new MenuItem { Header = name, StaysOpenOnClick = false };
            ShowOnOff(line, isShown);
            // The style of every other menu line: it reads no "_" of a part's name as an access key.
            line.SetResourceReference(StyleProperty, "IconMenuItem");
            line.Click += (sender, eventArgs) => model.ShowPartNamed(name);
            list.Items.Add(line);
        }
    }

    /// <summary>
    /// A line of the menu bar was chosen. A line that puts the keyboard in a box runs once the menu has closed (closing a menu gives the keyboard back
    /// to the music first); every other line runs at once, and the keyboard stays with the music.
    /// </summary>
    private void RunMenuBarItem(MenuBarItem item)
    {
        menuLineTakesKeyboard = item.TakesKeyboard;
        if (item.TakesKeyboard)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Background, () => Model?.RunMenuBarItem(item));
            return;
        }

        Model?.RunMenuBarItem(item);
    }

    /// <summary>
    /// A menu of the bar closed (a line chosen, Esc, or the mouse moved on to another title): once no menu is open and the bar has let go of the
    /// keyboard, the keyboard is the music's, unless the chosen line puts it in a box. Checked after the bar has finished switching menus.
    /// </summary>
    private void OnMenuBarClosed(object sender, RoutedEventArgs eventArgs)
    {
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            if (IsAnyMenuOpen() || MenuBar.IsKeyboardFocusWithin)
            {
                return;
            }

            if (!menuLineTakesKeyboard)
            {
                FocusMusic();
            }

            menuLineTakesKeyboard = false;
        });
    }

    private void OnCloseSongClick(object sender, RoutedEventArgs eventArgs) => Model?.CloseSongCommand.Execute(null);

    private void OnMusicAreaSizeChanged(object sender, SizeChangedEventArgs eventArgs) => SendSize();

    /// <summary>The window went to a screen with another scaling: the score is drawn again for it, also when the size stays.</summary>
    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        SendSize();
    }

    private void SendSize()
    {
        double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        Model?.SetViewport(MusicArea.ActualWidth * scale, MusicArea.ActualHeight * scale, scale);
    }

    /// <summary>The wheel scrolls one line a notch (a touchpad sends small steps, which add up); with Ctrl it zooms.</summary>
    private void OnMusicWheel(object sender, MouseWheelEventArgs eventArgs)
    {
        // Wheel down counts forward, down the music.
        int notches = musicWheel.Add(-eventArgs.Delta);
        if (notches == 0)
        {
            return;
        }

        if (Keyboard.Modifiers != ModifierKeys.Control)
        {
            Model?.ScrollLines(notches);
        }
        else if (!MusicArea.IsMouseCaptured)
        {
            // A zoom would move the music away from under a drag.
            Model?.ChangeZoom(-Math.Sign(notches));
        }

        eventArgs.Handled = true;
    }

    /// <summary>A click places the cursor; Ctrl adds to the selection; Shift selects from the cursor to the click; Alt and a drag draws a selection box (a plain drag selects a range).</summary>
    private void OnMusicClick(object sender, MouseButtonEventArgs eventArgs)
    {
        MusicArea.Focus();
        MusicArea.CaptureMouse();
        var (x, y) = musicPress.Press(PixelsOf(eventArgs), MusicAreaPlace(), isRepeat: eventArgs.ClickCount > 1);
        Model?.ClickAt(x, y, Keyboard.Modifiers.HasFlag(ModifierKeys.Control), Keyboard.Modifiers.HasFlag(ModifierKeys.Alt), Keyboard.Modifiers.HasFlag(ModifierKeys.Shift),
            isRepeat: eventArgs.ClickCount > 1);
    }

    private void OnMusicMove(object sender, MouseEventArgs eventArgs)
    {
        var (x, y) = PixelsOf(eventArgs);
        if (MusicArea.IsMouseCaptured)
        {
            if (musicPress.HasMoved((x, y), MusicAreaPlace()))
            {
                var (dragX, dragY) = musicPress.At((x, y));
                Model?.DragTo(dragX, dragY);
            }

            return;
        }

        Model?.HoverAt(x, y);
        string tip = Model?.TipAt(x, y) ?? "";
        MusicArea.ToolTip = tip.Length == 0 ? null : tip;
    }

    private void OnMusicLeave(object sender, MouseEventArgs eventArgs) => Model?.HoverEnd();

    private void OnMusicRelease(object sender, MouseButtonEventArgs eventArgs)
    {
        MusicArea.ReleaseMouseCapture();
        musicPress.Release();
        Model?.ReleaseClick();
    }

    /// <summary>Puts the choice from before the press back first: letting go of the mouse would keep the new one.</summary>
    private bool CancelScoreDrag()
    {
        if (!MusicArea.IsMouseCaptured || Model?.CancelClick() != true)
        {
            return false;
        }

        MusicArea.ReleaseMouseCapture();
        musicPress.Release();
        return true;
    }

    /// <summary>The same for a drag on the overview strip.</summary>
    private bool CancelOverviewDrag()
    {
        if (!Overview.IsMouseCaptured || Model?.CancelOverviewDrag() != true)
        {
            return false;
        }

        Overview.ReleaseMouseCapture();
        return true;
    }

    /// <summary>Another program, the lock screen or a menu took the mouse: the press on the music is over, so the page turns again.</summary>
    private void OnMusicLostCapture(object sender, MouseEventArgs eventArgs) => Model?.ReleaseClick();

    /// <summary>A press on the overview strip jumps to that bar and track; the drag that follows selects bars; a double-click opens the Section window.</summary>
    private void OnOverviewPress(object sender, MouseButtonEventArgs eventArgs)
    {
        FocusMusic();
        Overview.CaptureMouse();
        Point point = eventArgs.GetPosition(Overview);
        var (x, y) = overviewPress.Press((point.X, point.Y), PlaceInWindow(Overview), isRepeat: eventArgs.ClickCount > 1);
        Model?.OverviewPress(x, y, Overview.ActualWidth);
        if (eventArgs.ClickCount == 2)
        {
            Overview.ReleaseMouseCapture();
            Model?.OverviewRelease();
            Model?.OverviewDoubleClick(x, y, Overview.ActualWidth);
        }
    }

    private void OnOverviewMove(object sender, MouseEventArgs eventArgs)
    {
        Point point = eventArgs.GetPosition(Overview);
        if (Overview.IsMouseCaptured)
        {
            Model?.OverviewDrag(point.X, point.Y, Overview.ActualWidth);
            return;
        }

        string tip = Model?.OverviewTipAt(point.X, point.Y, Overview.ActualWidth) ?? "";
        Overview.ToolTip = tip.Length == 0 ? null : tip;
    }

    private void OnOverviewRelease(object sender, MouseButtonEventArgs eventArgs)
    {
        Overview.ReleaseMouseCapture();
        Model?.OverviewRelease();
    }

    /// <summary>A right-click on a track row of the strip opens that track's menu.</summary>
    private void OnOverviewRightClick(object sender, MouseButtonEventArgs eventArgs)
    {
        FocusMusic();
        Point point = eventArgs.GetPosition(Overview);
        ShowMenu(Model?.OverviewMenuAt(point.X, point.Y, Overview.ActualWidth) ?? [], null, Overview);
        eventArgs.Handled = true;
    }

    /// <summary>Left and Right move one bar, Home and End go to the first and last bar, Up and Down to the track above and below.</summary>
    private static OverviewMove? OverviewMoveOf(Key key) => key switch
    {
        Key.Left => OverviewMove.PreviousBar,
        Key.Right => OverviewMove.NextBar,
        Key.Home => OverviewMove.FirstBar,
        Key.End => OverviewMove.LastBar,
        Key.Up => OverviewMove.TrackAbove,
        Key.Down => OverviewMove.TrackBelow,
        _ => null,
    };

    /// <summary>The menu key or Shift+F10 on the strip opens the menu of the cursor's track, at its row.</summary>
    private void OnOverviewKeyDown(object sender, KeyEventArgs eventArgs)
    {
        string keyName = PressedKey.Of(eventArgs).ToString();
        bool ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        bool shift = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
        var action = EditorKeys.Find(keyName, ctrl, shift)?.Action;
        if (!ctrl && !shift && OverviewMoveOf(eventArgs.Key) is { } move)
        {
            Model?.OverviewKey(move);
            eventArgs.Handled = true;
        }
        else if (action == EditorAction.GoToBar)
        {
            Model?.OpenGoTo();
            eventArgs.Handled = true;
        }
        else if (action == EditorAction.ContextMenu && Model?.OverviewMenuAtCursor() is { } opened)
        {
            ShowMenu(opened.Items, new Point(0, opened.Top), Overview);
            eventArgs.Handled = true;
        }
    }

    /// <summary>The Go to box opened: the keyboard goes into it.</summary>
    private void OnGoToOpened(object sender, EventArgs eventArgs) =>
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            GoToBox.Focus();
            GoToBox.SelectAll();
        });

    /// <summary>The Find a tool box opened: the keyboard goes into it.</summary>
    private void OnToolFinderOpened(object sender, EventArgs eventArgs) =>
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () => ToolFinderBox.Focus());

    /// <summary>The Find a tool box closed: the keyboard goes back to the music (a tool's dialog, opened after, takes it from there).</summary>
    private void OnToolFinderClosed(object sender, EventArgs eventArgs) => FocusMusic();

    /// <summary>In the box or the list: Up and Down choose a tool, Enter runs it, Esc closes the box.</summary>
    private void OnToolFinderKeyDown(object sender, KeyEventArgs eventArgs)
    {
        if (Model is null)
        {
            return;
        }

        switch (eventArgs.Key)
        {
            case Key.Down:
                Model.MoveFoundToolChoice(1);
                break;
            case Key.Up:
                Model.MoveFoundToolChoice(-1);
                break;
            case Key.Enter:
                RunFoundToolLater();
                break;
            case Key.Escape:
                Model.IsToolFinderOpen = false;
                break;
            default:
                return;
        }

        if (Model.ChosenFoundTool is { } chosen)
        {
            ToolFinderList.ScrollIntoView(chosen);
        }

        eventArgs.Handled = true;
    }

    private void OnFoundToolDoubleClick(object sender, MouseButtonEventArgs eventArgs)
    {
        // A double click on the scroll bar or the free part of the list runs nothing.
        if (Model is { } model && ClickedRow.OfLeftClick(ToolFinderList, eventArgs) is FoundItem row)
        {
            model.ChosenFoundTool = row;
            RunFoundToolLater();
        }
    }

    /// <summary>Runs the chosen tool after this key or click is done, so its Enter never reaches the dialog the tool opens.</summary>
    private void RunFoundToolLater() => Dispatcher.BeginInvoke(DispatcherPriority.Background, () => Model?.RunFoundTool());

    /// <summary>The Go to box closed: the keyboard goes back to the music.</summary>
    private void OnGoToClosed(object sender, EventArgs eventArgs) => FocusMusic();

    // The click comes before the button's command runs.
    private void OnGoClick(object sender, RoutedEventArgs eventArgs) => Dispatcher.BeginInvoke(DispatcherPriority.Input, SelectRefusedBarNumber);

    /// <summary>The box stayed open, so the number was refused: the next one typed replaces it.</summary>
    private void SelectRefusedBarNumber()
    {
        if (Model is { IsGoToOpen: true })
        {
            GoToBox.SelectAll();
        }
    }

    private void OnGoToKeyDown(object sender, KeyEventArgs eventArgs)
    {
        if (eventArgs.Key == Key.Enter)
        {
            Model?.GoToBarCommand.Execute(null);
            SelectRefusedBarNumber();
            eventArgs.Handled = true;
        }
        else if (eventArgs.Key == Key.Escape && Model is not null)
        {
            Model.IsGoToOpen = false;
            FocusMusic();
            eventArgs.Handled = true;
        }
    }

    /// <summary>Esc in the Tracks list closes it and gives the keyboard back to the music.</summary>

    /// <summary>A right-click opens the menu of the note, bar or track under the pointer.</summary>
    private void OnMusicRightClick(object sender, MouseButtonEventArgs eventArgs)
    {
        MusicArea.Focus();
        var (x, y) = PixelsOf(eventArgs);
        ShowMenu(Model?.MenuAt(x, y) ?? [], null, MusicArea);
        eventArgs.Handled = true;
    }

    /// <summary>The mouse took the thumb of a volume or pan slider of the track strip: the drag sounds the value on the way and is one undo step.</summary>
    private void OnLevelDragStarted(object sender, DragStartedEventArgs eventArgs)
    {
        if (sender is FrameworkElement { DataContext: TrackChoice choice, Tag: string kind })
        {
            Model?.BeginLevelDrag(choice, kind == "Volume");
        }
    }

    private void OnLevelDragCompleted(object sender, DragCompletedEventArgs eventArgs)
    {
        if (sender is FrameworkElement { DataContext: TrackChoice choice })
        {
            Model?.EndLevelDrag(choice);
        }
    }

    /// <summary>The "..." of a track in the track strip: the track menu of that track, under the button.</summary>
    private void OnTrackStripMenuClick(object sender, RoutedEventArgs eventArgs)
    {
        if (sender is FrameworkElement { DataContext: TrackChoice choice } button && Model is { } model)
        {
            ShowMenu(model.TrackMenuOf(choice), new Point(0, button.ActualHeight), button);
            // Handled: the editor's click handler would give the keys to the music, and the menu closes when it loses them.
            eventArgs.Handled = true;
        }
    }

    /// <summary>
    /// A status line item was clicked, or pressed with Enter or Space: Bar opens the Go to box; the others open their short list (StatusPicks) above the item, the value that is on ticked.
    /// A pick closes the list, so does Esc; the keyboard then goes back to the music.
    /// </summary>
    private void OnStatusPickClick(object sender, RoutedEventArgs eventArgs)
    {
        if (sender is not Button { Tag: StatusPickKind kind } button || Model is not { } model)
        {
            return;
        }

        // Handled: the editor's click handler would give the keys to the music, and the list closes when it loses them.
        eventArgs.Handled = true;
        if (kind == StatusPickKind.Bar)
        {
            model.PickStatus(kind, 0);
            return;
        }

        var list = new ContextMenu { Style = (Style)FindResource("IconContextMenu"), PlacementTarget = button, Placement = PlacementMode.Top };
        var choices = model.StatusChoices(kind);
        for (int index = 0; index < choices.Count; index++)
        {
            int picked = index;
            var line = new MenuItem { Header = choices[index].Label, Style = (Style)FindResource("IconMenuItem") };
            ShowOnOff(line, choices[index].IsCurrent);
            line.Click += (_, _) => model.PickStatus(kind, picked);
            list.Items.Add(line);
        }

        list.Closed += (_, _) => Dispatcher.BeginInvoke(DispatcherPriority.Background, FocusMusic);
        list.IsOpen = true;
    }

    /// <summary>Opens the menu of the selected item under the cursor (the menu key, Shift+F10).</summary>
    private void ShowMenuAtCursor()
    {
        if (Model?.MenuAtCursor() is not { } opened)
        {
            return;
        }

        double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        ShowMenu(opened.Items, new Point(opened.X / scale, opened.Y / scale), MusicArea);
    }

    /// <summary>Shows the lines as a menu at the pointer, or at the point (in the units of <paramref name="target"/>) when one is given.</summary>
    private void ShowMenu(IReadOnlyList<MenuEntry> entries, Point? at, FrameworkElement target)
    {
        var hold = Model?.TakeMenuHold();
        if (entries.Count == 0)
        {
            hold?.Dispose();
            return;
        }

        var menu = new ContextMenu { Style = (Style)FindResource("IconContextMenu"), PlacementTarget = target };
        entries.ToList().ForEach(entry => menu.Items.Add(MenuItemOf(entry)));
        if (at is { } point)
        {
            menu.Placement = PlacementMode.Relative;
            menu.HorizontalOffset = point.X;
            menu.VerticalOffset = point.Y;
        }
        else
        {
            menu.Placement = PlacementMode.MousePoint;
        }

        // Windows closes the menu before it raises the line's Click, so the hold is given back afterwards, not in Closed itself.
        menu.Closed += (_, _) => Dispatcher.BeginInvoke(DispatcherPriority.Background, () => hold?.Dispose());
        menu.IsOpen = true;
    }

    private MenuItem MenuItemOf(MenuEntry entry)
    {
        var item = new MenuItem { Header = entry.Label, InputGestureText = entry.Shortcut, IsEnabled = entry.IsEnabled, Style = (Style)FindResource("IconMenuItem") };
        if (entry.Children is null)
        {
            item.Click += (sender, eventArgs) => Model?.RunMenu(entry);
            return item;
        }

        entry.Children.ToList().ForEach(child => item.Items.Add(MenuItemOf(child)));
        return item;
    }

    private readonly PressedSpot musicPress = new();
    private readonly PressedSpot overviewPress = new();

    private (double X, double Y) PlaceInWindow(UIElement element)
    {
        Point corner = element.TranslatePoint(default, Window.GetWindow(this));
        return (corner.X, corner.Y);
    }

    // In the same pixels as PixelsOf.
    private (double X, double Y) MusicAreaPlace()
    {
        double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        var (x, y) = PlaceInWindow(MusicArea);
        return (x * scale, y * scale);
    }

    private (double X, double Y) PixelsOf(MouseEventArgs eventArgs)
    {
        double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        Point point = eventArgs.GetPosition(MusicArea);
        return (point.X * scale, point.Y * scale);
    }

    /// <summary>The keys of the Editor (EditorKeys is the list). A key with Alt alone is left to the menus of Windows; Ctrl+Alt keys are the Editor's (the section keys).</summary>
    private void OnMusicKeyDown(object sender, KeyEventArgs eventArgs)
    {
        var modifiers = Keyboard.Modifiers;
        bool alt = modifiers.HasFlag(ModifierKeys.Alt);
        if (alt && !modifiers.HasFlag(ModifierKeys.Control))
        {
            return;
        }

        // Windows reports F10 as a system key: the key itself is in SystemKey.
        string keyName = PressedKey.Of(eventArgs).ToString();
        bool ctrl = modifiers.HasFlag(ModifierKeys.Control);
        bool shift = modifiers.HasFlag(ModifierKeys.Shift);
        if (IsHeldOnceKey(eventArgs, EditorKeys.FindInScore(keyName, ctrl, shift, alt, Model?.TrackTakesLetters == true)?.Action))
        {
            eventArgs.Handled = true;
            return;
        }

        var action = EditorKeys.Find(keyName, ctrl, shift, alt: alt)?.Action;
        if (action == EditorAction.ContextMenu)
        {
            ShowMenuAtCursor();
            eventArgs.Handled = true;
            return;
        }

        if (Model?.PressKey(keyName, ctrl, shift, alt) == true)
        {
            eventArgs.Handled = true;
        }
    }

    /// <summary>A repeated message of a key that acts once per press: it is taken and nothing runs.</summary>
    private static bool IsHeldOnceKey(KeyEventArgs eventArgs, EditorAction? action) =>
        eventArgs.IsRepeat && action is { } found && EditorKeys.ActsOncePerPress(found);

    private BesidePlace PlaceBesideTheMusic()
    {
        if (Overview.IsKeyboardFocusWithin)
        {
            return BesidePlace.OverviewStrip;
        }

        return Keyboard.FocusedElement switch
        {
            Slider => BesidePlace.Slider,
            ButtonBase => BesidePlace.Button,
            _ => BesidePlace.Elsewhere,
        };
    }

    /// <summary>
    /// The piano roll's own keys, while it has the keyboard: Ctrl+Plus and Ctrl+Minus zoom it (they win over the score's zoom keys), and Tab, in the
    /// split view, goes to the score (BR-GA29; the score's own Tab keeps switching tab and staff, so F6 brings the keyboard back to the roll).
    /// </summary>
    private bool RunRollKey(KeyEventArgs eventArgs)
    {
        if (!RollView.IsKeyboardFocusWithin || FocusedControl.TakesKeysItself())
        {
            return false;
        }

        if (eventArgs.Key == Key.Tab && LeaveRollByTab())
        {
            return true;
        }

        return RollView.HandleKey(eventArgs);
    }

    /// <summary>Tab and Shift+Tab on the roll's notes (see <see cref="KeyOwnership.TabInRoll"/>). False when Tab walks on as usual.</summary>
    private bool LeaveRollByTab()
    {
        var view = Model?.MusicView ?? MusicViewKind.Score;
        bool shift = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
        switch (KeyOwnership.TabInRoll(view, RollView.IsKeyboardFocused, shift))
        {
            case RollTabTarget.Score:
                MusicArea.Focus();
                return true;
            case RollTabTarget.RollLists:
                return FocusFirstControl(RollView.ToolBar);
            default:
                return false;
        }
    }

    /// <summary>
    /// A key of EditorKeys that the window runs itself (files, bars, spelling, views, checking) works from any part of the Editor, except while a text box or a drop-down list has the keyboard
    /// (Ctrl+Insert and Ctrl+Delete are copy and delete word there) or the song list has it (its own keys pick, open, rename and delete the picked song: see OnSongTreeKeyDown).
    /// </summary>
    private bool RunWindowKey(KeyEventArgs eventArgs)
    {
        var modifiers = Keyboard.Modifiers;
        if (Model is null || FocusedControl.TakesKeysItself() || IsInSongTree(Keyboard.FocusedElement))
        {
            return false;
        }

        string keyName = PressedKey.Of(eventArgs).ToString();
        var action = EditorKeys.FindInScore(keyName, modifiers.HasFlag(ModifierKeys.Control), modifiers.HasFlag(ModifierKeys.Shift), modifiers.HasFlag(ModifierKeys.Alt), Model.TrackTakesLetters)?.Action;
        if (action is not { } found)
        {
            return false;
        }

        // Space, Undo and Redo are meant for the song also while a slider, the overview strip or (Undo and Redo) a button has the keyboard.
        bool isBesideTheMusic = KeyOwnership.RunsBesideTheMusic(PlaceBesideTheMusic(), found, keyName, Model.IsDraggingLevel);
        if (!isBesideTheMusic && !EditorKeys.IsRunByWindow(found))
        {
            return false;
        }

        if (IsHeldOnceKey(eventArgs, found))
        {
            return true;
        }

        if (isBesideTheMusic)
        {
            return Model.PressKey(keyName, modifiers.HasFlag(ModifierKeys.Control), modifiers.HasFlag(ModifierKeys.Shift), modifiers.HasFlag(ModifierKeys.Alt));
        }

        Model.RunWindowAction(found);
        return true;
    }

    /// <summary>
    /// The keys of Open a song and Save as the key list has them, run as their menu lines run. They work from a box, a list or the files panel too
    /// when they have Ctrl or Alt or are a function key (<see cref="EditorKeys.FileActionOf"/>).
    /// </summary>
    internal bool RunFileKey(KeyEventArgs eventArgs)
    {
        if (Model is null || IsAnyMenuOpen())
        {
            return false;
        }

        var modifiers = Keyboard.Modifiers;
        string keyName = PressedKey.Of(eventArgs).ToString();
        bool isInBox = FocusedControl.TakesKeysItself() || IsInSongTree(Keyboard.FocusedElement);
        var action = EditorKeys.FileActionOf(EditorKeys.All, keyName, modifiers.HasFlag(ModifierKeys.Control), modifiers.HasFlag(ModifierKeys.Shift), modifiers.HasFlag(ModifierKeys.Alt), isInBox);
        if (action is null)
        {
            return false;
        }

        ICommand command = action == EditorAction.OpenSong ? Model.OpenSongCommand : Model.SaveCommand;
        if (command.CanExecute(null))
        {
            command.Execute(null);
        }

        return true;
    }

    // Under the cover only F6 (to the song search box) and the keys of the whole program do something.
    private void TakeKeyWhileOpening(KeyEventArgs eventArgs)
    {
        var modifiers = Keyboard.Modifiers;
        var key = PressedKey.Of(eventArgs);
        if (key == Key.F6 && (modifiers & ~ModifierKeys.Shift) == ModifierKeys.None && FilesPanel.IsVisible)
        {
            SongSearchBox.Focus();
            eventArgs.Handled = true;
            return;
        }

        eventArgs.Handled = !EditorKeys.PassesWhileOpening(key.ToString(), modifiers.HasFlag(ModifierKeys.Control), modifiers.HasFlag(ModifierKeys.Shift), modifiers.HasFlag(ModifierKeys.Alt));
    }

    /// <summary>
    /// F6 and Shift+F6 move between the files panel, the toolbar, the notices and the check bar, the music, the piano roll, the song overview, the fretboard and percussion panes, the track strip,
    /// the status line and the details panel, so the keyboard reaches every part (Tab inside the music switches tab and staff). A panel that is hidden is left out, and so are notices without a button.
    /// </summary>
    private void OnEditorKeyDown(object sender, KeyEventArgs eventArgs)
    {
        // While a song is read in the background the old song takes no key (the files panel stays usable: another song may be chosen).
        if (Model?.IsOpening == true && !FilesPanel.IsKeyboardFocusWithin)
        {
            TakeKeyWhileOpening(eventArgs);
            return;
        }

        // Asked here, so Esc ends a drag on the score or the overview strip wherever the keyboard is (the roll too).
        if (eventArgs.Key == Key.Escape && (CancelScoreDrag() || CancelOverviewDrag()))
        {
            eventArgs.Handled = true;
            return;
        }

        if (OpenMenuOnAltLetter(eventArgs))
        {
            eventArgs.Handled = true;
            return;
        }

        keyPressedButton = eventArgs.Key is Key.Enter or Key.Space && Keyboard.FocusedElement is ButtonBase;
        // Only F6 and Shift+F6 switch the part; a key with Ctrl or Alt goes on to the tool and key lists like any other.
        bool isPartKey = eventArgs.Key == Key.F6 && (Keyboard.Modifiers & ~ModifierKeys.Shift) == ModifierKeys.None;
        if (!isPartKey)
        {
            // An open menu keeps its keys: no tool may change the song behind it.
            eventArgs.Handled = !IsAnyMenuOpen() && (RunRollKey(eventArgs) || RunFileKey(eventArgs) || RunWindowKey(eventArgs));
            return;
        }

        (UIElement[] Inside, Func<bool> Focus)[] allAreas =
        [
            ([FilesPanel], SongSearchBox.Focus),
            ([ToolbarFile, ToolbarOptions, MenuBar], OpenSongButton.Focus),
            ([NoticeRows], () => FirstShownButton(NoticeRows)?.Focus() == true),
            ([ScorePane], MusicArea.Focus),
            ([RollView], () => RollView.Focus()),
            ([Overview], Overview.Focus),
            ([FretboardPanel], () => FocusFirstControl(FretboardPanel)),
            ([PercussionPanel], () => FocusFirstControl(PercussionPanel)),
            ([TrackStrip, AudioCard], () => FocusFirstControl(TrackStrip)),
            ([StatusRow], () => FocusFirstControl(StatusRow)),
            ([SidePanel], () => FocusFirstControl(SidePanel)),
        ];
        var areas = allAreas.Where(area => area.Inside[0].IsVisible && (area.Inside[0] != NoticeRows || FirstShownButton(NoticeRows) is not null)).ToArray();
        int current = Array.FindIndex(areas, area => area.Inside.Any(part => part.IsKeyboardFocusWithin));
        int step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? -1 : 1;
        areas[(current + step + areas.Length) % areas.Length].Focus();
        eventArgs.Handled = true;
    }

    /// <summary>The first button that shows inside a part, or null: a notice without one is no place for the keyboard.</summary>
    private static ButtonBase? FirstShownButton(DependencyObject part)
    {
        for (int index = 0; index < VisualTreeHelper.GetChildrenCount(part); index++)
        {
            var child = VisualTreeHelper.GetChild(part, index);
            var found = child is ButtonBase { IsVisible: true, IsEnabled: true, Focusable: true } button ? button : FirstShownButton(child);
            if (found is not null)
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>Puts the keyboard on the first control inside a part (the part itself takes no focus).</summary>
    private static bool FocusFirstControl(FrameworkElement part) => part.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
}
