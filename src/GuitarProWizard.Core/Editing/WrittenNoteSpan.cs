using AlphaTab.Model;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Where a note is written, in ticks from the start of the song, for the tools that ask which notes sound together. The start does not move for a
/// grace note or a tuplet (see <see cref="TupletTime.WrittenSpan"/>), and a held note ends where the last note of its tie chain ends.
/// </summary>
internal static class WrittenNoteSpan
{
    // Places are rounded to whole ticks, so notes that share no more than this only follow each other.
    private const int TouchTicks = 1;

    public static (int Start, int End) Of(Note note)
    {
        var last = note;
        while (last.TieDestination is { } next)
        {
            last = next;
        }

        return (StartOf(note.Beat), BarStart(last.Beat) + TupletTime.WrittenSpan(last.Beat).End);
    }

    public static int StartOf(Beat beat) => BarStart(beat) + TupletTime.WrittenSpan(beat).Start;

    public static bool SoundTogether((int Start, int End) first, (int Start, int End) second) =>
        Math.Min(first.End, second.End) - Math.Max(first.Start, second.Start) > TouchTicks;

    /// <summary>A lane of voices is free for a note that starts here when the sound in it has ended.</summary>
    public static bool HasEnded(int end, int start) => end - start <= TouchTicks;

    private static int BarStart(Beat beat) => (int)Math.Round((double)beat.Voice.Bar.MasterBar.Start);
}
