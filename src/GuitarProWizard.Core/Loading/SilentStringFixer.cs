using AlphaTab.Model;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// Some files leave a seventh string without a tuning, which is read as the number 0, far below hearing. When no note uses that string it is tuned a fourth
/// below the string above it. No note, fret or string number changes.
/// </summary>
internal static class SilentStringFixer
{
    // The string above must be a real one: two strings at 0, or a staff tuned very low, are left as they are.
    private const int LowestRealString = 12;
    private const int Fourth = 5;

    public static void Fix(Score score, byte[]? fileBytes)
    {
        bool isOldFile = fileBytes is not null && FileSignatures.OldGuitarProVersion(fileBytes) is >= 3 and <= 5;
        foreach (var track in score.Tracks)
        {
            foreach (var staff in track.Staves.Where(HasSilentString))
            {
                Tune(track, staff, isOldFile);
            }
        }
    }

    private static bool HasSilentString(Staff staff)
    {
        var highToLow = staff.StringTuning.Tunings;
        if (staff.IsPercussion || highToLow.Count < 2 || highToLow[highToLow.Count - 1] != 0 || highToLow[highToLow.Count - 2] < LowestRealString)
        {
            return false;
        }

        // Note.String counts from 1, the lowest string.
        return !staff.Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes).Any(note => note.String == 1);
    }

    private static void Tune(Track track, Staff staff, bool isOldFile)
    {
        var highToLow = staff.StringTuning.Tunings.ToList();
        highToLow[^1] = highToLow[^2] - Fourth;
        bool isBass = Tunings.IsBass(track);
        int[] lowToHigh = [.. highToLow.Select(pitch => (int)pitch).Reverse()];
        staff.StringTuning = new Tuning(Tunings.NameOf(lowToHigh, isBass), highToLow, false);
        // These versions choose the bass clef from the lowest string alone, so only the 0 chose it here.
        if (isOldFile && !isBass && staff.Bars.All(bar => bar.Clef == Clef.F4))
        {
            foreach (var bar in staff.Bars)
            {
                bar.Clef = Clef.G2;
            }
        }
    }
}
