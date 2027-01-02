using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>The click areas of the tempo marks and of a time signature of two digits, against the drawn ink.</summary>
public class TempoFieldTests
{
    private const double PageWidth = 1000;

    // Rows from the top of the bar's box that hold only the tempo mark.
    private const int TempoRows = 22;

    private const string TwoBars = "\\title \"T\" . \\tempo 120 \\track \"T\" :4 3.6 5.6 7.5 5.5 | :4 3.6 5.6 7.5 5.5 |";

    private static Automation Mark(double beatsPerMinute, double ratioPosition) =>
        new() { Type = AutomationType.Tempo, Value = beatsPerMinute, RatioPosition = ratioPosition };

    private static (EditorPage Page, EditorLine Line) Drawn(Score score)
    {
        var page = new EditorPage(score, [0], EditorLayout.Page, PageWidth);
        return (page, page.DrawWindow(0)[0]);
    }

    /// <summary>The first and last column with ink in the tempo rows of the line, between the two x.</summary>
    private static (int Left, int Right) InkColumns(EditorLine line, double from, double to)
    {
        using var bitmap = EditorTestParts.Bitmap(line, 1);
        int barTop = (int)line.Bars[0].Box.Y;
        var columns = Enumerable.Range((int)from, (int)(to - from))
            .Where(x => x >= 0 && x < bitmap.Width && Enumerable.Range(barTop, TempoRows).Any(y => bitmap.GetPixel(x, y).Red < 128))
            .ToList();
        Assert.NotEmpty(columns);
        return (columns[0], columns[^1]);
    }

    private static List<FieldSpot> TempoFields(EditorLine line, int bar) =>
        line.Fields.Where(field => field.Kind == FieldKind.Tempo && field.Bar == bar).OrderBy(field => field.RatioPosition).ToList();

    [Fact]
    public void AMarkWithAWord_CanBeClickedOnTheWordAndOnTheNumber()
    {
        var score = TestSongs.FromAlphaTex(TwoBars);
        score.MasterBars[0].TempoAutomations[0].Text = "Moderate";
        var (page, line) = Drawn(score);
        using var drawn = page;
        var field = Assert.Single(TempoFields(line, 0));

        var ink = InkColumns(line, field.Box.X - 8, field.Box.X + field.Box.Width + 20);

        Assert.True(ink.Left >= field.Box.X && ink.Right <= field.Box.X + field.Box.Width, $"ink {ink.Left} to {ink.Right}, field {field.Box}");
        double middle = field.Box.Y + (field.Box.Height / 2);
        Assert.Equal(new FieldHit(FieldKind.Tempo, 0), HitTest.FindField(line, ink.Left + 1, middle));
        Assert.Equal(new FieldHit(FieldKind.Tempo, 0), HitTest.FindField(line, ink.Right - 1, middle));
    }

    [Fact]
    public void AMarkInsideABar_IsClickedWhereItStands_AndNothingAboveTheFirstNote()
    {
        var score = TestSongs.FromAlphaTex(TwoBars);
        score.MasterBars[1].TempoAutomations.Add(Mark(80, 0.5));
        var (page, line) = Drawn(score);
        using var drawn = page;
        var field = Assert.Single(TempoFields(line, 1));
        var bar = line.Bars[1].Box;

        var ink = InkColumns(line, bar.X + 20, bar.X + bar.Width);

        Assert.True(ink.Left >= field.Box.X && ink.Right <= field.Box.X + field.Box.Width, $"ink {ink.Left} to {ink.Right}, field {field.Box}");
        var hit = HitTest.FindField(line, (ink.Left + ink.Right) / 2.0, field.Box.Y + (field.Box.Height / 2));
        Assert.Equal(new FieldHit(FieldKind.Tempo, 1, 0.5), hit);
        var firstNote = line.Beats.First(spot => spot.Beat.Voice.Bar.Index == 1).Box;
        Assert.Null(HitTest.FindField(line, firstNote.X + 2, field.Box.Y + (field.Box.Height / 2)));
    }

    [Fact]
    public void AMarkAtTheStartAndOneAtThreeQuarters_HaveAFieldEach()
    {
        var score = TestSongs.FromAlphaTex(TwoBars);
        score.MasterBars[0].TempoAutomations.Add(Mark(80, 0.75));
        var (page, line) = Drawn(score);
        using var drawn = page;

        var fields = TempoFields(line, 0);

        Assert.Equal([0, 0.75], fields.Select(field => field.RatioPosition));
        Assert.True(fields[0].Box.X + fields[0].Box.Width < fields[1].Box.X, $"{fields[0].Box} and {fields[1].Box}");
    }

    [Fact]
    public void ATimeSignatureOfTwoDigits_HasBothInItsField_AndTheKeyEndsBeforeIt()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"T\" \\ts 12 8 \\ks G :8 3.6 3.6 3.6 3.6 3.6 3.6 3.6 3.6 3.6 3.6 3.6 3.6 |");
        var (page, line) = Drawn(score);
        using var drawn = page;

        var time = line.Fields.Single(field => field.Kind == FieldKind.TimeSignature).Box;
        var key = line.Fields.Single(field => field.Kind == FieldKind.KeySignature).Box;

        Assert.True(time.Width > 25, $"{time}");
        Assert.True(key.X + key.Width <= time.X, $"key {key}, time {time}");
    }

    [Fact]
    public void TheWindow_OpensOnTheClickedMark()
    {
        var score = TestSongs.FromAlphaTex(TwoBars);
        score.MasterBars[1].TempoAutomations.Add(Mark(80, 0.5));
        var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
        screen.TempoMarkToShow = (1, 0.5);

        var row = new TempoChangesWindowState(screen).StartRow;

        Assert.Equal((2, 0.5), (row!.Bar, row.RatioPosition));
        Assert.Null(screen.TempoMarkToShow);
    }
}
