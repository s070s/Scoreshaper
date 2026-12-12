using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App.ViewModels;

/// <summary>What the music area shows (the score, the piano roll, or both) and the piano roll that the Editor owns.</summary>
public sealed partial class EditorViewModel
{
    private const double SmallestRollShare = 0.2;
    private const double LargestRollShare = 0.8;

    /// <summary>The piano roll: its model and picture follow the open song and its active track.</summary>
    public PianoRollViewModel PianoRoll { get; }

    /// <summary>Score only, piano roll only, or the roll under the score; saved in the settings.</summary>
    public MusicViewKind MusicView
    {
        get => editorSettings().MusicView;
        set
        {
            var settings = editorSettings();
            if (settings.MusicView == value)
            {
                return;
            }

            settings.MusicView = value;
            saveSettings();
            OnPropertyChanged(nameof(MusicView));
            OnPropertyChanged(nameof(IsRollShown));
            PianoRoll.Show(ShowsRoll);
        }
    }

    /// <summary>The toolbar's piano roll button: on while the roll is on screen, alone or under the score.</summary>
    public bool IsRollShown
    {
        get => MusicView != MusicViewKind.Score;
        set => MusicView = value ? MusicViewKind.Roll : MusicViewKind.Score;
    }

    public bool ShowsRoll => MusicView != MusicViewKind.Score;

    /// <summary>The share of the music area's height that the roll has in the split view, kept between a fifth and four fifths so neither part is lost.</summary>
    public double RollSplitShare
    {
        get => Math.Clamp(editorSettings().RollSplitShare, SmallestRollShare, LargestRollShare);
        set
        {
            editorSettings().RollSplitShare = Math.Clamp(value, SmallestRollShare, LargestRollShare);
            saveSettings();
            OnPropertyChanged(nameof(RollSplitShare));
        }
    }

    /// <summary>F3: the score and the roll take turns; from the split view the score comes back.</summary>
    private void SwitchPianoRoll() => MusicView = MusicView == MusicViewKind.Score ? MusicViewKind.Roll : MusicViewKind.Score;

    /// <summary>The Split view line: the roll goes under the score, or away again.</summary>
    private void ToggleSplitPianoRoll() => MusicView = MusicView == MusicViewKind.Split ? MusicViewKind.Score : MusicViewKind.Split;
}
