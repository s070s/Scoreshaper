namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>What the cursor and the screen reader do after a key edit of the roll, so moved notes can be followed without sight.</summary>
public static class RollKeyFollow
{
    /// <summary>
    /// The cursor goes to the first moved note, except while the song plays (playing starts again at the cursor, so the music would jump). Returns
    /// the sentence to say for more than one note; "" for one, where the cursor's own sentence names it. Call it before the edit is finished.
    /// </summary>
    public static string Follow(EditorScreen screen, IReadOnlyList<SelectedItem> placed, bool isPlaying)
    {
        if (placed.Count == 0)
        {
            return "";
        }

        if (!isPlaying)
        {
            screen.RollSync?.PlaceCursorOn(placed[0]);
        }

        return placed.Count > 1 ? SpokenAnswers.OfNotes(screen, placed, "moved to") : "";
    }
}
