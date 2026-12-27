using AlphaTab.Model;
using GuitarProWizard.Core.Building;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// MusicXML and Guitar Pro 6 to 8 files write the side of every stem, and alphaTab keeps each as if a person had chosen it: the stems stayed put when the
/// notes moved. What nobody chose is taken off. Drum staves keep the directions of their file.
/// </summary>
internal static class StemDirectionFixer
{
    // The name under which a Guitar Pro file keeps a direction that a person chose.
    private const string ChosenByAPerson = "UserTransposedPitchStemOrientation";

    /// <summary>MusicXML has no sign for a chosen stem, so every direction goes.</summary>
    public static void TakeOffAll(Score score) => TakeOffAllBut(score, []);

    public static void TakeOffAutomatic(Score score, string? scoreText)
    {
        if (scoreText is null)
        {
            return;
        }

        TakeOffAllBut(score, ChosenBeats(score, scoreText));
    }

    private static HashSet<Beat> ChosenBeats(Score score, string scoreText)
    {
        // Songs of other programs have no chosen direction at all, and their text need not be read again.
        if (!scoreText.Contains(ChosenByAPerson, StringComparison.Ordinal) || GpifPlayingTimesFixer.RootOf(scoreText) is not { } root)
        {
            return [];
        }

        return GpifPlayingTimesFixer.BeatsOf(score, root)
            .Where(pair => pair.Element.Element(ChosenByAPerson) is not null)
            .Select(pair => pair.Beat)
            .ToHashSet();
    }

    private static void TakeOffAllBut(Score score, HashSet<Beat> chosen)
    {
        foreach (var beat in ScoreFacts.AllBeats(score).Where(beat => !beat.Voice.Bar.Staff.IsPercussion && !chosen.Contains(beat)))
        {
            beat.PreferredBeamDirection = null;
        }
    }
}
