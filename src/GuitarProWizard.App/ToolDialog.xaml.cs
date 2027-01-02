using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.App;

/// <summary>
/// The one dialog of every score tool: a row per <see cref="ToolField"/> (a number with - and +, a drop-down, a check box, a note and
/// an octave, a saved name), the preview sentence and OK / Cancel. A row whose field is shown only for some settings comes and goes as
/// they change. Keyboard only works too: Tab walks the rows, Enter is OK, Esc is Cancel. OK closes it with the chosen values
/// (<see cref="Chosen"/>); a value that does not suit its field keeps the window open and says why. ToolRunner runs the tool.
/// </summary>
public partial class ToolDialog : Window
{
    private const int LowestOctave = -1;
    private const int OctaveCount = 11;
    private const int FallbackPitch = 40;
    private const double MultilineBoxHeight = 72;
    private static readonly TimeSpan TrialWait = TimeSpan.FromMilliseconds(250);

    private static readonly string[] PitchClassNames = ["C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B"];
    /// <summary>The note drop-down's entries: one per pitch class, a black key under both its spellings (the value kept is the sharp name of <see cref="PitchClassNames"/>).</summary>
    private static readonly string[] PitchClassShownNames = [.. Enumerable.Range(0, PitchClassNames.Length).Select(GuitarProWizard.Core.Pitch.KeyNames.PitchClassNameBothWays)];

    /// <summary>The heading of a list of rows (one row per found note) that replaces the typed rules box.</summary>
    private const string RowsLabel = "Notes";

    private static readonly string[] OctaveNames = [.. Enumerable.Range(LowestOctave, OctaveCount).Select(octave => octave.ToString(CultureInfo.InvariantCulture))];

    private readonly ToolRequest request;
    private readonly List<Row> rows = [];
    // The boxes with a label beside each line: by the key their labels come under.
    private readonly Dictionary<string, Action<string>> lineLabels = [];
    private readonly DispatcherTimer trialTimer = new() { Interval = TrialWait };
    private bool isBuilt;

    public ToolDialog(ToolRequest request)
    {
        this.request = request;
        InitializeComponent();
        Title = request.Tool.Label;
        var replaced = request.Tool.SavedItems?.ReplacedKeys ?? [];
        foreach (var field in request.Tool.Fields.Where(field => !replaced.Contains(field.Key)))
        {
            rows.Add(AddRow(field, request.Values.Text(field.Key)));
        }

        AddSavedRow();
        settingsSeen = SettingsText();
        isBuilt = true;

        trialTimer.Tick += (sender, eventArgs) => ShowChange();
        bool hasTrial = request.Trial is not null;
        ShowChangeBox.Visibility = hasTrial ? Visibility.Visible : Visibility.Collapsed;
        ShowChangeBox.IsChecked = hasTrial && request.ShowsChange;
        Ticks.WhenTicked(ShowChangeBox, OnShowChangeTicked);
        Closed += (sender, eventArgs) => trialTimer.Stop();
        OnChanged();
        SourceInitialized += (sender, eventArgs) => WindowPlacementKeeper.LimitHeight(this, Owner);
        Loaded += (sender, eventArgs) => PlaceBesideTheMusic();
        Loaded += (sender, eventArgs) => FocusRow(FirstFocusedRow()?.Focus);
    }

    /// <summary>The settings of the OK press; null when the dialog was cancelled.</summary>
    public ToolValues? Chosen { get; private set; }

    /// <summary>
    /// At the right edge of the Editor, on its monitor, so the music it changes stays in sight. A window that grows later (a choice shows more
    /// settings) moves up, so OK stays on the screen.
    /// </summary>
    private void PlaceBesideTheMusic()
    {
        WindowPlacementKeeper.PlaceBeside(this, Owner);
        SizeChanged += (sender, eventArgs) => WindowPlacementKeeper.KeepBottomInside(this);
    }

    /// <summary>One setting on screen: what comes and goes with its visibility, the control that takes the keyboard, and how its text is read.</summary>
    private sealed record Row(ToolField Field, FrameworkElement Shown, Control Focus, Func<string> Read, Action<string> Write);

    private Row AddRow(ToolField field, string text)
    {
        if (field.Kind == ToolFieldKind.Toggle)
        {
            var toggle = MakeToggle(field, text);
            toggle.Margin = new Thickness(0, 6, 0, 0);
            var toggleRow = new StackPanel { ToolTip = field.Explanation };
            toggleRow.Children.Add(toggle);
            AddExplanation(toggleRow, toggle, field);
            FieldRows.Children.Add(toggleRow);
            return new Row(field, toggleRow, toggle, () => ToolField.ToggleText(toggle.IsChecked == true), text => toggle.IsChecked = text == ToolField.ToggleText(true));
        }

        var (element, focus, read, write) = field.Kind switch
        {
            ToolFieldKind.Choice => MakeChoice(field, text),
            ToolFieldKind.SongTicks => MakeSongTicks(field, text),
            ToolFieldKind.Ticks => MakeTicks(field, text, field.Choices!.Zip(field.ChoiceKeys!)),
            ToolFieldKind.Number => MakeNumber(field, text),
            ToolFieldKind.Pitch => MakePitch(field, text),
            ToolFieldKind.SavedName => MakeSavedName(field, text),
            ToolFieldKind.StepPattern or ToolFieldKind.OrderList => MakeSlots(field, text),
            ToolFieldKind.NoteList => MakeNoteList(field, text),
            ToolFieldKind.NoteSet => MakeNoteSet(field, text),
            ToolFieldKind.ChordList => MakeChordList(field, text),
            ToolFieldKind.Curve => MakeCurve(field, text),
            ToolFieldKind.PairList when field.Choices is { Count: > 0 } => MakeNamedNotes(field, text),
            ToolFieldKind.PairList when request.Found.Count + request.FoundDrums.Count > 0 => MakePairList(field, text),
            _ => MakeText(field, text),
        };
        if (string.IsNullOrEmpty(System.Windows.Automation.AutomationProperties.GetName(focus)))
        {
            System.Windows.Automation.AutomationProperties.SetName(focus, field.Label);
        }
        var row = new StackPanel { ToolTip = field.Explanation };
        bool isDrawnAsRows = field.Kind == ToolFieldKind.PairList && field.Choices is not { Count: > 0 } && request.Found.Count + request.FoundDrums.Count > 0;
        row.Children.Add(new TextBlock { Text = isDrawnAsRows ? RowsLabel : field.Label, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 4) });
        row.Children.Add(field.Key == HumanizeNotes.SeedKey && focus is TextBox seedBox ? WithRollButton(element, seedBox) : element);
        AddExplanation(row, focus, field);
        // The graph is the top of the window; the other settings stay under it.
        FieldRows.Children.Insert(field.Kind == ToolFieldKind.Curve ? 0 : FieldRows.Children.Count, row);
        return new Row(field, row, focus, read, write);
    }

    /// <summary>The explanation is a line under the row, so it is read without hovering (as on the settings page), and the control's help text.</summary>
    private void AddExplanation(StackPanel row, Control focus, ToolField field)
    {
        if (string.IsNullOrEmpty(field.Explanation))
        {
            return;
        }

        System.Windows.Automation.AutomationProperties.SetHelpText(focus, field.Explanation);
        row.Children.Add(new TextBlock { Text = field.Explanation, Style = (Style)FindResource("Hint"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
    }

    /// <summary>
    /// The seed row (<paramref name="seedRow"/>, the box itself or the box with its - and + buttons) with a Roll button beside it: Roll puts a new random
    /// seed in the box, so OK runs the tool on a new roll of the dice.
    /// </summary>
    private static DockPanel WithRollButton(FrameworkElement seedRow, TextBox seedBox)
    {
        var button = new Button { Content = "New random", MinWidth = 70, Margin = new Thickness(8, 0, 0, 0) };
        System.Windows.Automation.AutomationProperties.SetName(button, "New random");
        button.Click += (sender, eventArgs) =>
        {
            seedBox.Text = HumanizeNotes.RollSeed(Random.Shared).ToString(CultureInfo.InvariantCulture);
            // After a click Enter is OK again; a button pressed with a key keeps the keyboard, so it can be pressed again.
            if (System.Windows.Input.InputManager.Current.MostRecentInputDevice is System.Windows.Input.MouseDevice)
            {
                seedBox.Focus();
            }
        };
        var panel = new DockPanel();
        DockPanel.SetDock(button, Dock.Right);
        panel.Children.Add(button);
        panel.Children.Add(seedRow);
        // The button is added first for the layout; Tab goes to the seed box first, as the row reads.
        System.Windows.Input.KeyboardNavigation.SetTabNavigation(panel, System.Windows.Input.KeyboardNavigationMode.Local);
        seedBox.TabIndex = 0;
        button.TabIndex = 1;
        return panel;
    }

    private (FrameworkElement, Control, Func<string>, Action<string>) MakeText(ToolField field, string text)
    {
        var box = new TextBox { Text = text };
        box.TextChanged += (sender, eventArgs) => OnChanged();
        if (!field.IsMultiline)
        {
            return (box, box, () => box.Text.Trim(), text => box.Text = text);
        }

        // Enter starts a new line here; the one-line boxes refuse it. Line breaks are kept as \n, as the song holds them.
        box.AcceptsReturn = true;
        box.TextWrapping = TextWrapping.Wrap;
        box.MinHeight = MultilineBoxHeight;
        box.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        FrameworkElement shown = field.HasLineLabels ? WithLineLabels(field, box) : box;
        return (shown, box, () => box.Text.Replace("\r\n", "\n").Trim(), text => box.Text = text);
    }

    // A narrow column left of the box, drawn as the box draws its lines, that scrolls with it.
    private DockPanel WithLineLabels(ToolField field, TextBox box)
    {
        // A wrapped line would move the labels off their lines.
        box.TextWrapping = TextWrapping.NoWrap;
        box.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
        var labels = new TextBox
        {
            IsReadOnly = true,
            IsTabStop = false,
            Focusable = false,
            MinWidth = 56,
            Margin = new Thickness(0, 0, 4, 0),
            BorderBrush = System.Windows.Media.Brushes.Transparent,
            Background = System.Windows.Media.Brushes.Transparent,
            VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
            MaxHeight = MultilineBoxHeight,
        };
        box.MaxHeight = MultilineBoxHeight;
        System.Windows.Automation.AutomationProperties.SetName(labels, $"{field.Label} bar numbers");
        box.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((sender, eventArgs) => labels.ScrollToVerticalOffset(box.VerticalOffset)));
        // The labels are those of the text without the empty lines before it.
        lineLabels[ToolField.LineLabelsKey(field.Key)] = text =>
            labels.Text = new string('\n', box.Text.TakeWhile(char.IsWhiteSpace).Count(letter => letter == '\n')) + text;
        var panel = new DockPanel();
        DockPanel.SetDock(labels, Dock.Left);
        panel.Children.Add(labels);
        panel.Children.Add(box);
        return panel;
    }

    /// <summary>A number box with − and + beside it; the buttons step by one inside the field's range.</summary>
    private (FrameworkElement, Control, Func<string>, Action<string>) MakeNumber(ToolField field, string text)
    {
        var box = new TextBox { Text = text };
        box.TextChanged += (sender, eventArgs) => OnChanged();
        var panel = new DockPanel();
        // The order is "− value +": the minus sign (a true minus, not a hyphen) at the left, the plus at the right.
        foreach (var (label, step, dock) in new[] { ("\u2212", -1, Dock.Left), ("+", 1, Dock.Right) })
        {
            var button = new Button { Content = label, MinWidth = 36, Margin = dock == Dock.Left ? new Thickness(0, 0, 4, 0) : new Thickness(4, 0, 0, 0), IsTabStop = false, Focusable = false };
            System.Windows.Automation.AutomationProperties.SetName(button, $"{field.Label} {(step > 0 ? "up" : "down")}");
            button.Click += (sender, eventArgs) => box.Text = Step(box.Text, step, field).ToString(CultureInfo.InvariantCulture);
            DockPanel.SetDock(button, dock);
            panel.Children.Add(button);
        }

        panel.Children.Add(box);
        return (panel, box, () => box.Text.Trim(), text => box.Text = text);
    }

    private static int Step(string text, int step, ToolField field)
    {
        int now = int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int number) ? number : int.Parse(field.Default, CultureInfo.InvariantCulture);
        return Math.Clamp(now + step, field.Min, field.Max);
    }

    private (FrameworkElement, Control, Func<string>, Action<string>) MakeChoice(ToolField field, string text)
    {
        var choices = request.SongChoices.TryGetValue(field.Key, out var fromSong) ? fromSong : field.ShownChoices();
        var box = new ComboBox { ItemsSource = choices, SelectedItem = text };
        string chosen = text;
        box.SelectionChanged += (sender, eventArgs) =>
        {
            if (box.SelectedItem is not string picked)
            {
                return;
            }

            if (picked == ScaleCatalog.MyScalesLine)
            {
                // Once the list has closed: a window that opens inside its click would keep it open.
                Dispatcher.BeginInvoke(() => OpenMyScales(field, box, chosen));
                return;
            }

            chosen = picked;
            OnChanged();
        };
        return (box, box, () => box.SelectedItem is ScaleCatalog.MyScalesLine ? chosen : box.SelectedItem as string ?? "", text => box.SelectedItem = text);
    }

    /// <summary>The line My scales… of a scale list: its window, then the list read again with the scale saved there, or the one from before.</summary>
    private void OpenMyScales(ToolField field, ComboBox box, string before)
    {
        string? saved = MyScalesWindow.Open(this);
        box.ItemsSource = field.ShownChoices();
        box.SelectedItem = ScaleCatalog.ChoiceAfterMyScales(field.CurrentChoices(), saved, before);
    }

    /// <summary>A tick box for each choice the song gives (the tracks, "2: Bass"); kept as the ticked numbers with spaces between ("2 3").</summary>
    private (FrameworkElement, Control, Func<string>, Action<string>) MakeSongTicks(ToolField field, string text)
    {
        var choices = request.SongChoices.TryGetValue(field.Key, out var fromSong) ? fromSong : [];
        return MakeTicks(field, text, choices.Select(choice => (choice, new string([.. choice.TakeWhile(char.IsAsciiDigit)]))));
    }

    /// <summary>A tick box for each choice; kept as the saved words of the ticked ones with spaces between.</summary>
    private (FrameworkElement, Control, Func<string>, Action<string>) MakeTicks(ToolField field, string text, IEnumerable<(string Choice, string Saved)> choices)
    {
        // The field's label names the group; each box keeps its own track as its name (the first box was read as the label, without its track).
        var panel = new StackPanel();
        System.Windows.Automation.AutomationProperties.SetName(panel, field.Label);
        var boxes = new List<(CheckBox Box, string Saved)>();
        foreach (var (choice, saved) in choices)
        {
            var box = new CheckBox { Content = NameText.Of(choice), Margin = new Thickness(0, 2, 0, 2) };
            System.Windows.Automation.AutomationProperties.SetName(box, choice);
            Ticks.WhenTicked(box, OnChanged);
            boxes.Add((box, saved));
            panel.Children.Add(box);
        }

        void Write(string ticked)
        {
            string[] words = ticked.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            boxes.ForEach(entry => entry.Box.IsChecked = words.Contains(entry.Saved));
        }

        Write(text);
        Control focus = boxes.Count > 0 ? boxes[0].Box : new ContentControl();
        return (panel, focus, () => string.Join(' ', boxes.Where(entry => entry.Box.IsChecked == true).Select(entry => entry.Saved)), Write);
    }

    /// <summary>A note and its octave as two drop-downs (C4 is middle C); kept as the note's name, such as C#4.</summary>
    private (FrameworkElement, Control, Func<string>, Action<string>) MakePitch(ToolField field, string text)
    {
        int pitch = NoteNames.TryParse(text, out int parsed) ? parsed : FallbackPitch;
        int pitchClass = ((pitch % PitchClassNames.Length) + PitchClassNames.Length) % PitchClassNames.Length;
        var names = new ComboBox { ItemsSource = PitchClassShownNames, SelectedIndex = pitchClass, MinWidth = 80 };
        var octaves = new ComboBox { ItemsSource = OctaveNames, SelectedItem = NoteNames.ToName(pitch)[PitchClassNames[pitchClass].Length..], MinWidth = 80, Margin = new Thickness(8, 0, 0, 0) };
        System.Windows.Automation.AutomationProperties.SetName(names, field.Label);
        System.Windows.Automation.AutomationProperties.SetName(octaves, $"{field.Label} octave");
        names.SelectionChanged += (sender, eventArgs) => OnChanged();
        octaves.SelectionChanged += (sender, eventArgs) => OnChanged();
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        panel.Children.Add(names);
        panel.Children.Add(octaves);
        return (panel, names, () => $"{PitchClassNames[Math.Max(0, names.SelectedIndex)]}{octaves.SelectedItem}", text =>
        {
            if (NoteNames.TryParse(text, out int written))
            {
                string name = NoteNames.ToName(written);
                names.SelectedIndex = ((written % PitchClassNames.Length) + PitchClassNames.Length) % PitchClassNames.Length;
                octaves.SelectedItem = name[PitchClassNames[names.SelectedIndex].Length..];
            }
        }
        );
    }

    /// <summary>The saved names in a drop-down where a new name can be typed (to save under it).</summary>
    private (FrameworkElement, Control, Func<string>, Action<string>) MakeSavedName(ToolField field, string text)
    {
        var box = new ComboBox { ItemsSource = field.CurrentChoices() };
        TypedList.Apply(box);
        box.Text = text;
        box.AddHandler(TextBoxBase.TextChangedEvent, new TextChangedEventHandler((sender, eventArgs) => OnChanged()));
        box.SelectionChanged += (sender, eventArgs) => OnChanged();
        return (box, box, () => box.Text.Trim(), text => box.Text = text);
    }

    private CheckBox MakeToggle(ToolField field, string text)
    {
        var box = new CheckBox { Content = field.Label, IsChecked = text == ToolField.ToggleText(true) };
        Ticks.WhenTicked(box, OnChanged);
        return box;
    }

    /// <summary>The settings as chosen now; the rows the saved-item buttons replace keep their defaults.</summary>
    private ToolValues ReadValues()
    {
        var texts = request.Tool.Fields.ToDictionary(field => field.Key, field => field.Default);
        foreach (var row in rows)
        {
            texts[row.Field.Key] = row.Read();
        }

        return new ToolValues(texts);
    }

    /// <summary>A setting changed: rows come and go with the settings, and the preview sentence follows (none while a setting does not suit its field).</summary>
    private void OnChanged()
    {
        if (!isBuilt || isSyncing)
        {
            return;
        }

        // The boxes that follow and the sentence read the music as it was when the dialog opened, not the change shown a moment ago; the timer shows the change again.
        request.Trial?.TakeBackShown();
        FollowSettingsWithGraph(ReadValues());
        FillFollowingBoxes();
        var values = ReadValues();
        foreach (var row in rows)
        {
            row.Shown.Visibility = row.Field.IsShown(values) ? Visibility.Visible : Visibility.Collapsed;
        }

        bool isReady = values.Problem(request.Tool.Fields).Length == 0;
        PreviewText.Text = isReady ? request.Preview(values) : "";
        ProblemText.Text = "";
        DoneText.Text = "";
        trialTimer.Stop();
        trialTimer.Start();
    }

    /// <summary>The boxes that follow another setting from the song (the Lyrics window's verses follow From bar) get their new text.</summary>
    private void FillFollowingBoxes()
    {
        if (request.Following is not { } follow)
        {
            return;
        }

        isSyncing = true;
        try
        {
            foreach (var (key, text) in follow(ReadValues()))
            {
                rows.FirstOrDefault(row => row.Field.Key == key)?.Write(text);
                if (lineLabels.TryGetValue(key, out var writeLabels))
                {
                    writeLabels(text);
                }
            }
        }
        finally
        {
            isSyncing = false;
        }
    }

    /// <summary>The music shows what OK would do with the settings as they are now; nothing while a setting does not suit its field or would save something.</summary>
    private void ShowChange()
    {
        trialTimer.Stop();
        if (request.Trial is not { } trial || ShowChangeBox.IsChecked != true)
        {
            return;
        }

        var values = ReadValues();
        if (trial.Shown is { } shown && request.Tool.Fields.All(field => shown.Text(field.Key) == values.Text(field.Key)))
        {
            return;
        }

        bool canTry = values.Problem(request.Tool.Fields).Length == 0 && ToolTrial.CanTry(request.Tool, values);
        if (!canTry)
        {
            TakeBackShown(trial);
            return;
        }

        var result = trial.Try(values);
        DrawTrial(trial);
        ProblemText.Text = result.Success ? "" : result.Message;
    }

    private void OnShowChangeTicked()
    {
        bool isOn = ShowChangeBox.IsChecked == true;
        request.ShowsChangeSet?.Invoke(isOn);
        if (isOn)
        {
            ShowChange();
        }
        else if (request.Trial is { } trial)
        {
            TakeBackShown(trial);
        }
    }

    private void TakeBackShown(ToolTrial trial)
    {
        // A setting that was changed took the change out of the song already, without drawing the music.
        if (trial.Shown is null && !trial.IsPictureBehind)
        {
            return;
        }

        trial.Cancel();
        DrawTrial(trial);
    }

    private void DrawTrial(ToolTrial trial)
    {
        request.TrialChanged?.Invoke();
        trial.PictureDrawn();
    }

    private void OnOkClick(object sender, RoutedEventArgs eventArgs)
    {
        var values = ReadValues();
        if (ShowsFirstFault(values))
        {
            return;
        }

        Chosen = values;
        DialogResult = true;
    }

    /// <summary>True when a shown setting does not suit its field: its sentence is in the red line and the keyboard is on its row (OK and Save).</summary>
    private bool ShowsFirstFault(ToolValues values)
    {
        foreach (var row in rows.Where(row => row.Field.IsShown(values)))
        {
            string problem = row.Field.ProblemOnOk(request.Values.Text(row.Field.Key), values);
            if (problem.Length > 0)
            {
                ShowProblem(problem);
                FocusRow(row.Focus);
                return true;
            }
        }

        return false;
    }

    /// <summary>The row the request asks to start on, else the first row shown.</summary>
    private Row? FirstFocusedRow()
    {
        var shown = rows.Where(row => row.Shown.Visibility == Visibility.Visible).ToList();
        return shown.FirstOrDefault(row => row.Field.Key == request.FocusKey) ?? shown.FirstOrDefault();
    }

    private static void FocusRow(Control? control)
    {
        control?.Focus();
        if (control is TextBox box)
        {
            box.SelectAll();
        }
    }
}
