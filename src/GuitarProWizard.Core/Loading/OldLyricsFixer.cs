using System.Runtime.CompilerServices;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// Guitar Pro 3 to 5 files keep the words of a verse as one text. alphaTab lays its syllables on every beat that is not a rest, but Guitar Pro gives a held
/// (tied) note and a grace note none, so from the first of those on every word stands too early. The words are laid again here.
/// </summary>
internal static class OldLyricsFixer
{
    private const int LastOldVersion = 5;

    private static readonly ConditionalWeakTable<Score, string> LeftOver = new();

    public static void Fix(Score score, byte[] fileBytes)
    {
        int version = FileSignatures.OldGuitarProVersion(fileBytes);
        if (version is 0 or > LastOldVersion)
        {
            return;
        }

        int leftOut = 0;
        foreach (var track in score.Tracks)
        {
            var beats = track.Staves[0].Bars.SelectMany(bar => bar.Voices.Take(1).SelectMany(voice => voice.Beats)).ToList();
            leftOut += Enumerable.Range(0, LyricsText.MostVerses).Sum(verse => LayVerse(beats, verse));
        }

        if (leftOut > 0)
        {
            string count = leftOut == 1 ? "1 syllable of the lyrics has no note to go on, so it was" : $"{leftOut} syllables of the lyrics have no note to go on, so they were";
            LeftOver.AddOrUpdate(score, $"{count} left out.");
        }
    }

    /// <summary>What to tell the user about the words of a loaded song: nothing, or one line about syllables that found no note.</summary>
    public static IEnumerable<string> WarningsFor(Score score) => LeftOver.TryGetValue(score, out string? warning) ? [warning] : [];

    /// <summary>Lays one verse again from its first word on; returns how many syllables found no note.</summary>
    private static int LayVerse(List<Beat> beats, int verse)
    {
        int first = beats.FindIndex(beat => LyricsText.LineOf(beat, verse).Length > 0);
        if (first < 0)
        {
            return 0;
        }

        // The beats alphaTab gave a syllable (an empty one is a skip and counts).
        var from = beats.Skip(first).ToList();
        var given = from.Where(beat => !beat.IsEmpty && !beat.IsRest).ToList();
        var syllables = given.Select(beat => LyricsText.LineOf(beat, verse)).ToList();
        int used = syllables.FindLastIndex(syllable => syllable.Length > 0) + 1;
        syllables.RemoveRange(used, syllables.Count - used);
        given.ForEach(beat => LyricsText.SetLine(beat, verse, null));

        var targets = from.Where(beat => beat.GraceType == GraceType.None && LyricsText.TakesASyllable(beat)).ToList();
        for (int index = 0; index < Math.Min(syllables.Count, targets.Count); index++)
        {
            LyricsText.SetLine(targets[index], verse, syllables[index]);
        }

        return syllables.Skip(targets.Count).Count(syllable => syllable.Length > 0);
    }
}
