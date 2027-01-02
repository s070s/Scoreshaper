using System.Globalization;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.App.ViewModels;

/// <summary>
/// One track in the Editor's track choice and the track strip under the music: its name, whether its staves are on screen,
/// whether it is muted or soloed (for this session), its volume and pan sliders, and whether the cursor is in it.
/// </summary>
public sealed partial class TrackChoice(string name, string nameShown, Action<TrackChoice> shownChanged, Action<TrackChoice>? mixerChanged = null, Action<TrackChoice, bool>? levelChanged = null) : ObservableObject
{
    private bool isShowingMixer;

    /// <summary>The track's own name.</summary>
    public string Name { get; private set; } = name;

    /// <summary>The name as the strip shows and says it (<see cref="Core.Music.ShownTrackNames"/>): two tracks with one name can be told apart.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SpokenName), nameof(NameTip))]
    private string shownName = nameShown;

    /// <summary>What a screen reader reads for the name button: the active track says so.</summary>
    public string SpokenName => TrackStripWords.SpokenName(ShownName, IsActive);

    /// <summary>The pan in full words, as a screen reader is told it.</summary>
    public string PanWords => TrackStripWords.Pan(Pan);

    /// <summary>The tooltip of the track's name in the track strip: what a click does, and the track's sound.</summary>
    public string NameTip => $"{ShownName}\nMake this the active track: the cursor goes into it and edits go to it.\nSound: {Sound}";

    /// <summary>The sound of the track as the Sound list names it ("Overdriven guitar", "Drums").</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NameTip))]
    private string sound = "";

    /// <summary>The colour the person gave the track (track menu, Colour): the stripe of its name box in the strip; null = none.</summary>
    [ObservableProperty]
    private Brush? colour;

    [ObservableProperty]
    private bool isShown = true;

    [ObservableProperty]
    private bool isMuted;

    [ObservableProperty]
    private bool isSoloed;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SpokenName))]
    private bool isActive;

    /// <summary>The end of the volume slider: the percent that is Guitar Pro's loudest level for this track.</summary>
    [ObservableProperty]
    private int maximumVolume = TrackMixer.OwnVolumePercent;

    /// <summary>The volume slider: percent of the song's own volume (0 to <see cref="MaximumVolume"/>).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(VolumeText))]
    private int volume = TrackMixer.OwnVolumePercent;

    /// <summary>The pan slider: -100 (Left 100) to 100 (Right 100), 0 is the centre.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PanText), nameof(PanWords))]
    private int pan = TrackMixer.CentrePan;

    /// <summary>The number beside the volume slider.</summary>
    public string VolumeText => Volume.ToString(CultureInfo.InvariantCulture);

    /// <summary>What the pan control says: "C", "L 40" or "R 40".</summary>
    public string PanText => Pan == TrackMixer.CentrePan ? "C" : Pan < TrackMixer.CentrePan ? $"L {-Pan}" : $"R {Pan}";

    /// <summary>A screen reader reads an item of the track list by this text: the track's shown name.</summary>
    public override string ToString() => ShownName;

    /// <summary>A track was renamed or moved (or its undo): the number behind the name of another track with the same name can come or go too.</summary>
    public void Rename(string newName, string newShownName)
    {
        Name = newName;
        ShownName = newShownName;
    }

    partial void OnIsShownChanged(bool value)
    {
        if (!isShowingMixer)
        {
            shownChanged(this);
        }
    }

    /// <summary>Shows the mixer, cursor and shown state of the song (a menu line, an undo, a move or a hidden track the cursor went to changed it) without switching anything back.</summary>
    public void ShowState(bool muted, bool soloed, bool active, bool shown, int maximumPercent, int volumePercent, int panValue)
    {
        isShowingMixer = true;
        // Before the volume: a slider cuts a value above its maximum.
        MaximumVolume = maximumPercent;
        (IsMuted, IsSoloed, IsActive, IsShown, Volume, Pan) = (muted, soloed, active, shown, volumePercent, panValue);
        isShowingMixer = false;
    }

    partial void OnVolumeChanged(int value) => ReportLevel(true);

    partial void OnPanChanged(int value) => ReportLevel(false);

    private void ReportLevel(bool isVolume)
    {
        if (!isShowingMixer)
        {
            levelChanged?.Invoke(this, isVolume);
        }
    }

    partial void OnIsMutedChanged(bool value) => ReportMixer();

    partial void OnIsSoloedChanged(bool value) => ReportMixer();

    private void ReportMixer()
    {
        if (!isShowingMixer)
        {
            mixerChanged?.Invoke(this);
        }
    }
}
