using AlphaTab.Model;
using GuitarProWizard.Core.Building;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// In Guitar Pro 3 and 4 files the bit of a note that means a heavy accent in version 5 says that the note's length is dotted. alphaTab reads it
/// as a heavy accent in every version, so nearly every dotted note of these songs would get one that nobody wrote.
/// </summary>
internal static class DottedAccentFixer
{
    private const int LastVersionWithTheDotBit = 4;

    /// <summary>Takes the heavy accents off a song of version 3 or 4: these versions have none.</summary>
    public static void Fix(Score score, byte[] fileBytes)
    {
        int version = FileSignatures.OldGuitarProVersion(fileBytes);
        if (version is 0 or > LastVersionWithTheDotBit)
        {
            return;
        }

        var notes = score.Tracks.SelectMany(ScoreFacts.AllBeats).SelectMany(beat => beat.Notes);
        foreach (var note in notes.Where(note => note.Accentuated == AccentuationType.Heavy))
        {
            note.Accentuated = AccentuationType.None;
        }
    }
}
