using System.Windows;
using System.Windows.Controls;
using GuitarProWizard.App.Sound;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.App;

/// <summary>
/// Sets the tuning of one track: a named tuning or a note name for each string, a "Hear" button for each string (one note
/// on the track's instrument) and whether the notes keep their sound or their frets. TuningWindowState holds the logic;
/// the window only shows it. Apply closes the window with true; the Editor then runs the change.
/// </summary>
public partial class TuningWindow : Window, IDisposable
{
    private readonly TuningWindowState state;
    private readonly SongPlayer player = new() { LogsPlays = false };
    private readonly List<TextBox> boxes = [];
    private bool isRefreshing;

    public TuningWindow(TuningWindowState state)
    {
        this.state = state;
        InitializeComponent();
        TrackText.Text = state.TrackName;
        EnterInNameBox.Runs(SaveNameBox, () => OnSaveClick(this, new RoutedEventArgs()));
        CountBox.ItemsSource = Enumerable.Range(Tunings.MinimumStrings, Tunings.MostStrings - Tunings.MinimumStrings + 1).ToList();
        BuildRows();
        ShowTuning();
        // The window can come back after No to the question, so the choice is shown as it was.
        KeepFretsButton.IsChecked = state.Keep == TuningKeep.Frets;
        KeepSoundButton.IsChecked = state.Keep == TuningKeep.Sound;
        Loaded += (sender, eventArgs) => CountBox.Focus();
        player.Finished += _ => player.Stop();
        Closed += (sender, eventArgs) => Dispose();
    }

    /// <summary>Stops a string that is still sounding and deletes its temporary MIDI.</summary>
    public void Dispose()
    {
        player.Dispose();
        GC.SuppressFinalize(this);
    }

    /// <summary>Makes one row per string, the highest on top (again after the number of strings changed).</summary>
    private void BuildRows()
    {
        StringRows.Children.Clear();
        boxes.Clear();
        NamedBox.ItemsSource = state.NamedTunings;
        for (int index = state.StringCount - 1; index >= 0; index--)
        {
            StringRows.Children.Add(MakeRow(index));
        }
    }

    /// <summary>A new number of strings: the typed notes are kept, strings are added or taken at the chosen end, and the rows are made again.</summary>
    private void OnCountChanged(object sender, SelectionChangedEventArgs eventArgs)
    {
        if (isRefreshing || CountBox.SelectedItem is not int count || count == state.StringCount)
        {
            return;
        }

        if (!CommitAll())
        {
            // Only the number goes back: the typed texts stay, so the sentence speaks of a note that is still there.
            CountBox.SelectedItem = state.StringCount;
            return;
        }

        var result = state.SetStringCount(count, EndBox.SelectedIndex == 0);
        ShowProblem(result.Success ? "" : result.Message);
        BuildRows();
        ShowTuning();
    }

    /// <summary>One row: the string's number, its note name (typed), and the Hear button. The highest string (1) is the top row.</summary>
    private DockPanel MakeRow(int index)
    {
        int number = state.StringNumber(index);
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        var hear = new Button
        {
            Content = "Hear",
            MinWidth = 64,
            Margin = new Thickness(8, 0, 0, 0),
            ToolTip = "Play this string as it sounds, with the capo.",
        };
        System.Windows.Automation.AutomationProperties.SetName(hear, $"Hear string {number}");
        var box = new TextBox { VerticalContentAlignment = VerticalAlignment.Center };
        System.Windows.Automation.AutomationProperties.SetName(box, $"String {number}");
        box.LostFocus += (sender, eventArgs) => Commit(index);
        box.TextChanged += (sender, eventArgs) => DoneText.Text = "";
        hear.Click += (sender, eventArgs) => Hear(index);
        var label = new TextBlock { Text = $"String {number}", Width = 70, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(label, Dock.Left);
        DockPanel.SetDock(hear, Dock.Right);
        row.Children.Add(label);
        row.Children.Add(hear);
        row.Children.Add(box);
        // The Hear button is added first for the layout; Tab goes to the box first, as the row reads.
        System.Windows.Input.KeyboardNavigation.SetTabNavigation(row, System.Windows.Input.KeyboardNavigationMode.Local);
        box.TabIndex = 0;
        hear.TabIndex = 1;
        boxes.Add(box);
        return row;
    }

    private void OnSaveNameChanged(object sender, TextChangedEventArgs eventArgs) => DoneText.Text = "";

    /// <summary>Shows why nothing was done (or nothing, for an empty text); only one of the two lines is ever filled.</summary>
    private void ShowProblem(string problem)
    {
        DoneText.Text = "";
        ProblemText.Text = problem;
    }

    private TextBox BoxOf(int index) => boxes[state.StringCount - 1 - index];

    /// <summary>Shows every string and the tuning's name as the state has them, and selects the named tuning when it is one.</summary>
    private void ShowTuning()
    {
        isRefreshing = true;
        for (int index = 0; index < state.StringCount; index++)
        {
            BoxOf(index).Text = state.NoteName(index);
        }

        CountBox.SelectedItem = state.StringCount;
        ShowTuningName();
    }

    /// <summary>Shows the tuning's name and selects it in the named list when it is one; the boxes are left as they are.</summary>
    private void ShowTuningName()
    {
        isRefreshing = true;
        NamedBox.SelectedItem = state.ListedName;
        TuningNameText.Text = state.TuningName;
        isRefreshing = false;
    }

    /// <summary>Hands the typed note name of one box over; false (with the sentence shown) when it is not a note.</summary>
    private bool Commit(int index)
    {
        if (isRefreshing)
        {
            return true;
        }

        var result = state.SetString(index, BoxOf(index).Text);
        // A box that is only left changes nothing, so it keeps the sentence of what was just done.
        if (!result.Success || ProblemText.Text.Length > 0)
        {
            ShowProblem(result.Success ? "" : result.Message);
        }
        if (result.Success)
        {
            // Only this box: another one may hold a note that is typed but not handed over yet.
            BoxOf(index).Text = state.NoteName(index);
            ShowTuningName();
        }

        return result.Success;
    }

    /// <summary>Hands all boxes over at once; false (with the sentence shown, and nothing changed) when one is not a note.</summary>
    private bool CommitAll()
    {
        var texts = Enumerable.Range(0, state.StringCount).Select(index => BoxOf(index).Text).ToList();
        var result = state.SetAll(texts);
        ShowProblem(result.Success ? "" : result.Message);
        if (result.Success)
        {
            ShowTuning();
        }

        return result.Success;
    }

    private void OnNamedChanged(object sender, SelectionChangedEventArgs eventArgs)
    {
        if (!isRefreshing && NamedBox.SelectedItem is string name && state.ChooseNamed(name))
        {
            ShowProblem("");
            ShowTuning();
        }
    }

    /// <summary>Keeps the strings as typed under the name in the box; the named tunings then list it.</summary>
    private void OnSaveClick(object sender, RoutedEventArgs eventArgs)
    {
        if (!CommitAll())
        {
            return;
        }

        string name = SaveNameBox.Text.Trim();
        if (TuningWindowState.IsSaved(name) && !Dialogs.Ask($"Replace the tuning {name}?\n\nA saved tuning with this name already exists.", "Replace"))
        {
            return;
        }

        var result = state.SaveAs(name);
        ShowProblem(result.Success ? "" : result.Message);
        if (result.Success)
        {
            NamedBox.ItemsSource = state.NamedTunings;
            ShowTuning();
            LiveText.SayAgain(DoneText, $"Saved the tuning {name}.");
        }
    }

    private void OnApplyClick(object sender, RoutedEventArgs eventArgs)
    {
        if (!CommitAll())
        {
            return;
        }

        state.Keep = KeepFretsButton.IsChecked == true ? TuningKeep.Frets : TuningKeep.Sound;
        DialogResult = true;
    }

    /// <summary>Plays the string as one note through the app's sound (SoundDevice).</summary>
    private void Hear(int index)
    {
        if (!Commit(index))
        {
            return;
        }

        byte[]? bytes = state.HearMidi(index);
        if (bytes is null)
        {
            ShowProblem("This string is out of the range that can be played.");
            return;
        }

        player.Play(SoundTimeline.From(bytes), TimeSpan.Zero, []);
    }
}
