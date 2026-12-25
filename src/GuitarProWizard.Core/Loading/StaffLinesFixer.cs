using AlphaTab.Model;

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
}
