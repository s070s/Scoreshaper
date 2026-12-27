namespace GuitarProWizard.Core.Playback;

/// <summary>Where a sound of the practice file starts, with or without a loop.</summary>
public static class PracticeLoopStart
{
    /// <summary>
    /// The line's place, so a Play after Pause or after a new speed goes on there. With a loop only a line inside it counts (from its start up
    /// to, not at, its end); else, and after a new mark or a change of Loop, the sound starts at the loop's start.
    /// </summary>
    /// <param name="line">The place of the line in the practice file.</param>
    public static TimeSpan Of(PracticeLoop? loop, TimeSpan line, bool fromLoopStart)
    {
        if (loop is null)
        {
            return line;
        }

        bool isInside = line >= loop.Start && line < loop.End;
        return isInside && !fromLoopStart ? line : loop.Start;
    }
}
