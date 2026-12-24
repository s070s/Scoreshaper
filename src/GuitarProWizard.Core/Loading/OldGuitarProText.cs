using AlphaTab.Importer;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// Guitar Pro 3 to 5 files hold their texts in a Windows code page. alphaTab reads them as UTF-8, which turns every letter
/// outside the English alphabet into a broken sign, so such a file is read once more with a code page.
/// </summary>
internal static class OldGuitarProText
{
    private const char BrokenSign = '\uFFFD';

    /// <summary>The song as given, or read again with a code page when the first reading broke a text.</summary>
    public static Score ReadAgainWhenBroken(Score score, byte[] bytes, int pcCodePage)
    {
        bool isBroken = FileSignatures.IsOldGuitarPro(bytes) && TextsOf(score).Any(text => text.Contains(BrokenSign));
        if (!isBroken)
        {
            return score;
        }

        var read = ReadWith(bytes, OldTextCodePage.ToTryFirst(pcCodePage));
        return OldTextCodePage.SuitsTheTexts(TextsOf(read)) ? read : ReadWith(bytes, OldTextCodePage.Western);
    }

    private static Score ReadWith(byte[] bytes, int codePage)
    {
        var settings = ScoreReader.CreateAlphaTabSettings();
        settings.Importer.Encoding = OldTextCodePage.NameOf(codePage);
        return ScoreLoader.LoadScoreFromBytes(bytes, settings);
    }

    private static IEnumerable<string> TextsOf(Score score)
    {
        string?[] songTexts =
        [
            score.Title, score.SubTitle, score.Artist, score.Album, score.Words, score.Music,
            score.Copyright, score.Tab, score.Instructions, score.Notices,
        ];
        var sectionNames = score.MasterBars.SelectMany(masterBar => new[] { masterBar.Section?.Text, masterBar.Section?.Marker });
        var trackTexts = score.Tracks.SelectMany(TrackTextsOf);
        return songTexts.Concat(sectionNames).Concat(trackTexts).OfType<string>();
    }

    private static IEnumerable<string?> TrackTextsOf(Track track)
    {
        var beats = ScoreFacts.AllBeats(track).ToList();
        var chordNames = beats.Select(beat => beat.Chord?.Name);
        var beatTexts = beats.Select(beat => beat.Text);
        var lyrics = beats.SelectMany(beat => beat.Lyrics?.ToList() ?? []);
        return new string?[] { track.Name, track.ShortName }.Concat(chordNames).Concat(beatTexts).Concat(lyrics);
    }
}
