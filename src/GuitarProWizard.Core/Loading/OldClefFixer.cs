using AlphaTab.Model;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// alphaTab picks the clef of a .gp3, .gp4 or .gp5 track from its lowest string alone, so a low tuned guitar opens in the bass clef and its lead
/// lines hang far above the staff. Such a guitar gets the treble clef when its notes need fewer extra lines there.
/// </summary>
internal static class OldClefFixer
{
    // The bottom line of each staff, counted in note names from C0: G2 and E4. The top line is eight steps higher.
    private const int StepsPerOctave = 7;
    private const int BassBottomLine = (3 * StepsPerOctave) + 4;
    private const int TrebleBottomLine = (5 * StepsPerOctave) + 2;
    private const int StaffSteps = 8;

    // The step of each of the twelve tones, sharps written on the note below.
    private static readonly int[] StepOfTone = [0, 0, 1, 1, 2, 3, 3, 4, 4, 5, 5, 6];

    public static void Fix(Score score, byte[] fileBytes)
    {
        if (FileSignatures.OldGuitarProVersion(fileBytes) is < 3 or > 5)
        {
            return;
        }

        var staves = score.Tracks.Where(track => InstrumentFamilies.Of(track) != InstrumentFamily.Bass).SelectMany(track => track.Staves)
            .Where(staff => staff.IsStringed && !staff.IsPercussion && staff.Bars.All(bar => bar.Clef == Clef.F4));
        foreach (var staff in staves.Where(ReadsBetterInTreble))
        {
            foreach (var bar in staff.Bars)
            {
                bar.Clef = Clef.G2;
            }
        }
    }

    private static bool ReadsBetterInTreble(Staff staff)
    {
        // The height alphaTab draws a note at, which knows the written octave and the 8va marks.
        var steps = staff.Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes)
            .Where(note => !note.IsDead)
            .Select(note => StepOf((int)note.DisplayValueWithoutBend))
            .ToList();
        return steps.Count == 0 || steps.Sum(step => ExtraLines(step, TrebleBottomLine)) < steps.Sum(step => ExtraLines(step, BassBottomLine));
    }

    private static int StepOf(int pitch) => (pitch / 12 * StepsPerOctave) + StepOfTone[pitch % 12];

    private static int ExtraLines(int step, int bottomLine)
    {
        int below = Math.Max(0, bottomLine - step);
        int above = Math.Max(0, step - (bottomLine + StaffSteps));
        // A line stands at every second step.
        return (below / 2) + (above / 2);
    }
}
