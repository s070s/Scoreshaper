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
