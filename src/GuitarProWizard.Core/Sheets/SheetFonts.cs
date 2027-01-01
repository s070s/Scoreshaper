using System.Collections.Concurrent;
using SkiaSharp;
using AlphaTabFont = AlphaTab.Model.Font;

namespace GuitarProWizard.Core.Sheets;

/// <summary>The fonts of printed sheets: alphaTab's Bravura music font and the text fonts alphaTab asks for.</summary>
internal static class SheetFonts
{
    /// <summary>alphaTab carries the Bravura music font (SIL Open Font License) inside its own program file.</summary>
    private const string MusicFontResource = "AlphaTab.Platform.Skia.Bravura.otf";

    /// <summary>Used when none of the families alphaTab names is installed (every Windows has it).</summary>
    private const string FallbackTextFamily = "Segoe UI";

    private const int BoldWeight = 700;
    private const int RegularWeight = 400;

    public static SKTypeface Music { get; } = LoadMusicFont();

    // Typefaces are shared by all threads (they are read-only once made); fonts are made per use.
    private static readonly ConcurrentDictionary<string, SKTypeface> TextTypefaces = new();

    private const int MostStoredTexts = 4096;

    /// <summary>The runs of the texts that need more than one font: the piano roll draws its names many times a second.</summary>
    private static readonly ConcurrentDictionary<(SKTypeface, string), IReadOnlyList<(string Text, SKTypeface Typeface)>> StoredRuns = new();

    private static readonly ConcurrentDictionary<(SKTypeface, int), SKTypeface?> OtherTypefaces = new();

    /// <summary>
    /// The text cut into runs, each with a font that has its letters: the given one, else an installed font that has the letter
    /// (the given one again when there is none).
    /// </summary>
    public static IReadOnlyList<(string Text, SKTypeface Typeface)> Runs(string text, SKTypeface typeface)
    {
        using var font = new SKFont(typeface);
        // Hebrew is drawn from left to right like everything here, so its letters are put in that order first.
        string shown = RightToLeftOrder.ForTheEye(text);
        if (font.ContainsGlyphs(shown))
        {
            return [(shown, typeface)];
        }

        if (StoredRuns.Count > MostStoredTexts)
        {
            StoredRuns.Clear();
        }

        return StoredRuns.GetOrAdd((typeface, text), _ => CutIntoRuns(shown, typeface, font));
    }

    /// <summary>The width of the text drawn run by run.</summary>
    public static float MeasureText(string text, SKFont font, SKPaint? paint = null)
    {
        float width = 0;
        foreach (var (run, typeface) in Runs(text, font.Typeface))
        {
            using var runFont = WithTypeface(font, typeface);
            width += runFont.MeasureText(run, paint);
        }

        return width;
    }

    /// <summary>The width and the height of the drawn letters of the text.</summary>
    public static (float Width, float Height) MeasureInk(string text, SKFont font, SKPaint paint)
    {
        float width = 0;
        var ink = SKRect.Empty;
        foreach (var (run, typeface) in Runs(text, font.Typeface))
        {
            using var runFont = WithTypeface(font, typeface);
            width += runFont.MeasureText(run, out SKRect bounds, paint);
            ink = ink.IsEmpty ? bounds : SKRect.Union(ink, bounds);
        }

        return (width, ink.Height);
    }

    /// <summary>The outlines of the text's letters, with the baseline's start at (0, 0).</summary>
    public static SKPath Outline(string text, SKFont font)
    {
        var runs = Runs(text, font.Typeface);
        if (runs.Count == 1 && runs[0].Typeface == font.Typeface)
        {
            return font.GetTextPath(runs[0].Text, new SKPoint(0, 0));
        }

        using var builder = new SKPathBuilder();
        float x = 0;
        foreach (var (run, typeface) in runs)
        {
            using var runFont = WithTypeface(font, typeface);
            using var part = runFont.GetTextPath(run, new SKPoint(x, 0));
            builder.AddPath(part);
            x += runFont.MeasureText(run);
        }

        return builder.Detach();
    }

    /// <summary>The font with another typeface.</summary>
    public static SKFont WithTypeface(SKFont font, SKTypeface typeface) => new(typeface, font.Size, font.ScaleX, font.SkewX)
    {
        Edging = font.Edging,
        Subpixel = font.Subpixel,
        LinearMetrics = font.LinearMetrics,
        Hinting = font.Hinting,
        Embolden = font.Embolden,
    };

    /// <summary>
    /// The letters that do not come out as written: no installed font has them, or they join their neighbours (Arabic and the
    /// Indian scripts), which needs text shaping that the outlines do not get.
    /// </summary>
    public static IEnumerable<int> LettersNotPrinted(string text, SKTypeface typeface)
    {
        foreach (var (run, runTypeface) in Runs(text, typeface))
        {
            using var font = new SKFont(runTypeface);
            foreach (var letter in run.EnumerateRunes())
            {
                bool isMissing = !IsBlank(letter) && !font.ContainsGlyph(letter.Value);
                if (isMissing || IsJoinedLetter(letter.Value))
                {
                    yield return letter.Value;
                }
            }
        }
    }

    /// <summary>The sentence about <see cref="LettersNotPrinted"/>, or "" when there are none.</summary>
    public static string LetterNotice(IReadOnlyCollection<int> letters)
    {
        const int MostNamed = 8;
        string missing = string.Join(", ", letters.Where(letter => !IsJoinedLetter(letter)).Order().Take(MostNamed).Select(letter => $"U+{letter:X4}"));
        string notice = missing.Length == 0 ? "" : $"No installed font has some letters, so the sheet shows empty boxes for them: {missing}.";
        if (letters.Any(IsJoinedLetter))
        {
            notice += " Arabic and Indian letters are printed one by one, not joined as they are written.";
        }

        return notice.Trim();
    }

    private static bool IsJoinedLetter(int letter) =>
        letter is (>= 0x0600 and <= 0x06FF) or (>= 0x0750 and <= 0x077F) or (>= 0x08A0 and <= 0x08FF) or (>= 0x0900 and <= 0x0DFF);

    private static bool IsBlank(System.Text.Rune letter) => System.Text.Rune.IsControl(letter) || System.Text.Rune.IsWhiteSpace(letter)
        || System.Text.Rune.GetUnicodeCategory(letter) == System.Globalization.UnicodeCategory.Format;

    private static List<(string Text, SKTypeface Typeface)> CutIntoRuns(string text, SKTypeface typeface, SKFont font)
    {
        var runs = new List<(string Text, SKTypeface Typeface)>();
        foreach (var letter in text.EnumerateRunes())
        {
            var chosen = IsBlank(letter) || font.ContainsGlyph(letter.Value) ? typeface : OtherTypeface(typeface, letter.Value) ?? typeface;
            if (runs.Count > 0 && runs[^1].Typeface.FamilyName == chosen.FamilyName)
            {
                runs[^1] = (runs[^1].Text + letter, runs[^1].Typeface);
                continue;
            }

            runs.Add((letter.ToString(), chosen));
        }

        return runs;
    }

    private static SKTypeface? OtherTypeface(SKTypeface typeface, int letter) => OtherTypefaces.GetOrAdd((typeface, letter),
        _ => SKFontManager.Default.MatchCharacter(typeface.FamilyName, typeface.FontStyle, null, letter));

    public static SKTypeface TextTypeface(AlphaTabFont font)
    {
        string key = string.Join("|", font.Families) + (font.IsBold ? "|bold" : "") + (font.IsItalic ? "|italic" : "");
        return TextTypefaces.GetOrAdd(key, _ => FindTypeface(font.Families, font.IsBold, font.IsItalic));
    }

    /// <summary>The first installed family of the list, like a web browser picks from a CSS font list.</summary>
    public static SKTypeface FindTypeface(IEnumerable<string> families, bool bold, bool italic)
    {
        var style = new SKFontStyle(bold ? BoldWeight : RegularWeight, (int)SKFontStyleWidth.Normal,
            italic ? SKFontStyleSlant.Italic : SKFontStyleSlant.Upright);
        foreach (string family in families)
        {
            var typeface = SKFontManager.Default.MatchFamily(family.Trim().Trim('"', '\''), style);
            if (typeface != null)
            {
                return typeface;
            }
        }

        return SKFontManager.Default.MatchFamily(FallbackTextFamily, style) ?? SKTypeface.Default;
    }

    private static SKTypeface LoadMusicFont()
    {
        using var resource = typeof(AlphaTab.Settings).Assembly.GetManifestResourceStream(MusicFontResource)
            ?? throw new InvalidOperationException($"alphaTab's music font ({MusicFontResource}) is missing.");
        using var memory = new MemoryStream();
        resource.CopyTo(memory);
        using var data = SKData.CreateCopy(memory.ToArray());
        return SKTypeface.FromData(data)
            ?? throw new InvalidOperationException("alphaTab's music font could not be read.");
    }
}
