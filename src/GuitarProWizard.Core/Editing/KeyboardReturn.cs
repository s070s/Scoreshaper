namespace GuitarProWizard.Core.Editing;

/// <summary>Where the keyboard is when the Editor's page or a song has just come on screen.</summary>
public enum KeyboardAt
{
    /// <summary>On nothing, or on a control that is no longer visible.</summary>
    Nothing,
    EditorPage,
    FilesList,

    /// <summary>On the left rail, which the person goes through with the keys.</summary>
    RailByKeys,

    /// <summary>A menu, a pop-up or another window, which keeps it.</summary>
    OnTop,
    Elsewhere,
}

/// <summary>What happens to the keyboard when the Editor shows.</summary>
public enum PageKeyboard
{
    Stays,
    Music,
    OpenSongButton,
}

/// <summary>Where the keyboard goes when a page that covered others closes.</summary>
public enum ReturnKeyboard
{
    Stays,
    Remembered,
    Fallback,
}

/// <summary>Who gets the keyboard when a page or a song is shown, or a page is closed.</summary>
public static class KeyboardReturn
{
    /// <summary>A keyboard that is lost, or left behind outside the Editor, goes to the music; with no song to Open song.</summary>
    public static PageKeyboard AfterShown(KeyboardAt at, bool hasSong)
    {
        if (at is not (KeyboardAt.Nothing or KeyboardAt.Elsewhere))
        {
            return PageKeyboard.Stays;
        }

        return hasSong ? PageKeyboard.Music : PageKeyboard.OpenSongButton;
    }

    /// <summary>
    /// A closed page gives the keyboard back to the control that had it, else to the fallback. When the page closed because another area was
    /// chosen, that area looks after its own keyboard.
    /// </summary>
    public static ReturnKeyboard AfterClosed(bool closedForArea, bool isRememberedShown)
    {
        if (closedForArea)
        {
            return ReturnKeyboard.Stays;
        }

        return isRememberedShown ? ReturnKeyboard.Remembered : ReturnKeyboard.Fallback;
    }
}
