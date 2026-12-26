using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.App.ViewModels;

/// <summary>
/// The bend limit of the roll's track: how far a pitch curve may go up and down (0 to 12 semitones each). Each track name keeps its own in the
/// settings (<see cref="RollBendLimits"/>); the Point tool's drags, the vibrato handle and the Ramp note and Tension curve tools keep inside it.
/// </summary>
public sealed partial class PianoRollViewModel
{
    /// <summary>The semitones the Bend up and Bend down lists offer.</summary>
    public IReadOnlyList<int> BendSemitoneChoices => RollBendLimits.Choices;

    public int BendUp
    {
        get => CurrentBendLimit.UpSemitones;
        set => ChangeBendLimit(CurrentBendLimit with { UpSemitones = value });
    }

    public int BendDown
    {
        get => CurrentBendLimit.DownSemitones;
        set => ChangeBendLimit(CurrentBendLimit with { DownSemitones = value });
    }

    private RollCurveLimit CurrentBendLimit => BendTrackName is { } name ? RollBendLimits.For(editorSettings(), name) : RollCurveLimit.Guitar;

    // The name of the track the roll shows, or null before a song is read.
    private string? BendTrackName =>
        screen is null || ModelTrack < 0 || ModelTrack >= screen.Score.Tracks.Count ? null : screen.Score.Tracks[ModelTrack].Name;

    /// <summary>Shape in piano roll: the roll comes on screen, takes the Point tool and opens on the cursor, which the tool put on the note.</summary>
    EditResult IRollViewHost.ShapeBendInRoll()
    {
        if (editorSettings().RollFoldToScale)
        {
            IsFolded = false;
        }

        ChooseTool(RollTool.Point, true);
        needsCentering = true;
        needsPaint = true;
        host.ShowRollForShaping();
        Update();
        return EditResult.Done([]);
    }

    /// <summary>The curve tools of the Tools menu ask the settings too, by the name of the active track.</summary>
    private void ShareBendLimitsWithTools() => RollBendLimits.OfTrack = name => RollBendLimits.For(editorSettings(), name);

    private void ChangeBendLimit(RollCurveLimit limit)
    {
        if (BendTrackName is not { } name || limit == CurrentBendLimit)
        {
            return;
        }

        RollBendLimits.Remember(editorSettings(), name, limit);
        saveSettings();
        NotifyBendLimitChanged();
    }

    private void NotifyBendLimitChanged()
    {
        OnPropertyChanged(nameof(BendUp));
        OnPropertyChanged(nameof(BendDown));
    }
}
