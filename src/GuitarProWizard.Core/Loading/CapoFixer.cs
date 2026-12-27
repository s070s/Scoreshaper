using AlphaTab.Model;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// Some old Guitar Pro songs hold a capo below 0. That is no capo but a lower tuning, so it is moved into the strings; frets and sound stay the same.
/// </summary>
internal static class CapoFixer
{
    public static void Fix(Score score)
    {
        foreach (var track in score.Tracks)
        {
            foreach (var staff in track.Staves.Where(staff => staff.IsStringed && !staff.IsPercussion && staff.Capo < 0))
            {
                MoveIntoTuning(staff, Tunings.IsBass(track));
            }
        }
    }

    private static void MoveIntoTuning(Staff staff, bool isBass)
    {
        var lowToHigh = Tunings.LowToHigh(staff).Select(pitch => pitch + (int)staff.Capo).ToList();
        if (lowToHigh.Exists(pitch => pitch < 0))
        {
            return;
        }

        // A new tuning: those of alphaTab's standard list are shared between songs.
        var highToLow = lowToHigh.AsEnumerable().Reverse().Select(pitch => (double)pitch).ToList();
        staff.StringTuning = new Tuning(Tunings.NameOf(lowToHigh, isBass), highToLow, false);
        staff.Capo = 0;
    }
}
