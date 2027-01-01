using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Sheets;

namespace GuitarProWizard.Tests.Sheets;

/// <summary>The preview runs only with a folder of songs to draw; else the run lists it as skipped.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class SheetPreviewFactAttribute : FactAttribute
{
    public SheetPreviewFactAttribute()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable(SheetPreviewTests.SongsVariable)))
        {
            Skip = $"A look by eye: set {SheetPreviewTests.SongsVariable} to a folder of songs to run it.";
        }
    }
}

/// <summary>
/// Draws real songs to page pictures and PDFs for checking the look by eye. Runs only when the environment variable
/// SCORESHAPER_SHEET_PREVIEW names a folder of songs; the pictures go to %TEMP%\ScoreShaper sheet previews.
/// </summary>
public class SheetPreviewTests
{
    internal const string SongsVariable = "SCORESHAPER_SHEET_PREVIEW";
    private const int MostBars = 24;
    private const float PreviewDotsPerInch = 110;
    private const int PreviewPages = 3;

    [SheetPreviewFact]
    [Trait("Category", "Visual")]
    public void Preview_SongsInFolder_WritesPagePictures()
    {
        string? folder = Environment.GetEnvironmentVariable(SongsVariable);
        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
        {
            return;
        }

        string output = Path.Combine(Path.GetTempPath(), "ScoreShaper sheet previews");
        Directory.CreateDirectory(output);
        var sheet = new SheetSettings { MakeSheets = true };
        foreach (string path in Directory.EnumerateFiles(folder))
        {
            var score = ScoreReader.LoadFile(path);
            byte[] part = GuitarProWriter.ToBytes(FirstBars(score));
            int bars = Math.Min(MostBars, score.MasterBars.Count);
            var heading = new SheetHeading(score.Title ?? Path.GetFileNameWithoutExtension(path), $"Part 1 of 1 · Verse · bars 1-{bars}", "Key E/C#m");
            string name = Path.GetFileNameWithoutExtension(path);
            var drawing = SheetWriter.Draw(part, sheet);
            var file = SheetWriter.Make(part, heading, sheet);
            File.WriteAllBytes(Path.Combine(output, name + ".pdf"), file.Bytes);
            for (int page = 0; page < Math.Min(PreviewPages, file.PageCount); page++)
            {
                File.WriteAllBytes(Path.Combine(output, $"{name} page {page + 1}.png"),
                    SheetPdfWriter.PreviewPage(drawing, heading, sheet.Paper, SheetWriter.DrawingScale(sheet), page, PreviewDotsPerInch));
            }
        }
    }

    /// <summary>The first bars of the song with all its tracks, like a practice part of the whole band.</summary>
    private static AlphaTab.Model.Score FirstBars(AlphaTab.Model.Score score)
    {
        var pool = new GuitarProWizard.Core.Building.BarPool(new ScoreSource(GuitarProWriter.ToBytes(score)));
        int bars = Math.Min(MostBars, score.MasterBars.Count);
        return GuitarProWizard.Core.Building.ScoreBuilder.Build(pool, [.. Enumerable.Range(0, bars)], [.. Enumerable.Range(0, score.Tracks.Count)], new KeepSettings(), false).Score;
    }
}
