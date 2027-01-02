using GuitarProWizard.Core.Editing;
using SkiaSharp;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Questions only the tests ask the Editor's parts.</summary>
internal static class EditorTestParts
{
    private static readonly OverviewMarks[] EveryMark = [.. Enum.GetValues<OverviewMarks>().Where(mark => mark != OverviewMarks.None)];

    /// <summary>The key list as one text: each group with a line per key.</summary>
    public static string KeyListText() => string.Join("\n\n", EditorKeys.All.Where(EditorKeys.HasKey).GroupBy(row => row.Group)
        .Select(group => group.Key + "\n" + string.Join("\n", group.Select(row => $"{EditorKeys.ShortcutOf(row.Action)}  {EditorKeys.LineWords(row)}"))));

    /// <summary>The line as pixels on white at the scale (1 = drawing units).</summary>
    public static SKBitmap Bitmap(EditorLine line, double scale)
    {
        var bitmap = new SKBitmap((int)Math.Ceiling(line.Width * scale), (int)Math.Ceiling(line.Height * scale));
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.White);
        canvas.Scale((float)scale);
        canvas.DrawPicture(line.Picture);
        return bitmap;
    }

    public static bool IsRollTool(this ToolRegistry registry, EditorTool tool) => !registry.ScoreMenuGroups().Any(group => group.Contains(tool));

    public static bool IsFilled(this SongOverview overview, int track, int bar) => overview.FilledRuns(track).Any(run => bar >= run.FirstBar && bar <= run.LastBar);

    public static OverviewMarks MarksAt(this SongOverview overview, int bar) =>
        EveryMark.Where(mark => overview.BarsWith(mark).Contains(bar)).Aggregate(OverviewMarks.None, (all, mark) => all | mark);
}
