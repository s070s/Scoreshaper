using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Editing;

/// <summary>Where the keyboard is, as far as keys are concerned: in a box, a drop-down list, a pop-up or a menu that uses them itself, or anywhere else.</summary>
public enum KeyboardPlace
{
    Other,
    TextBox,
    List,
    Popup,
    Menu,
}

/// <summary>Where Tab and Shift+Tab take the keyboard from the piano roll.</summary>
public enum RollTabTarget
{
    Usual,
    Score,
    RollLists,
}

/// <summary>What the keyboard is on beside the music, where the play keys, Undo and Redo may still be meant for the song.</summary>
public enum BesidePlace
{
    Elsewhere,
    Slider,
    OverviewStrip,
    Button,
}

/// <summary>Who owns a pressed key: the control the keyboard is on, or the music. One rule for the piano roll and for the window's own keys.</summary>
public static class KeyOwnership
{
    /// <summary>A text box, a drop-down list, a pop-up and a menu use letters, arrows, Space, Delete and Esc themselves.</summary>
    public static bool TakesKeysItself(KeyboardPlace place) => place != KeyboardPlace.Other;

    /// <summary>
    /// Whether the window runs the key although the keyboard is not on the music: on a slider and on the overview strip Space, Shift+Space, Undo and
    /// Redo, unless the key is one a slider moves with; on a button Undo and Redo only, as Space presses it. While the thumb of a volume or pan slider
    /// is dragged the drag is no step yet, so Undo and Redo do nothing.
    /// </summary>
    public static bool RunsBesideTheMusic(BesidePlace place, EditorAction action, string keyName, bool isDraggingLevel)
    {
        bool isUndo = action is EditorAction.Undo or EditorAction.Redo;
        bool isPlay = action is EditorAction.PlayPause or EditorAction.StopPlay;
        if (place == BesidePlace.Elsewhere || !(isUndo || isPlay) || (isUndo && isDraggingLevel))
        {
            return false;
        }

        if (place == BesidePlace.Button)
        {
            return isUndo;
        }

        return EditorKeys.Normalize(keyName) is not ("Left" or "Right" or "Up" or "Down" or "PageUp" or "PageDown" or "Home" or "End");
    }

    /// <summary>
    /// In the split view Tab on the notes goes to the score, and Shift+Tab to the lists above the notes, which come after the notes in the
    /// Tab order and so are not reached by it. Everywhere else Tab walks on as usual.
    /// </summary>
    public static RollTabTarget TabInRoll(MusicViewKind view, bool isOnRollItself, bool shift)
    {
        if (view != MusicViewKind.Split || !isOnRollItself)
        {
            return RollTabTarget.Usual;
        }

        return shift ? RollTabTarget.RollLists : RollTabTarget.Score;
    }
}
