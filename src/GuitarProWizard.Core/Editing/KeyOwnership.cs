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

/// <summary>Who owns a pressed key: the control the keyboard is on, or the music. One rule for the piano roll and for the window's own keys.</summary>
public static class KeyOwnership
{
    /// <summary>A text box, a drop-down list, a pop-up and a menu use letters, arrows, Space, Delete and Esc themselves.</summary>
    public static bool TakesKeysItself(KeyboardPlace place) => place != KeyboardPlace.Other;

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
