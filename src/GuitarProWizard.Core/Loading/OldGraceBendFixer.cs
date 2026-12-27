using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// A grace note that is bent into its main note: the file names that transition, and alphaTab 1.8.4 leaves it out. The grace note gets the
/// bend newer files store for it, from its own pitch to the main note's.
/// </summary>
internal static class OldGraceBendFixer
{
    private const int BendTransition = 2;
    private const int QuartersPerHalfStep = 2;
    // Further up than two tones (octaves in some songs) nobody bends.
    private const int MostHalfSteps = 4;

    public static void Fix(OldFileSong song)
    {
        foreach (var main in song.Beats.SelectMany(beat => beat.Notes))
        {
            if (main.Grace is { Transition: BendTransition } grace)
            {
                Bend(grace.Note, main.Note);
            }
        }
    }

    private static void Bend(Note grace, Note main)
    {
        var staff = grace.Beat.Voice.Bar.Staff;
        // A track marked only by its channel is made a drum track later.
        bool isDrums = staff.IsPercussion || DrumKitFixer.IsUnmarkedDrumTrack(staff.Track);
        int halfSteps = (int)main.Fret - (int)grace.Fret;
        bool isBendUp = main.IsStringed && main.String == grace.String && halfSteps is >= 1 and <= MostHalfSteps;
        if (isDrums || grace.IsDead || !isBendUp)
        {
            return;
        }

        BendSlideExclusion.Write(grace, [(0, 0), (GuitarBendKind.EndOffset, halfSteps * QuartersPerHalfStep)]);
    }
}
