using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Tests.Tracks;
using SkiaSharp;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>What can be seen on the roll: grace notes beside their main note, the curve on its note, the scale rows and why a note is red.</summary>
[Collection(AlphaTabCollection.Name)]
public class PianoRollGracePaintTests
{
    private const string Header = "\\title \"T\" . ";
    private const string Drums = Header + "\\track \"Drums\" \\instrument percussion :4 38 38 38 38 | 38 38 38 38 |";
    private const string Guitar = Header + ":4 5.6 5.6 5.6 5.6 | 5.6 5.6 5.6 5.6 |";
    private const double ReadableContrast = 3;

    private static EditorScreen Open(string alphaTex) => new(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], []));

    private static SelectedItem Beat(int bar, int beat) => new(new BeatPosition(0, 0, bar, 0, beat), null);

    private static RollViewport View() => new() { Width = 848, Height = 424 };

    private static List<RollNote> Notes(EditorScreen screen, int bar) =>
        [.. RollModel.Build(screen.Score, 0, 0).NotesInBar(bar).OrderByDescending(note => note.IsGrace).ThenBy(note => note.Start)];

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void TheDiamondOfAFlam_LiesWhollyLeftOfItsHit(int beat)
    {
        var screen = Open(Drums);
        Assert.True(screen.Apply(new FlamCommand([Beat(1, beat)], isOn: true)).Success);
        var view = View();
        var notes = Notes(screen, 1);
        var grace = RollNotePainter.HitPlaceOf(view, notes.Single(note => note.IsGrace));
        var main = RollNotePainter.HitPlaceOf(view, notes.Where(note => !note.IsGrace).ElementAt(beat));

        Assert.True(grace.CenterX + grace.Radius <= main.CenterX - main.Radius + 0.01f);
    }

    [Fact]
    public void AFlamAtTheVeryStartOfTheSong_LiesOnItsHit()
    {
        var screen = Open(Drums);
        Assert.True(screen.Apply(new FlamCommand([Beat(0, 0)], isOn: true)).Success);
        var view = View();
        var grace = Notes(screen, 0).Single(note => note.IsGrace);

        Assert.Equal((float)view.XOf(grace.Start), RollNotePainter.HitPlaceOf(view, grace).CenterX);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void GraceNotesOfAGuitarNote_EndWhereItBegins_AndDoNotCoverEachOther(int count)
    {
        var screen = Open(Guitar);
        int[] steps = count == 1 ? [-1] : [-2, -1];
        Assert.True(screen.Apply(new GraceNoteCommand([Beat(1, 0)], new GraceSettings(GraceKind.Acciaccatura, steps))).Success);
        var view = View();
        var notes = Notes(screen, 1);
        var boxes = notes.Where(note => note.IsGrace).Select(note => RollNotePainter.BoxOf(view, note)).OrderBy(box => box.Left).ToList();
        var main = notes.First(note => !note.IsGrace);

        Assert.Equal(count, boxes.Count);
        Assert.True(boxes[^1].Right <= (float)view.XOf(main.WrittenStart) + 0.01f);
        Assert.True(boxes[0].Right <= boxes[^1].Left + 0.01f || count == 1);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(64)]
    [InlineData(95)]
    [InlineData(127)]
    public void TheOutlineOnANote_CanBeSeen_InBothLooks(int velocity)
    {
        var screen = Open(Guitar);
        var model = RollModel.Build(screen.Score, 0, 0);
        var note = model.NotesInBar(0)[0] with { Velocity = velocity };
        foreach (var colours in new[] { RollColours.Light, RollColours.Dark })
        {
            var baseColours = Enumerable.Range(0, 8).Select(track => (SKColor?)RollTrackColours.Of(track, colours)).Append(null);
            foreach (var trackColour in baseColours)
            {
                var input = new RollPaintInput(model, View(), colours, new HashSet<SelectedItem>(), 0, RollRulerMarks.None) { TrackColour = trackColour };
                var outline = RollNotePainter.OutlineOn(input, note);
                var fill = RollNotePainter.FillColour(input, note, velocity);

                Assert.True(Contrast(outline, fill) >= ReadableContrast, $"{outline} on {fill}");
            }
        }
    }

    [Theory]
    [InlineData(0x20, 0x20, 0x20, 0x8E, 0xE3, 0xF0)]
    [InlineData(0xFF, 0xFA, 0xEF, 0x90, 0x39, 0x09)]
    [InlineData(0x2D, 0x32, 0x36, 0xA1, 0xBF, 0xDE)]
    [InlineData(0x00, 0x00, 0x00, 0xD6, 0xB4, 0xFD)]
    public void TheMarkOfAScaleRow_CanBeSeen_InTheContrastThemes(int red, int green, int blue, int markRed, int markGreen, int markBlue)
    {
        var sheet = new SKColor((byte)red, (byte)green, (byte)blue);
        var highlight = new SKColor((byte)markRed, (byte)markGreen, (byte)markBlue);
        var screen = Open(Guitar);
        var model = RollModel.Build(screen.Score, 0, 0);
        var view = View();
        view.FitTo([.. model.NotesInBar(0)], model.Time);
        var colours = RollColours.Light with { Sheet = sheet, BlackKeyRow = sheet, ScaleRow = highlight, MarksScaleWithLines = true };
        var input = new RollPaintInput(model, view, colours, new HashSet<SelectedItem>(), 0, RollRulerMarks.None,
            ScaleView: RollScaleView.Following(screen.Score));

        using var bitmap = RollPainter.Render(input);

        int column = (int)view.XOf(model.Time.BarStart(1)) - 10;
        var marked = Enumerable.Range((int)RollViewport.RulerHeight, (int)view.GridHeight - 1).Select(y => bitmap.GetPixel(column, y))
            .Count(pixel => pixel == highlight);
        Assert.True(marked > 0);
        Assert.True(Contrast(highlight, sheet) >= ReadableContrast);
    }

    [Fact]
    public void ANoteOutsideTheRange_IsNamedInTheStatusLine()
    {
        var screen = Open(Guitar);
        var model = RollModel.Build(screen.Score, 0, 0);
        var notes = model.NotesInBar(0);
        int pitch = notes[0].Pitch;
        var above = new PitchRange(pitch - 12, pitch - 1);
        var below = new PitchRange(pitch + 1, pitch + 12);
        var one = new HashSet<SelectedItem> { notes[0].Item };
        var two = new HashSet<SelectedItem> { notes[0].Item, notes[1].Item };

        Assert.Equal($"{NoteNames.ToName(pitch)} is above the range of this track ({above.Words})", RollStatusWords.OutsideAmong(model, one, above));
        Assert.Equal($"{NoteNames.ToName(pitch)} is below the range of this track ({below.Words})", RollStatusWords.OutsideOf(notes[0], below));
        Assert.Equal($"2 of the chosen notes are outside the range of this track ({above.Words})", RollStatusWords.OutsideAmong(model, two, above));
        Assert.Equal("", RollStatusWords.OutsideAmong(model, two, new PitchRange(pitch, pitch)));
        Assert.Equal("Red.   2 notes selected", RollStatusWords.Idle("", 2, "Wheel hint", "Red."));
    }

    [Fact]
    public void ANoteThatALaterBarRepeats_IsCountedOnceInTheStatusLine()
    {
        var score = TestSongs.FromAlphaTex(":4 3.6 r r r | r r r r |");
        score.Tracks[0].Staves[0].Bars[1].SimileMark = AlphaTab.Model.SimileMark.Simple;
        var model = RollModel.Build(score, 0, 0);
        var note = Assert.Single(model.NotesInBar(0));
        var range = new PitchRange(note.Pitch + 1, note.Pitch + 12);

        Assert.Single(model.NotesInBar(1));
        Assert.Equal(RollStatusWords.OutsideOf(note, range), RollStatusWords.OutsideAmong(model, new HashSet<SelectedItem> { note.Item }, range));
    }

    [Fact]
    public void TheApp_SaysWhyANoteIsRed_AndMarksScaleRowsWithLinesInAContrastTheme()
    {
        string viewModel = AppSource.File("ViewModels", "PianoRollViewModel.cs");
        string colours = AppSource.File("PianoRollColours.cs");

        Assert.Contains("RollStatusWords.OutsideOf(red,", viewModel);
        Assert.Contains("RollStatusWords.OutsideAmong(Model, chosen,", viewModel);
        Assert.Contains("ScaleRow = highlight,", colours);
        Assert.Contains("MarksScaleWithLines = true,", colours);
    }

    private static double Luminance(SKColor colour)
    {
        static double Channel(byte value)
        {
            double share = value / 255.0;
            return share <= 0.03928 ? share / 12.92 : Math.Pow((share + 0.055) / 1.055, 2.4);
        }

        return (0.2126 * Channel(colour.Red)) + (0.7152 * Channel(colour.Green)) + (0.0722 * Channel(colour.Blue));
    }

    private static double Contrast(SKColor first, SKColor second)
    {
        double lighter = Math.Max(Luminance(first), Luminance(second));
        double darker = Math.Min(Luminance(first), Luminance(second));
        return (lighter + 0.05) / (darker + 0.05);
    }
}
