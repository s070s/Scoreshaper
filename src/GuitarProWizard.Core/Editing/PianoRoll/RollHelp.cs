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

    /// <summary>The gestures of the mouse in the roll, in the order the guide tells them.</summary>
    public static readonly IReadOnlyList<ShortcutRow> MouseRows =
    [
        new(MouseGroup, "Pencil: put a note there, as long as the grid step", "Click an empty place"),
        new(MouseGroup, "Move it up, down, earlier or later", "Drag a note"),
        new(MouseGroup, "Change its length", "Drag the start or end of a note"),
        new(MouseGroup, "Move a copy and leave the first note where it was", "Shift + drag a note"),
        new(MouseGroup, "Select the notes in it (Select tool, or Ctrl + drag with any tool)", "Drag a box"),
        new(MouseGroup, "Add the note to the selection, or take it away", "Ctrl + click a note"),
        new(MouseGroup, "Erase the notes dragged over, with any tool", "Right-drag"),
        new(MouseGroup, "Move the view", "Middle-drag"),
        new(MouseGroup, "Add a note", "Double-click an empty place"),
        new(MouseGroup, "Select every note of that pitch in the bar", "Double-click a note"),
        new(MouseGroup, "Put the notes back as they were", "Esc, or a right-click, while dragging"),
        new(MouseGroup, "Make its track the active track", "Click a faint note"),
        new(MouseGroup, "Hear its note", "Click a key of the keyboard"),
        new(MouseGroup, "Put the cursor there", "Click the ruler"),
        new(MouseGroup, "Make a time selection", "Drag along the ruler"),
        new(MouseGroup, "Loop, time signature, key and bar menu for the bar under the mouse", "Right-click the ruler"),
        new(MouseGroup, "Zoom in time", "Ctrl + mouse wheel"),
        new(MouseGroup, "Zoom the rows", "Alt + mouse wheel"),
        new(MouseGroup, "Scroll sideways", "Shift + mouse wheel"),
    ];
}
