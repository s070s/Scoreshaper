using System.Collections.ObjectModel;
using System.Windows.Media;
using CommunityToolkit.Mvvm.Input;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.App.ViewModels;

/// <summary>
/// What the roll shows for several tracks and for keyboards: the track list with its eyes beside the roll (FR-S07), the sustain pedal under the notes (FR-S01), the
/// two hands in two colours (FR-S03) and the choice of sounding or written pitch for the rows (FR-S11). The rules are in <see cref="RollTrackList"/>,
/// <see cref="RollSustainPedals"/>, <see cref="RollHands"/> and <see cref="RollWrittenPitch"/>; this part only connects them to the Editor.
/// </summary>
public sealed partial class PianoRollViewModel
{
    private const string WrittenPitchLabel = "Written pitch rows";
    private const string RowsShowWritten = "The rows show written pitch.";
    private const string RowsShowSounding = "The rows show sounding pitch.";
    private const string WrittenAsItSounds = " This track is written as it sounds, so nothing moves.";

    /// <summary>The lines of the track list beside the roll, in song order.</summary>
    public ObservableCollection<RollTrackItem> TrackItems { get; } = [];

    /// <summary>Brings the track list in step with the song: the names, the eyes and the active track. Called whenever the roll is painted.</summary>
    private void RefreshTrackItems()
    {
        var rows = RollTrackList.RowsOf(screen!.Score, screen.ShownTracks, ModelTrack);
        if (TrackItems.Count != rows.Count)
        {
            TrackItems.Clear();
            rows.ForEach(row => TrackItems.Add(new RollTrackItem(row.Index)));
        }

        for (int index = 0; index < rows.Count; index++)
        {
            TrackItems[index].Show(rows[index], SwatchOf(rows[index].Index));
        }
    }

    private SolidColorBrush SwatchOf(int track)
    {
        var colour = RollTrackColours.Of(track, RollTrackColours.ChosenIn(screen!.Score), colours);
        var brush = new SolidColorBrush(Color.FromRgb(colour.Red, colour.Green, colour.Blue));
        brush.Freeze();
        return brush;
    }

    /// <summary>A click on an eye of the track list: the track is shown or hidden (the active track stays shown), the way its check box in the track strip does it.</summary>
    [RelayCommand]
    private void ToggleTrackEye(RollTrackItem? item)
    {
        if (item is not null)
        {
            host.ToggleTrackShownFromRoll(item.Index);
        }
    }

    /// <summary>A click on a track's name in the list: it becomes the active track and the roll shows it.</summary>
    [RelayCommand]
    private void ActivateTrack(RollTrackItem? item)
    {
        if (item is not null && item.Index != ModelTrack)
        {
            keptView = new RollKeptView(ModelTrack, IsDrumTrack, null);
            host.ActivateTrackFromRoll(item.Index);
        }
    }

    /// <summary>The pitch labels of the rows move by this many semitones: the written pitch of a transposing instrument when the roll is set to show it, else 0.</summary>
    private int PitchLabelShift() =>
        editorSettings().RollShowsWrittenPitch ? RollWrittenPitch.ShiftOf(screen!.Score.Tracks[ModelTrack].Staves[StaffIndex]) : 0;

    /// <summary>The stretches with the sustain pedal down, read from the first staff whichever staff is edited; none unless it is a keyboard track.</summary>
    private List<RollPedalSpan> PedalSpans() => RollSustainPedals.SpansOf(screen!.Score, ModelTrack, FirstStaff, Model!.Time);

    EditResult IRollViewHost.ToggleWrittenPitchRows()
    {
        var settings = editorSettings();
        settings.RollShowsWrittenPitch = !settings.RollShowsWrittenPitch;
        saveSettings();
        string sentence = settings.RollShowsWrittenPitch ? RowsShowWritten : RowsShowSounding;
        if (Model is null || !isShown || screen is null)
        {
            // A saved view setting: it is kept for the roll, not refused.
            return EditResult.Done([]) with { Message = sentence + KeySentences.AppliesInRoll };
        }

        needsPaint = true;
        Update();
        bool isNoChange = settings.RollShowsWrittenPitch && PitchLabelShift() == 0;
        return EditResult.Done([]) with { Message = isNoChange ? sentence + WrittenAsItSounds : sentence };
    }

    /// <summary>The roll's own menu line for the written pitch of the rows, with a check mark while it is on.</summary>
    private void AddWrittenPitchLine(List<RollMenuLine> lines) =>
        lines.Add(new RollMenuLine(WrittenPitchLabel, IsChecked: editorSettings().RollShowsWrittenPitch, Run: () => RunKeyTool(((IRollViewHost)this).ToggleWrittenPitchRows), IsEnabled: !IsDrumTrack));
}
