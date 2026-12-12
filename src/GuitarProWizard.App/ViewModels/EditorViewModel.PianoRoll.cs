using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Playback;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App.ViewModels;

/// <summary>What the music area shows (the score, the piano roll, or both) and the piano roll that the Editor owns; the Editor is also the roll's host (what it edits, selects, hears and shows).</summary>
public sealed partial class EditorViewModel : IPianoRollHost
{
    private const double SmallestRollShare = 0.2;
    private const double LargestRollShare = 0.8;
    private const int QuarterNoteTicks = 960;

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

    public int PencilTicks => screen is null ? QuarterNoteTicks : RollChoices.PencilTicks(screen.Entry.Length);

    /// <summary>An edit of the roll runs like any other edit of the Editor; the notes it placed are selected afterwards (the same notes, in their new place).</summary>
    public void ApplyRollEdit(RollChangeCommand command)
    {
        if (screen is null)
        {
            return;
        }

        var result = screen.Apply(command);
        Message = result.Success ? "" : result.Message;
        if (!result.Success)
        {
            return;
        }

        screen.Selection.Clear();
        ChangeSelection(command.Placed, SelectionMode.Add);
        Finished(result);
    }

    public void ShowMessage(string message) => Message = message;

    public void SelectFromRoll(IReadOnlyList<SelectedItem> items, SelectionMode mode)
    {
        if (screen is null)
        {
            return;
        }

        if (mode == SelectionMode.New)
        {
            screen.Selection.Clear();
        }

        ChangeSelection(items, mode);
        UpdateOverlay();
    }

    public void ClearSelectionFromRoll()
    {
        screen?.Selection.Clear();
        UpdateOverlay();
    }

    private void ChangeSelection(IReadOnlyList<SelectedItem> items, SelectionMode mode)
    {
        if (screen is null || items.Count == 0)
        {
            return;
        }

        var combine = mode == SelectionMode.Subtract ? SelectionCombine.Subtract : SelectionCombine.Add;
        screen.Selection.Combine(screen.Score, items, combine);
    }

    public void HearPitch(int track, int pitch)
    {
        bool isHeard = transport is { HearsEntries: true, IsPlaying: false };
        if (screen is null || !isHeard || track < 0 || track >= screen.Score.Tracks.Count)
        {
            return;
        }

        byte[]? bytes = EditorPlayback.PreviewPitchMidi(screen.Score.Tracks[track], pitch);
        if (bytes is not null)
        {
            entryPlayer.Play(SoundTimeline.From(bytes), TimeSpan.Zero, []);
        }
    }

    /// <summary>The note menu is the Editor's own lines for a note (Delete, Copy, Cut, Paste, Select all and the Tools submenu); the empty menu is Paste and Select all.</summary>
    public IReadOnlyList<MenuEntry> RollMenuEntries(bool onNote)
    {
        if (menu is null)
        {
            return [];
        }

        EditorAction[] actions = onNote
            ? [EditorAction.Delete, EditorAction.Copy, EditorAction.Cut, EditorAction.Paste, EditorAction.SelectAll]
            : [EditorAction.Paste, EditorAction.SelectAll];
        var entries = actions.Select(menu.EntryFor).OfType<MenuEntry>().ToList();
        if (!onNote)
        {
            return entries;
        }

        var tools = menu.Items(MenuTarget.Note).FirstOrDefault(entry => entry.Label == EditorMenuBar.ToolsMenuTitle);
        if (tools is not null)
        {
            entries.Add(tools);
        }

        return entries;
    }

    /// <summary>F3: the score and the roll take turns; from the split view the score comes back.</summary>
    private void SwitchPianoRoll() => MusicView = MusicView == MusicViewKind.Score ? MusicViewKind.Roll : MusicViewKind.Score;

    /// <summary>The Split view line: the roll goes under the score, or away again.</summary>
    private void ToggleSplitPianoRoll() => MusicView = MusicView == MusicViewKind.Split ? MusicViewKind.Score : MusicViewKind.Split;
}
