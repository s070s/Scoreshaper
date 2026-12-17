using AlphaTab.Model;
using AlphaTab.Platform;
using AlphaTab.Rendering;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;

namespace GuitarProWizard.Tests.Editing.Stage3;

/// <summary>
/// Draws a score with alphaTab's page layout onto a surface that only notes which music symbols it was asked to draw, so a test can look for what the page really shows
/// (a sign, an octave line label) without a picture. Tests that use it run in the alphaTab collection, one at a time.
/// </summary>
internal static class Stage3Drawing
{
    private const string EngineName = "scoreshaper-test-symbols";
    private const double PageWidth = 1200;

    private static readonly List<MusicFontSymbol> Drawn = [];
    private static readonly List<string> DrawnTexts = [];
    private static readonly List<(string Text, Color Colour)> DrawnTextColours = [];
    private static readonly List<(MusicFontSymbol Symbol, double Y)> DrawnPlaces = [];

    static Stage3Drawing()
    {
        AlphaTab.Environment.RenderEngines.Set(EngineName, new AlphaTab.RenderEngineFactory(true, () => new SymbolCanvas()));
    }

    /// <summary>The music symbols the page draws for the score, in the order they are drawn (with the settings the editor draws with when <paramref name="useEditorSettings"/>).</summary>
    public static List<MusicFontSymbol> Symbols(Score score, bool useEditorSettings = false)
    {
        Draw(score, useEditorSettings);
        return [.. Drawn];
    }

    /// <summary>The words and numbers the page draws for the score (bar numbers, names), in the order they are drawn.</summary>
    public static List<string> Texts(Score score, bool useEditorSettings = false)
    {
        Draw(score, useEditorSettings);
        return [.. DrawnTexts];
    }

    /// <summary>The words and numbers the page draws for the score, each with the colour it is drawn in.</summary>
    public static List<(string Text, Color Colour)> TextColours(Score score, bool useEditorSettings = false)
    {
        Draw(score, useEditorSettings);
        return [.. DrawnTextColours];
    }

    /// <summary>The music symbols with the height each is drawn at (down the page), in the order they are drawn.</summary>
    public static List<(MusicFontSymbol Symbol, double Y)> Places(Score score, bool useEditorSettings = false)
    {
        Draw(score, useEditorSettings);
        return [.. DrawnPlaces];
    }

    private static void Draw(Score score, bool useEditorSettings)
    {
        Drawn.Clear();
        DrawnPlaces.Clear();
        DrawnTexts.Clear();
        DrawnTextColours.Clear();
        var settings = useEditorSettings ? EditorPage.ElementSettings() : ScoreReader.CreateAlphaTabSettings();
        settings.Core.Engine = EngineName;
        settings.Core.EnableLazyLoading = false;
        var renderer = new ScoreRenderer(settings) { Width = PageWidth };
        Exception? failure = null;
        renderer.Error.On(error => failure = error);
        try
        {
            renderer.RenderScore(score, score.Tracks.Select(track => track.Index).ToList(), null!);
            if (failure != null)
            {
                throw new InvalidOperationException("The test drawing failed.", failure);
            }

        }
        finally
        {
            renderer.Destroy();
        }
    }

    private sealed class SymbolCanvas : ICanvas
    {
        private const double LetterWidthShare = 0.6;

        public AlphaTab.Settings Settings { get; set; } = null!;

        public Color Color { get; set; } = new(0, 0, 0, 255);

        public double LineWidth { get; set; } = 1;

        public AlphaTab.Model.Font Font { get; set; } = new("Arial", 10, FontStyle.Plain, FontWeight.Regular);

        public TextAlign TextAlign { get; set; }

        public TextBaseline TextBaseline { get; set; }

        public void FillRect(double x, double y, double w, double h)
        {
        }

        public void StrokeRect(double x, double y, double w, double h)
        {
        }

        public void FillCircle(double x, double y, double radius)
        {
        }

        public void StrokeCircle(double x, double y, double radius)
        {
        }

        public void BeginGroup(string identifier)
        {
        }

        public void EndGroup()
        {
        }

        public void FillText(string text, double x, double y)
        {
            DrawnTexts.Add(text);
            DrawnTextColours.Add((text, Color));
        }

        public MeasuredText MeasureText(string text) => new(text.Length * Font.Size * LetterWidthShare, Font.Size);

        public void FillMusicFontSymbol(double x, double y, double relativeScale, MusicFontSymbol symbol, bool? centerAtPosition)
        {
            Drawn.Add(symbol);
            DrawnPlaces.Add((symbol, y));
        }

        public void FillMusicFontSymbols(double x, double y, double relativeScale, IList<MusicFontSymbol> symbols, bool? centerAtPosition)
        {
            Drawn.AddRange(symbols);
        }

        public void BeginRender(double width, double height)
        {
        }

        public object? EndRender() => null;

        public object? OnRenderFinished() => null;

        public void BeginRotate(double centerX, double centerY, double angle)
        {
        }

        public void EndRotate()
        {
        }

        public void BeginPath()
        {
        }

        public void ClosePath()
        {
        }

        public void Fill()
        {
        }

        public void Stroke()
        {
        }

        public void MoveTo(double x, double y)
        {
        }

        public void LineTo(double x, double y)
        {
        }

        public void BezierCurveTo(double cp1X, double cp1Y, double cp2X, double cp2Y, double x, double y)
        {
        }

        public void QuadraticCurveTo(double cpx, double cpy, double x, double y)
        {
        }

        public void Destroy()
        {
        }
    }
}
