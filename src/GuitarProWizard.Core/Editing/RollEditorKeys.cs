using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Editing;

/// <summary>What the piano roll shares with the Editor: the Editor's keys it passes on, and the menu lines that act on it.</summary>
public static class RollEditorKeys
{
    /// <summary>The keys that move the cursor in the song; the roll scrolls after them.</summary>
    private static readonly HashSet<EditorAction> CursorMoves =
    [
        EditorAction.BarStart, EditorAction.BarEnd, EditorAction.SongStart, EditorAction.SongEnd, EditorAction.PreviousBar, EditorAction.NextBar,
        EditorAction.PreviousSection, EditorAction.NextSection,
    ];

    /// <summary>
    /// The Editor's keys that also work while the roll has the keyboard: undo and redo (FR-E17), the length, dot and tuplet keys, which change
    /// the selected notes (BR-GE36), the play keys (FR-M01, M29), the moves in the song, the voice, the selection mode, clear bar and rename.
    /// </summary>
    private static readonly HashSet<EditorAction> PassedOn =
    [
        .. CursorMoves,
        EditorAction.Undo, EditorAction.Redo, EditorAction.PlayPause, EditorAction.StopPlay, EditorAction.PlaySelection,
        EditorAction.ShorterNote, EditorAction.LongerNote, EditorAction.Dot, EditorAction.DoubleDot, EditorAction.Quintuplet, EditorAction.Sextuplet,
        EditorAction.Septuplet, EditorAction.HalveLengths, EditorAction.DoubleLengths,
        EditorAction.GoToBar, EditorAction.ActiveVoice, EditorAction.SelectionMode, EditorAction.ClearBar, EditorAction.RenameSong,
    ];

    public static bool PassesOn(EditorAction action) => PassedOn.Contains(action);

    public static bool MovesCursor(EditorAction action) => CursorMoves.Contains(action);

    /// <summary>The actions the roll runs on its own notes with Ctrl (PianoRollView).</summary>
    public static bool HasOwnControlKey(EditorAction action) => action is EditorAction.SelectAll or EditorAction.Copy or EditorAction.Cut or EditorAction.Paste;

    /// <summary>With the roll alone on screen, the menu lines and buttons of Select all and Zoom act on it, as their keys do there.</summary>
    public static bool MenuActsOnRoll(MusicViewKind view, EditorAction action) =>
        view == MusicViewKind.Roll && action is EditorAction.SelectAll or EditorAction.ZoomIn or EditorAction.ZoomOut;
}
