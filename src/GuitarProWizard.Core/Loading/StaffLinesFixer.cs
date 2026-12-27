using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// A MusicXML file says how many lines the tab of a part has (six for a guitar, four for a bass), and alphaTab takes that number for the music staff
/// too; Guitar Pro files saved from such a song hold it as well. A string staff with a line for each string gets the five lines of a music staff again.
/// Any other number was chosen on purpose and stays, as do drum staves.
/// </summary>
public static class StaffLinesFixer
{
    public static void Fix(Score score)
    {
        var staves = score.Tracks.SelectMany(track => track.Staves)
            .Where(staff => staff.IsStringed && !staff.IsPercussion && staff.StandardNotationLineCount == staff.Tuning.Count);
        foreach (var staff in staves)
        {
            staff.StandardNotationLineCount = Staff.DefaultStandardNotationLineCount;
        }
    }

    /// <summary>
    /// A MusicXML file holds the sounding pitches and names no written octave for a tab staff. Guitar and bass get the one every other
    /// song has: written an octave above they sound, and a bass in the bass clef. A part whose file names a transpose or an octave
    /// clef keeps what the file says. For MusicXML songs only.
    /// </summary>
    public static void GiveMusicXmlOctave(Score score)
    {
        foreach (var track in score.Tracks)
        {
            int program = (int)track.PlaybackInfo.Program;
            foreach (var staff in track.Staves.Where(HasNoWrittenOctave))
            {
                staff.DisplayTranspositionPitch = TrackLayout.DisplayShift(program);
                if (InstrumentFamilies.OfProgram(program) == InstrumentFamily.Bass)
                {
                    UseBassClef(staff);
                }
            }
        }
    }

    private static bool HasNoWrittenOctave(Staff staff) => staff.IsStringed && !staff.IsPercussion && staff.DisplayTranspositionPitch == 0
        && staff.Bars.All(bar => bar.ClefOttava == Ottavia.Regular);

    // Only when the file chose no clef of its own: the plain treble clef is also what alphaTab reads for a tab clef.
    private static void UseBassClef(Staff staff)
    {
        if (staff.Bars.Any(bar => bar.Clef != Clef.G2))
        {
            return;
        }

        foreach (var bar in staff.Bars)
        {
            bar.Clef = Clef.F4;
        }
    }
}
