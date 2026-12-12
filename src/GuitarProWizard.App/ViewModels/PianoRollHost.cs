using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.App.ViewModels;

/// <summary>What the piano roll needs from the Editor that owns it: the current note length, editing, selecting, hearing, menus and keys. EditorViewModel is the host.</summary>
public interface IPianoRollHost
{
    /// <summary>The length of a note the Pencil adds by a click: the Editor's current note length, in ticks.</summary>
    int PencilTicks { get; }

    /// <summary>Applies an edit of the roll the way the Editor applies its own (undo, redraw, saved mark, backups) and selects the notes it placed. A refusal is shown in the Editor's message line.</summary>
    void ApplyRollEdit(RollChangeCommand command);

    /// <summary>Changes the Editor's selection, which the score shares.</summary>
    void SelectFromRoll(IReadOnlyList<SelectedItem> items, SelectionMode mode);

    void ClearSelectionFromRoll();

    /// <summary>Plays one pitch on the entry player with the sound of the track; only when "Hear entered notes" is on and nothing plays.</summary>
    void HearPitch(int track, int pitch);

    /// <summary>The Editor's lines for a menu of the roll: the lines of a note (Delete, Copy, Cut, Paste, Select all, Tools) or of empty space (Paste, Select all).</summary>
    IReadOnlyList<MenuEntry> RollMenuEntries(bool onNote);

    /// <summary>A line of the Editor's own menu was chosen.</summary>
    void RunMenu(MenuEntry entry);

    /// <summary>Shows a sentence in the Editor's message line (a key of the roll that could not do its job).</summary>
    void ShowMessage(string message);

    /// <summary>The Editor's own copied music (what Ctrl+V pastes in the score). A copy in the roll fills it too, so the score can paste it (FR-E12); null when nothing was copied.</summary>
    ClipboardContent? EditorClipboard { get; set; }

    /// <summary>Runs a registered tool (a key of the roll's scope, such as J for Join notes) the way its menu line does: its dialog, its undo step, its message.</summary>
    void RunTool(EditorAction action);

    /// <summary>A key of the Editor pressed while the roll has the keyboard (Space plays during a drag). False when it is not one of the Editor's keys.</summary>
    bool PressKey(string keyName, bool ctrl, bool shift);
}

/// <summary>
/// One line of a menu of the roll: either a line of the Editor's own menu (<paramref name="Editor"/>, run by the Editor), or the roll's own line
/// (<paramref name="Run"/>), or a submenu (<paramref name="Children"/>). <paramref name="IsChecked"/> shows a check mark.
/// </summary>
public sealed record RollMenuLine(string Label, string Shortcut = "", bool IsChecked = false, Action? Run = null, MenuEntry? Editor = null, IReadOnlyList<RollMenuLine>? Children = null)
{
    public static RollMenuLine From(MenuEntry entry) =>
        new(entry.Label, entry.Shortcut, Editor: entry.Children is null ? entry : null, Children: entry.Children?.Select(From).ToList());
}

/// <summary>A faint note (or an erase mark) of a drag, or the selection box: a rectangle in the roll's DIPs.</summary>
public sealed record RollOverlayRect(System.Windows.Rect Area, bool IsErase);
