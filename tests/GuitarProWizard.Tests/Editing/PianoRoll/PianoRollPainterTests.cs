using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using SkiaSharp;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

public class PianoRollPainterTests
{
    private const int Quarter = 960;
    private const double Close = 6;

    /// <summary>Four quarter notes on the low E and the 6th string: E2, F#2, G2, E2 (pitches 40, 42, 43, 40), then an empty bar.</summary>
    private const string FourNotes = "\\title \"T\" . :4 0.6 2.6 3.6 0.6 | r r r r |";

    private static readonly RollColours Colours = RollColours.Light;

    private static (RollModel Model, RollViewport View) Open(string alphaTex)
    {
        var model = RollModel.Build(TestSongs.FromAlphaTex(alphaTex), 0, 0);
        var view = new RollViewport { Width = 848, Height = 424 };
        view.FitTo(AllNotes(model), model.Time);
        return (model, view);
    }

    private static List<RollNote> AllNotes(RollModel model) =>
        [.. Enumerable.Range(0, model.Time.BarCount).SelectMany(model.NotesInBar)];

    private static RollPaintInput Input(RollModel model, RollViewport view, IEnumerable<SelectedItem>? selected = null, PitchRange? range = null, bool isDrum = false) =>
        new(model, view, Colours, new HashSet<SelectedItem>(selected ?? []), 0, RollRulerMarks.None, isDrum, range);

    private static double Distance(SKColor first, SKColor second) =>
        Math.Sqrt(Math.Pow(first.Red - second.Red, 2) + Math.Pow(first.Green - second.Green, 2) + Math.Pow(first.Blue - second.Blue, 2));

    private static int Brightness(SKColor colour) => colour.Red + colour.Green + colour.Blue;

    private static (double Left, double Middle, double Width) NoteBox(RollViewport view, RollNote note) =>
        (view.XOf(note.Start), view.YOf(note.Pitch) + (view.RowHeight / 2), note.SoundTicks * view.PixelsPerTick);

    /// <summary>The note's pixel well inside it, to the right of its label.</summary>
    private static SKColor InsideNote(SKBitmap bitmap, RollViewport view, RollNote note)
    {
        var (left, middle, width) = NoteBox(view, note);
        return bitmap.GetPixel((int)(left + (width * 0.8)), (int)middle);
    }

    [Fact]
    public void Paint_NoteMiddleHasTheNoteColourFamilyAndEmptyRowsTheSheetOrBlackKeyColour()
    {
        var (model, view) = Open(FourNotes);
        using var bitmap = RollPainter.Render(Input(model, view));

        var note = model.NotesInBar(0)[1];
        var inside = InsideNote(bitmap, view, note);
        Assert.True(inside.Blue > inside.Red + 30, $"Expected a bluish note, got {inside}.");
        Assert.True(Distance(inside, Colours.Sheet) > 40);

        int emptyX = (int)view.Width - 6;
        var whiteRow = bitmap.GetPixel(emptyX, (int)(view.YOf(41) + (view.RowHeight / 2)));
        var blackRow = bitmap.GetPixel(emptyX, (int)(view.YOf(39) + (view.RowHeight / 2)));
        Assert.True(Distance(whiteRow, Colours.Sheet) < Close, $"White-key row was {whiteRow}.");
        Assert.True(Distance(blackRow, Colours.BlackKeyRow) < Close, $"Black-key row was {blackRow}.");
    }

    [Fact]
    public void Paint_DrumStaffHasNoBlackKeyTint()
    {
        var (model, view) = Open(FourNotes);
        using var bitmap = RollPainter.Render(Input(model, view, isDrum: true));

        var row = bitmap.GetPixel((int)view.Width - 6, (int)(view.YOf(39) + (view.RowHeight / 2)));

        Assert.True(Distance(row, Colours.Sheet) < Close, $"Row was {row}.");
    }

    [Fact]
    public void Paint_SelectedNoteHasASelectedColourEdge()
    {
        var (model, view) = Open(FourNotes);
        var note = model.NotesInBar(0)[1];
        using var selected = RollPainter.Render(Input(model, view, [note.Item]));
        using var plain = RollPainter.Render(Input(model, view));

        var (left, middle, _) = NoteBox(view, note);
        int edgeX = (int)Math.Floor(left);
        double selectedDistance = Math.Min(Distance(selected.GetPixel(edgeX, (int)middle), Colours.Selected), Distance(selected.GetPixel(edgeX - 1, (int)middle), Colours.Selected));
        double plainDistance = Math.Min(Distance(plain.GetPixel(edgeX, (int)middle), Colours.Selected), Distance(plain.GetPixel(edgeX - 1, (int)middle), Colours.Selected));

        Assert.True(selectedDistance < 60, $"Selected edge distance {selectedDistance}.");
        Assert.True(plainDistance > 100, $"Plain edge distance {plainDistance}.");
    }

    [Fact]
    public void Paint_FaintVoiceNoteIsLighterThanANormalOne()
    {
        var (model, view) = Open("\\title \"T\" . \\track \"A\" :4 3.6 3.6 3.6 3.6 | r r r r | \\voice :4 0.3 0.3 0.3 0.3 | r r r r |");
        using var bitmap = RollPainter.Render(Input(model, view));

        var notes = model.NotesInBar(0);
        var normal = InsideNote(bitmap, view, notes.First(note => !note.IsFaint));
        var faint = InsideNote(bitmap, view, notes.First(note => note.IsFaint));

        Assert.True(Brightness(faint) > Brightness(normal) + 60, $"Faint {faint}, normal {normal}.");
    }

    [Fact]
    public void Paint_NoteOutsideTheRangeIsRed()
    {
        var (model, view) = Open(FourNotes);
        using var bitmap = RollPainter.Render(Input(model, view, range: new PitchRange(41, 80)));

        var outside = InsideNote(bitmap, view, model.NotesInBar(0)[0]);
        var inside = InsideNote(bitmap, view, model.NotesInBar(0)[1]);

        Assert.True(outside.Red > outside.Blue + 40, $"Out of range note was {outside}.");
        Assert.True(inside.Blue > inside.Red + 30, $"In range note was {inside}.");
    }

    [Fact]
    public void Paint_KeyColumnShowsAWhiteKeyOnAWhiteRowAndABlackKeyOnABlackRow()
    {
        var (model, view) = Open(FourNotes);
        using var bitmap = RollPainter.Render(Input(model, view));

        var white = bitmap.GetPixel(10, (int)(view.YOf(41) + (view.RowHeight / 2)));
        var black = bitmap.GetPixel(10, (int)(view.YOf(42) + (view.RowHeight / 2)));
        var blackKeyEnd = bitmap.GetPixel(44, (int)(view.YOf(42) + (view.RowHeight / 2)));

        Assert.True(Distance(white, Colours.KeyWhite) < Close, $"White key was {white}.");
        Assert.True(Distance(black, Colours.KeyBlack) < Close, $"Black key was {black}.");
        Assert.True(Distance(blackKeyEnd, Colours.KeyWhite) < Close, $"Black key row end was {blackKeyEnd}; black keys must be shorter.");
    }

    [Fact]
    public void Paint_BarLineIsStrongerThanABeatLine()
    {
        var (model, view) = Open(FourNotes);
        using var bitmap = RollPainter.Render(Input(model, view));
        int y = (int)(view.YOf(41) + (view.RowHeight / 2));

        var barLine = bitmap.GetPixel((int)Math.Floor(view.XOf(model.Time.BarStart(1))), y);
        var beatLine = bitmap.GetPixel((int)Math.Floor(view.XOf(model.Time.BarStart(1) + Quarter)), y);

        Assert.True(Brightness(barLine) < Brightness(beatLine), $"Bar {barLine}, beat {beatLine}.");
        Assert.True(Brightness(beatLine) < Brightness(Colours.Sheet), $"Beat {beatLine}.");
    }

    [Fact]
    public void Paint_VeryShortNoteIsStillThreePixelsWide()
    {
        var (model, view) = Open("\\title \"T\" . :64 0.6 :4 r r r :8 r :16 r :32 r :64 r | " + string.Concat(Enumerable.Repeat("r r r r | ", 20)));
        view.BeatWidth = 20;
        view.CenterOn(0, 40);
        view.ScrollTick = 0;
        using var bitmap = RollPainter.Render(Input(model, view));
        int y = (int)(view.YOf(40) + (view.RowHeight / 2));

        int noteColoured = Enumerable.Range((int)RollViewport.KeyColumnWidth, 12).Count(x => Distance(bitmap.GetPixel(x, y), Colours.Sheet) > 100);

        Assert.Equal(3, noteColoured);
    }

    [Fact]
    public void Paint_KeyColumnNamesMiddleC()
    {
        var (model, view) = Open("\\title \"T\" . :4 3.2 r r r |");
        view.CenterOn(0, 60);
        using var bitmap = RollPainter.Render(Input(model, view));
        int top = (int)view.YOf(60);

        int textPixels = 0;
        for (int y = top; y < top + (int)view.RowHeight; y++)
        {
            for (int x = 30; x < (int)RollViewport.KeyColumnWidth; x++)
            {
                textPixels += Distance(bitmap.GetPixel(x, y), Colours.KeyWhite) > 100 ? 1 : 0;
            }
        }

        Assert.True(textPixels > 10, $"Only {textPixels} text pixels on the C4 row.");
    }

    [Fact]
    public void Paint_RulerHasTheRulerColourInTheCornerAndNumbersOverTheGrid()
    {
        var (model, view) = Open(FourNotes);
        using var bitmap = RollPainter.Render(Input(model, view));

        Assert.True(Distance(bitmap.GetPixel(5, 5), Colours.Ruler) < Close);

        int textPixels = 0;
        int numberRowTop = (int)RollViewport.SectionRowHeight;
        for (int y = numberRowTop; y < numberRowTop + 14; y++)
        {
            for (int x = (int)RollViewport.KeyColumnWidth + 1; x < (int)RollViewport.KeyColumnWidth + 12; x++)
            {
                textPixels += Distance(bitmap.GetPixel(x, y), Colours.Ruler) > 100 ? 1 : 0;
            }
        }

        Assert.True(textPixels > 0, "The bar number is missing from the ruler.");
    }

    [Fact]
    public void Paint_ScaleTwoGivesABitmapTwiceAsLarge()
    {
        var (model, view) = Open(FourNotes);
        view.Scale = 2;
        using var bitmap = RollPainter.Render(Input(model, view));

        Assert.Equal(1696, bitmap.Width);
        Assert.Equal(848, bitmap.Height);
    }

    [Fact]
    public void RulerMarks_FindATempoChangeATimeSignatureChangeAndRepeats()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" \\tempo 120 \\ts 4 4 . :4 0.6 0.6 0.6 0.6 | \\tempo 90 \\ts 3 4 \\ro 0.6 0.6 0.6 | \\rc 2 0.6 0.6 0.6 |");

        var marks = RollRulerMarks.From(score);

        Assert.Contains((3840L, "90 BPM"), marks.Tempos);
        Assert.Contains((0, "4/4"), marks.TimeSignatures);
        Assert.Contains((1, "3/4"), marks.TimeSignatures);
        Assert.DoesNotContain(marks.TimeSignatures, mark => mark.Bar == 2);
        Assert.Contains((1, true), marks.Repeats);
        Assert.Contains((2, false), marks.Repeats);
    }

    [Fact]
    public void Paint_ThousandBarSongWindowDoesNotThrow()
    {
        string bars = string.Concat(Enumerable.Repeat(":4 0.6 2.6 3.6 5.6 | ", 1000));
        var (model, view) = Open("\\title \"T\" . " + bars);

        view.CenterOn(model.Time.BarStart(500), 42);
        using var window = RollPainter.Render(Input(model, view, range: new PitchRange(40, 80)));
        view.BeatWidth = 0.1;
        using var wholeSong = RollPainter.Render(Input(model, view));

        Assert.Equal(848, window.Width);
        Assert.Equal(848, wholeSong.Width);
    }
}
