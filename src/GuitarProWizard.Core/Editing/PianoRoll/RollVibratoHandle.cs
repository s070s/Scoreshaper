namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// The amber line above a selected note that a drag pulls up to add vibrato (FR-G01): its place, what the mouse hits and how far a pull is deep. The line is as
/// wide as the drawn note and a few pixels above its row, so it never covers the note; it is drawn only on a staff with pitches (a drum hit has no vibrato).
/// </summary>
public static class RollVibratoHandle
{
    /// <summary>How far above the top of the note's row the line is, in pixels.</summary>
    public const double Gap = 5;

    /// <summary>How near the mouse must be to the line, in pixels, to take it.</summary>
    public const double Reach = 3;

    /// <summary>A pull of one row of the roll gives this many cents of depth (a row is a semitone, so a pull of two rows is a semitone of swing).</summary>
    public const int CentsPerRowPulled = 50;

    /// <summary>The depth goes in steps of an eighth of a tone, so a small shake of the hand does not make a new depth.</summary>
    public const int DepthStepCents = 25;

    private const int CentsPerSemitone = 100;

    /// <summary>The y of the line above the note.</summary>
    public static double LineY(RollViewport view, RollNote note) => view.YOf(note.Pitch) - Gap;

    /// <summary>The selected notes that have the line: those of the edited voice that show (no grace note, and none whose row is folded away).</summary>
    public static IEnumerable<RollNote> NotesWithALine(RollModel model, RollViewport view, IEnumerable<SelectedItem> selection) =>
        selection.Select(model.Find).OfType<RollNote>().Where(note => !note.IsFaint && !note.IsGrace && view.ValueOf(note.Pitch) >= 0);

    /// <summary>The first selected note (of the edited voice) whose line is under the point, or null.</summary>
    public static RollNote? At(RollModel model, RollViewport view, IReadOnlySet<SelectedItem> selection, double x, double y)
    {
        if (view.DrumRows is not null)
        {
            return null;
        }

        foreach (var note in NotesWithALine(model, view, selection))
        {
            double left = RollHitTest.DrawnLeft(view, note);
            bool isOnLine = x >= left && x < left + RollHitTest.DrawnWidth(view, note) && Math.Abs(y - LineY(view, note)) <= Reach;
            if (isOnLine)
            {
                return note;
            }
        }

        return null;
    }

    /// <summary>The depth in cents of a pull of <paramref name="pixelsUp"/> pixels: in steps of <see cref="DepthStepCents"/>, at least one step once pulled, at most what the bend limit lets a swing go both ways (FR-F12).</summary>
    public static int DepthOf(double pixelsUp, RollViewport view, RollCurveLimit limit)
    {
        if (pixelsUp <= 0)
        {
            return 0;
        }

        double cents = pixelsUp / view.RowHeight * CentsPerRowPulled;
        int steps = (int)Math.Round(cents / DepthStepCents, MidpointRounding.AwayFromZero);
        int mostCents = Math.Min(limit.UpSemitones, limit.DownSemitones) * CentsPerSemitone;
        return Math.Clamp(steps * DepthStepCents, DepthStepCents, Math.Max(DepthStepCents, mostCents));
    }
}
