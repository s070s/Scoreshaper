using AlphaTab.Model;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Sheets;

/// <summary>
/// The key line of one part's heading. A part whose bars carry another signature than most of the song names its own key,
/// else the heading contradicts the staff below it.
/// </summary>
public static class SheetKeyLine
{
    /// <summary>
    /// The key found from the notes of all bars of each signature that is not the song's main one. Read before any part is
    /// built: building moves bars out of the song.
    /// </summary>
    public static Dictionary<int, MusicalKey?> KeysOfOtherSignatures(Score score)
    {
        int main = KeyFinder.MainSignature(score);
        return score.MasterBars.GroupBy(masterBar => (int)masterBar.KeySignature)
            .Where(group => group.Key != main)
            .ToDictionary(group => group.Key, group => KeyFinder.Find(score, group.Select(masterBar => (int)masterBar.Index).ToHashSet()).Key);
    }

    /// <param name="songKey">The key of the whole song, already moved; null when several keys fit.</param>
    /// <param name="partBars">The part's bars in the song, counted from 0.</param>
    public static string For(Score score, IReadOnlyList<int> partBars, MusicalKey? songKey, IReadOnlyDictionary<int, MusicalKey?> otherKeys)
    {
        int partSignature = KeyFinder.MainSignature(partBars.Select(bar => score.MasterBars[bar]).ToList());
        if (partSignature == KeyFinder.MainSignature(score))
        {
            return KeyFinder.SheetKeyText(songKey, partSignature);
        }

        // Several keys or no pitched note: the key the signature names.
        MusicalKey partKey = otherKeys.GetValueOrDefault(partSignature)
            ?? new MusicalKey(KeyNames.ClassOfSignature(partSignature), partSignature);
        return KeyFinder.SheetKeyText(partKey, partSignature);
    }
}
