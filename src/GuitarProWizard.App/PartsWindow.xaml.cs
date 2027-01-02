using GuitarProWizard.Core.Music;
using System.Windows;
using System.Windows.Controls;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.App;

/// <summary>
/// The Parts window (File menu): the song's parts with New, Rename, Duplicate and Delete, and the tracks of the picked part as ticks. The first line, All tracks,
/// is every track of the song and cannot be changed or deleted. SongParts does the work; a change shows at once and there is nothing to cancel.
/// </summary>
public partial class PartsWindow : Window
{
    private readonly Score score;

    public PartsWindow(Score score)
    {
        this.score = score;
        InitializeComponent();
        ShowParts(null);
        Loaded += (sender, eventArgs) => NameBox.Focus();
        EnterInNameBox.Runs(NameBox, () => OnNewClick(this, new RoutedEventArgs()));
    }

    /// <summary>The picked part; null when All tracks (or nothing) is picked.</summary>
    private SongPart? Picked => PartList.SelectedIndex > 0 ? SongParts.Of(score)[PartList.SelectedIndex - 1] : null;

    private void ShowParts(SongPart? pick)
    {
        var parts = SongParts.Of(score);
        PartList.ItemsSource = new[] { SongParts.AllTracksName }.Concat(parts.Select(part => part.Name)).ToList();
        PartList.SelectedIndex = pick is null ? 0 : parts.ToList().IndexOf(pick) + 1;
    }

    private void OnPartPicked(object sender, SelectionChangedEventArgs eventArgs)
    {
        var part = Picked;
        bool isAPart = part is not null;
        RenameButton.IsEnabled = isAPart;
        DuplicateButton.IsEnabled = isAPart;
        DeleteButton.IsEnabled = isAPart;
        ShowProblem("");
        if (isAPart)
        {
            NameBox.Text = part!.Name;
        }

        TrackList.Children.Clear();
        foreach (var (track, name) in score.Tracks.Zip(ShownTrackNames.Of(score)))
        {
            var box = new CheckBox { Content = NameText.Of(name), IsChecked = part?.Tracks.Contains(track) ?? true, IsEnabled = isAPart };
            System.Windows.Automation.AutomationProperties.SetName(box, name);
            Ticks.WhenTicked(box, () => OnTrackTicked(box, track));
            TrackList.Children.Add(box);
        }
    }

    private void OnTrackTicked(CheckBox box, Track track)
    {
        // The box already shows what the part holds when it is set back below.
        if (Picked is not { } part || box.IsChecked == part.Tracks.Contains(track))
        {
            return;
        }

        string problem = SongParts.SetTrack(part, track, box.IsChecked == true);
        ShowProblem(problem);
        box.IsChecked = part.Tracks.Contains(track);
    }

    private void OnNameChanged(object sender, TextChangedEventArgs eventArgs) => DoneText.Text = "";

    /// <summary>Shows why nothing was done (or nothing, for an empty text); only one of the two lines is ever filled.</summary>
    private void ShowProblem(string problem)
    {
        DoneText.Text = "";
        ProblemText.Text = problem;
    }

    private void ShowDone(string sentence)
    {
        ProblemText.Text = "";
        LiveText.SayAgain(DoneText, sentence);
    }

    private void OnNewClick(object sender, RoutedEventArgs eventArgs)
    {
        string problem = SongParts.Add(score, NameBox.Text, out var added);
        ShowProblem(problem);
        if (problem.Length == 0)
        {
            ShowParts(added);
            ShowDone($"Made the part {added!.Name}.");
        }
    }

    private void OnRenameClick(object sender, RoutedEventArgs eventArgs)
    {
        if (Picked is not { } part)
        {
            return;
        }

        string problem = SongParts.Rename(score, part, NameBox.Text);
        ShowProblem(problem);
        if (problem.Length == 0)
        {
            ShowParts(part);
            ShowDone($"Renamed the part to {part.Name}.");
        }
    }

    private void OnDuplicateClick(object sender, RoutedEventArgs eventArgs)
    {
        if (Picked is not { } part)
        {
            return;
        }

        // The name box holds the picked part's own name, so a copy needs a name typed over it.
        string name = NameBox.Text.Trim().Equals(part.Name, StringComparison.OrdinalIgnoreCase) ? "" : NameBox.Text;
        string problem = SongParts.Duplicate(score, part, name, out var added);
        ShowProblem(problem);
        if (problem.Length == 0)
        {
            ShowParts(added);
            ShowDone($"Made the part {added!.Name}.");
        }
    }

    private void OnDeleteClick(object sender, RoutedEventArgs eventArgs)
    {
        if (Picked is not { } part || !Dialogs.Ask(DeleteQuestions.Part(part.Name), "Delete part", removesFiles: true))
        {
            return;
        }

        string name = part.Name;
        SongParts.Delete(score, part);
        ShowParts(null);
        NameBox.Text = "";
        // Delete is grey now; the list keeps the keyboard in the window.
        PartList.Focus();
        ShowDone($"Deleted the part {name}.");
    }
}
