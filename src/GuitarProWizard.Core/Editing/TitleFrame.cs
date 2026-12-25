using AlphaTab;
using AlphaTab.Model;
using AlphaTab.Platform;

namespace GuitarProWizard.Core.Editing;

/// <summary>Which part of a title row a click belongs to: the whole row, or (when Words and Music share a row) the left or the right half.</summary>
public enum TitleSide
{
    Whole,
    Left,
    Right,
}

/// <summary>One line of the title frame: the song field it shows (null for a line no field of the Song information window holds), and where alphaTab draws it, from the top of the frame.</summary>
public readonly record struct TitleRow(FieldKind? Kind, double Top, double Height, TitleSide Side);

/// <summary>
/// The title frame at the top of the Editor's first page (title, subtitle, artist, album, words, music) is drawn by alphaTab's own score-info elements. This says which of them
/// alphaTab draws for a song and in which line, so a click on the frame knows the field it hit (the Song information window opens with that box active). The copyright is
/// the one score-info text alphaTab draws under the music, not in the frame: it is left out, as the Editor leaves out everything alphaTab draws after the last line.
/// </summary>
public static class TitleFrame
{
    private sealed record Part(ScoreSubElement Sub, NotationElement? Element, FieldKind? Kind);

    // alphaTab's own order of the header (ScoreLayout.HeaderElements); the transcriber has no switch of its own: the song's style shows it (the sheet hides it there while it draws).
    private static readonly Part[] Parts =
    [
        new(ScoreSubElement.Title, NotationElement.ScoreTitle, FieldKind.Title),
        new(ScoreSubElement.SubTitle, NotationElement.ScoreSubTitle, FieldKind.Subtitle),
        new(ScoreSubElement.Artist, NotationElement.ScoreArtist, FieldKind.Artist),
        new(ScoreSubElement.Album, NotationElement.ScoreAlbum, FieldKind.Album),
        new(ScoreSubElement.Words, NotationElement.ScoreWords, FieldKind.Words),
        new(ScoreSubElement.Music, NotationElement.ScoreMusic, FieldKind.Music),
        new(ScoreSubElement.WordsAndMusic, NotationElement.ScoreWordsAndMusic, FieldKind.Words),
        new(ScoreSubElement.Transcriber, null, null),
    ];

    /// <summary>The alphaTab elements the frame turns on (the sheet turns them off: it draws its own header).</summary>
    internal static IEnumerable<NotationElement> Elements => Parts.Where(part => part.Element is not null).Select(part => part.Element!.Value);

    /// <summary>The Song information box a click on this kind of mark opens; null for a mark that is not a title field.</summary>
    public static string? KeyOf(FieldKind kind) => kind switch
    {
        FieldKind.Title => SongInformationTool.TitleKey,
        FieldKind.Subtitle => SongInformationTool.SubtitleKey,
        FieldKind.Artist => SongInformationTool.ArtistKey,
        FieldKind.Album => SongInformationTool.AlbumKey,
        FieldKind.Words => SongInformationTool.WordsKey,
        FieldKind.Music => SongInformationTool.MusicKey,
        _ => null,
    };

    /// <summary>Turns alphaTab's title elements on or off.</summary>
    internal static void Show(AlphaTab.Settings settings, bool isShown) => Elements.ToList().ForEach(element => settings.Notation.Elements.Set(element, isShown));

    /// <summary>The lines alphaTab draws in the header for the song with these settings, top to bottom (none when it draws no header).</summary>
    public static List<TitleRow> Rows(Score score, AlphaTab.Settings settings)
    {
        var drawn = Parts.Where(part => Exists(score, part, settings.Notation)).ToList();
        // alphaTab puts Music on the line of Words when both are drawn and aligned differently: Words adds no height then.
        bool wordsShareMusicLine = drawn.Any(part => part.Sub == ScoreSubElement.Words) && drawn.Any(part => part.Sub == ScoreSubElement.Music)
            && StyleOf(score, ScoreSubElement.Words).TextAlign != StyleOf(score, ScoreSubElement.Music).TextAlign;
        var rows = new List<TitleRow>();
        double top = 0;
        foreach (var part in drawn)
        {
            double height = settings.Display.Resources.ElementFonts.Get(part.Element ?? NotationElement.ScoreWords)!.Size;
            bool isShared = wordsShareMusicLine && part.Sub is ScoreSubElement.Words or ScoreSubElement.Music;
            rows.Add(new TitleRow(part.Kind, top, height, isShared ? SideOf(StyleOf(score, part.Sub).TextAlign) : TitleSide.Whole));
            top += isShared && part.Sub == ScoreSubElement.Words ? 0 : height;
        }

        return rows;
    }

    private static TitleSide SideOf(TextAlign align) => align switch
    {
        TextAlign.Left => TitleSide.Left,
        TextAlign.Right => TitleSide.Right,
        _ => TitleSide.Whole,
    };

    /// <summary>Whether alphaTab draws this part: the same rules as its layout (ScoreLayout creates the header text glyphs).</summary>
    private static bool Exists(Score score, Part part, NotationSettings notation)
    {
        // Words and Music are two lines when they differ, one "Words & Music" line when they are the same.
        if ((part.Sub == ScoreSubElement.WordsAndMusic && score.Words != score.Music) || (part.Sub is ScoreSubElement.Words or ScoreSubElement.Music && score.Words == score.Music))
        {
            return false;
        }

        var style = StyleOf(score, part.Sub);
        bool isVisible = part.Element is { } element ? notation.IsNotationElementVisible(element) : style.IsVisible != false;
        return isVisible && !string.IsNullOrEmpty(style.BuildText(score));
    }

    private static HeaderFooterStyle StyleOf(Score score, ScoreSubElement part) =>
        score.Style is { } own && own.HeaderAndFooter.Has(part) ? own.HeaderAndFooter.Get(part)! : ScoreStyle.DefaultHeaderAndFooter.Get(part)!;
}
