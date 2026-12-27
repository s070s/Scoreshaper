using AlphaTab.Model;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.App.ViewModels;

/// <summary>
/// The percussion pane under the music: a toggle button for each drum of the cursor's drum track, on while the beat under the cursor has a hit of that drum;
/// a click puts the hit there or takes it off (PaneEntry.ToggleDrum). The rules are in Core (DrumKit, PaneEntry); this class lists the drums and passes clicks on.
/// </summary>
/// <param name="runEdit">Runs an edit of the open song and shows it (a click on a drum).</param>
/// <param name="step">The Previous beat and Next beat buttons: the cursor goes this many beats on.</param>
/// <param name="addInRoll">Offers a click on a drum (its sound) to the piano roll first; true when the roll added the hit, false when the pane does it.</param>
/// <param name="hearPad">Plays the drum of a click that the pane handles (the roll plays its own hits).</param>
public sealed partial class PercussionPaneViewModel(Action<Func<EditorScreen, EditResult>> runEdit, Action<int> step, Func<int, bool> addInRoll, Action<int> hearPad) : ObservableObject
{
    private IReadOnlyList<DrumPiece> shownDrums = [];
    private IReadOnlyList<int> hits = [];

    /// <summary>The drums of the cursor's track; none when the cursor is not in a drum track.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNoDrums))]
    private IReadOnlyList<ToolbarChoice> pieces = [];

    public bool HasNoDrums => Pieces.Count == 0;

    /// <summary>Shows the song under the cursor: the drums of its track and which of them the beat hits. A null screen (no song) empties the pane.</summary>
    public void Refresh(EditorScreen? screen)
    {
        var staff = screen?.Score.Tracks[screen.Cursor.Track].Staves[0];
        // Compared by their words and numbers: an edit can change which snare or kick the track uses.
        var drums = staff is null ? [] : DrumKit.PiecesOf(staff);
        if (!drums.SequenceEqual(shownDrums))
        {
            shownDrums = drums;
            Pieces = [.. drums.Select(Choice)];
        }

        hits = screen is null ? [] : PaneNotes.PitchesAtCursor(screen);
        foreach (var choice in Pieces)
        {
            choice.Refresh();
        }
    }

    [RelayCommand]
    private void PreviousStep() => step(-1);

    [RelayCommand]
    private void NextStep() => step(1);

    private ToolbarChoice Choice(DrumPiece piece) => new(
        piece.Name,
        piece.Name,
        $"Put {Counts.DrumWithArticle(piece.Name, DrumKit.NameOf(piece.Sound))} hit at the cursor, or take it away (MIDI {piece.Sound})",
        () => hits.Contains(piece.Sound),
        () => AddOrToggle(piece.Sound))
    {
        KeyHint = PaneEntry.DrumKeyHint(piece.Sound),
    };

    private void AddOrToggle(int sound)
    {
        if (!addInRoll(sound))
        {
            hearPad(sound);
            runEdit(screen => PaneEntry.ToggleDrum(screen, sound));
        }
    }
}
