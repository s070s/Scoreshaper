using GuitarProWizard.Core.Help;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// The mouse gestures of the piano roll, as lines of the Shortcuts window (the one list of keys; the keys of the roll's scope come from
/// <see cref="EditorKeys"/>). The caption of a line is the gesture, what it does is in the words.
/// </summary>
public static class RollHelp
{
    /// <summary>The heading of the roll's mouse lines in the Shortcuts window and the guide.</summary>
    public const string MouseGroup = "Piano roll: mouse";

    /// <summary>
    /// The keys the roll runs on itself (PianoRollView) and so have no row of the roll's scope: the Editor's keys for Select all, Copy, Cut, Paste and Zoom
    /// as they are now, and the fixed Ctrl+Up and Ctrl+Down. They sit with the roll's other keys in the Shortcuts window.
    /// </summary>
    public static IReadOnlyList<ShortcutRow> CtrlKeyRows => CtrlKeyRowsOf(EditorKeys.All);

    /// <summary><see cref="CtrlKeyRows"/> with the key words of these rows of the key list.</summary>
    public static IReadOnlyList<ShortcutRow> CtrlKeyRowsOf(IReadOnlyList<EditorKey> rows)
    {
        string KeyOf(EditorAction action) => EditorKeys.ShortcutOf(rows.First(row => row.Action == action));
        return
        [
            new(EditorKeys.RollGroup, "Select all the notes of the voice you edit", KeyOf(EditorAction.SelectAll)),
            new(EditorKeys.RollGroup, "Copy the selected notes", KeyOf(EditorAction.Copy)),
            new(EditorKeys.RollGroup, "Cut the selected notes", KeyOf(EditorAction.Cut)),
            new(EditorKeys.RollGroup, "Paste the copied notes at the cursor", KeyOf(EditorAction.Paste)),
            new(EditorKeys.RollGroup, "Move the selected notes up an octave", "Ctrl+Up"),
            new(EditorKeys.RollGroup, "Move the selected notes down an octave", "Ctrl+Down"),
            new(EditorKeys.RollGroup, "Zoom in time", KeyOf(EditorAction.ZoomIn)),
            new(EditorKeys.RollGroup, "Zoom out in time", KeyOf(EditorAction.ZoomOut)),
        ];
    }

    /// <summary>The gestures of the mouse in the roll, in the order the guide tells them.</summary>
    public static readonly IReadOnlyList<ShortcutRow> MouseRows =
    [
        new(MouseGroup, "Pencil: put a note there, as long as the grid step", "Click an empty place"),
        new(MouseGroup, "Move it up, down, earlier or later", "Drag a note"),
        new(MouseGroup, "Change its length", "Drag the start or end of a note"),
        new(MouseGroup, "Put it at the exact spot of the mouse, off the grid", "Alt + drag a note"),
        new(MouseGroup, "Move a copy and leave the first note where it was", "Shift + drag a note"),
        new(MouseGroup, "Select the notes in it (Select tool, or Ctrl + drag with any tool but Cut; Ctrl + drag draws the same box in the score)", "Drag a box"),
        new(MouseGroup, "Stretch the selected notes inside the box (from 2 notes on, not on drums)", "Drag a handle of the selection box"),
        new(MouseGroup, "Repeat the selected notes to the right: a click makes one copy, a drag to the right makes more (not on drums)", "Drag the repeat button"),
        new(MouseGroup, "Add the note to the selection, or take it away", "Ctrl + click a note"),
        new(MouseGroup, "Erase the notes dragged over, with any tool", "Right-drag"),
        new(MouseGroup, "Move the view", "Middle-drag"),
        new(MouseGroup, "Add a note", "Double-click an empty place"),
        new(MouseGroup, "Select every note of that pitch in the bar", "Double-click a note"),
        new(MouseGroup, "Put the notes back as they were", "Esc, or a right-click, while dragging"),
        new(MouseGroup, "Make its track the active track, or change to its staff (Select tool)", "Click a faint note"),
        new(MouseGroup, "Hear its note, whatever Hear notes while entering them says", "Click a key of the keyboard"),
        new(MouseGroup, "Select every note of that pitch", "Double-click a key of the keyboard"),
        new(MouseGroup, "Select every note of that pitch and hear it", "Ctrl + click a key of the keyboard"),
        new(MouseGroup, "Put the cursor there", "Click the ruler"),
        new(MouseGroup, "Select the notes that start in that bar", "Double-click the ruler"),
        new(MouseGroup, "Make a time selection", "Drag along the ruler"),
        new(MouseGroup, "Loop, time signature, key and bar menu for the bar under the mouse", "Right-click the ruler"),
        new(MouseGroup, "Hear the notes the mouse passes over", "Alt + right-drag"),
        new(MouseGroup, "Add the notes of the file where you drop it", "Drop a .mid file"),
        new(MouseGroup, "Zoom in time", "Ctrl + mouse wheel"),
        new(MouseGroup, "Zoom in time", "Mouse wheel over the ruler"),
        new(MouseGroup, "Zoom the rows", "Alt + mouse wheel"),
        new(MouseGroup, "Scroll sideways", "Shift + mouse wheel"),
        new(MouseGroup, "Stamp tool: change the chord type, with Shift its inversion, with Ctrl its family (nothing is written)", "Mouse wheel with the Stamp"),
    ];
}
