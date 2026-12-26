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

    /// <summary>The sentences of one edit as one message, so a later one does not wipe an earlier one away; empty ones are left out.</summary>
    public static string JoinedMessage(params string[] sentences) => string.Join(" ", sentences.Where(sentence => sentence.Length > 0));

    /// <summary>The Editor's action for an arrow of the roll with no note selected: it moves the cursor, whatever key the person gave that action.</summary>
    public static EditorAction CursorActionFor(EditorAction rollArrow) => rollArrow switch
    {
        EditorAction.RollUp => EditorAction.Up,
        EditorAction.RollDown => EditorAction.Down,
        EditorAction.RollLeft => EditorAction.PreviousBeat,
        EditorAction.RollRight => EditorAction.NextBeat,
        _ => rollArrow,
    };

    /// <summary>The Editor's action for Ctrl+Up (direction above 0) or Ctrl+Down with no note selected: the cursor an octave.</summary>
    public static EditorAction OctaveActionFor(int direction) => direction > 0 ? EditorAction.OctaveUp : EditorAction.OctaveDown;

    /// <summary>The length, dot and tuplet keys: they change every selected note, so the screen reader is told how many.</summary>
    public static bool ChangesLength(EditorAction action) => action is EditorAction.ShorterNote or EditorAction.LongerNote or EditorAction.Dot
        or EditorAction.DoubleDot or EditorAction.Quintuplet or EditorAction.Sextuplet or EditorAction.Septuplet or EditorAction.HalveLengths
        or EditorAction.DoubleLengths;

    public static bool MovesCursor(EditorAction action) => CursorMoves.Contains(action);

    /// <summary>The actions the roll runs on itself, whatever key the given rows have for them (PianoRollView): its zoom and its own notes.</summary>
    public static bool HasOwnControlKey(EditorAction action) =>
        action is EditorAction.ZoomIn or EditorAction.ZoomOut or EditorAction.SelectAll or EditorAction.Copy or EditorAction.Cut or EditorAction.Paste;

    /// <summary>
    /// The roll's own action of a pressed key, or null when the key has none. Shift must be as the row says; only a plus or minus sign takes a Shift the
    /// row does not name (a plus is Shift and the equals key), so Ctrl+Shift+C does not copy.
    /// </summary>
    public static EditorAction? OwnActionOf(IReadOnlyList<EditorKey> rows, string keyName, bool ctrl, bool shift, bool alt)
    {
        var row = EditorKeys.Find(rows, keyName, ctrl, shift, alt: alt);
        if (row is null || !HasOwnControlKey(row.Action))
        {
            return null;
        }

        return row.Shift == shift || IsSign(keyName) ? row.Action : null;
    }

    /// <summary>
    /// The row of the roll's scope for a key pressed without Ctrl, or null. Shift must be as the row says; with Keyboard piano on the octave signs
    /// take Shift too, unless the key list has its own key for exactly this press.
    /// </summary>
    public static EditorKey? RollRowOf(IReadOnlyList<EditorKey> rows, string keyName, bool shift, bool isKeyboardPiano)
    {
        var row = EditorKeys.Find(rows, keyName, ctrl: false, shift, EditorKeyScope.Roll);
        if (row is null || row.Shift == shift)
        {
            return row;
        }

        bool isOctaveSign = IsSign(keyName) && row.Action is EditorAction.RollOctaveDown or EditorAction.RollOctaveUp;
        bool hasEditorKey = EditorKeys.Find(rows, keyName, ctrl: false, shift) is { } editorRow && editorRow.Shift == shift;
        return isKeyboardPiano && isOctaveSign && !hasEditorKey ? row : null;
    }

    private static bool IsSign(string keyName) => EditorKeys.Normalize(keyName) is "+" or "-";

    /// <summary>With the roll alone on screen, the menu lines and buttons of Select all and Zoom act on it, as their keys do there.</summary>
    public static bool MenuActsOnRoll(MusicViewKind view, EditorAction action) =>
        view == MusicViewKind.Roll && action is EditorAction.SelectAll or EditorAction.ZoomIn or EditorAction.ZoomOut;
}
