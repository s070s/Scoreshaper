namespace GuitarProWizard.Core.Playback;

/// <summary>What happens to the sound when the person moves to another area of the window (QA-X18-007).</summary>
public static class AreaSound
{
    /// <summary>
    /// True when the results' sound must stop: it has its controls on the Start page only, so it ends when any other area, or All settings, covers that page while it plays.
    /// The Editor's own song pauses by itself when its page is hidden (EditorView), so it is not decided here.
    /// </summary>
    public static bool StopsResultsSound(bool isStartAreaShown, bool resultsSoundPlays) => !isStartAreaShown && resultsSoundPlays;
}
