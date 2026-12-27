using AlphaTab.Model;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// A version 3 file (.gp3) can name its key only in the song head, which alphaTab 1.8.4 reads and throws away. The bars up to the first one with
/// a key of its own get the key of the head.
/// </summary>
internal static class OldKeyFixer
{
    private const int VersionWithTheKeyOnlyInTheHead = 3;

    public static void Fix(Score score, OldFileSong song)
    {
        bool isKey = song.KeyNumber is >= (int)KeySignature.Cb and <= (int)KeySignature.CSharp;
        if (song.Version / 100 != VersionWithTheKeyOnlyInTheHead || !isKey)
        {
            return;
        }

        foreach (var staff in score.Tracks.SelectMany(track => track.Staves))
        {
            foreach (var bar in staff.Bars.Take(song.FirstKeyBar))
            {
                bar.KeySignature = (KeySignature)song.KeyNumber;
            }
        }
    }
}
