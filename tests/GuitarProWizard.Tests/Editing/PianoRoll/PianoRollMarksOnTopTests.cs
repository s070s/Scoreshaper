using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using SkiaSharp;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>The endings on the roll's ruler, the letters of a pick scrape and the hatching of two notes of one pitch.</summary>
public sealed class PianoRollMarksOnTopTests
{
    private const string Header = "\\title \"T\" . ";
    private const string SixBars = Header + ":1 3.6 | 3.6 | 3.6 | 3.6 | 3.6 | 3.6 |";
    private const string OneNote = Header + ":4 3.5 r r 5.5 |";

    private static Score SongWithEndings(params (int Bar, int Numbers)[] endings)
    {
        var score = TestSongs.FromAlphaTex(SixBars);
        foreach (var (bar, numbers) in endings)
        {
            score.MasterBars[bar].AlternateEndings = numbers;
        }

        return score;
    }

    [Fact]
    public void Endings_AreTheRunsOfBarsWithTheSameNumbers_AndASongWithoutHasNone()
    {
        // Ending 1 on two bars, then ending 2, then an ending with two numbers up to the end of the song.
        var score = SongWithEndings((1, 1), (2, 1), (3, 2), (5, 3));

        Assert.Equal([(1, 2, "1."), (3, 3, "2."), (5, 5, "1. 2.")], RollRulerMarks.From(score).Endings);
        Assert.Empty(RollRulerMarks.From(SongWithEndings()).Endings);
    }

    [Fact]
    public void AnEndingsText_IsLeftOut_WhenItWouldRunPastItsFirstBar()
    {
        var score = SongWithEndings((3, 1), (4, 2));
        var model = RollModel.Build(score, 0, 0);
        var view = new RollViewport { Width = 848, Height = 424 };
        view.FitTo([.. model.NotesInBar(0)], model.Time);
        var marks = RollRulerMarks.From(score);

        var wide = marks.PlaceEndings(view, model.Time, words => 1);
        var narrow = marks.PlaceEndings(view, model.Time, words => 10_000);

        Assert.Equal(["1.", "2."], wide.Select(ending => ending.Text));
        Assert.Equal(["", ""], narrow.Select(ending => ending.Text));
        Assert.Equal(view.XOf(model.Time.BarStart(3)), wide[0].Left);
        Assert.Equal(view.XOf(model.Time.BarEnd(3)), wide[0].Right);
    }

    [Theory]
    [InlineData(SlideOutType.PickSlideUp, "PS\u2191")]
    [InlineData(SlideOutType.PickSlideDown, "PS\u2193")]
    public void APickScrape_HasItsLetters_AndNoStrokeAfterTheNote(SlideOutType kind, string letters)
    {
        var plain = TestSongs.FromAlphaTex(OneNote);
        var scraped = TestSongs.FromAlphaTex(OneNote);
        var note = scraped.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0];
        note.SlideOutType = kind;
        var model = RollModel.Build(scraped, 0, 0);
        var view = new RollViewport { Width = 848, Height = 424 };
        view.FitTo([.. model.NotesInBar(0)], model.Time);
        view.RowHeight = 20;
        var rollNote = model.NotesInBar(0)[0];

        using var without = Render(RollModel.Build(plain, 0, 0), view);
        using var drawn = Render(model, view);

        Assert.Equal([letters], RollMarks.LettersOf(rollNote.Marks));
        int end = (int)view.XOf(rollNote.Start + rollNote.SoundTicks);
        int top = (int)view.YOf(rollNote.Pitch);
        var changed = Enumerable.Range(end + 2, 5).SelectMany(x => Enumerable.Range(top + 2, 16).Where(y => without.GetPixel(x, y) != drawn.GetPixel(x, y)));
        Assert.Empty(changed);
    }

    private static SKBitmap Render(RollModel model, RollViewport view) =>
        RollPainter.Render(new RollPaintInput(model, view, RollColours.Light, new HashSet<SelectedItem>(), 0, RollRulerMarks.None));

    // Both notes of one pitch are written on two strings of one beat.
    private static RollModel Model(string bar) => RollModel.Build(TestSongs.FromAlphaTex(Header + bar), 0, 0);

    [Fact]
    public void TwoNotesOfOnePitchAndStart_OverlapOverTheirWholeLength()
    {
        // The open high E string and fret 5 on the B string.
        var overlap = Assert.Single(RollOverlaps.Among(Model(":4 (0.1 5.2) r r r |").NotesInBar(0)));

        Assert.Equal((0L, 960L), (overlap.FromTick, overlap.ToTick));
    }

    [Theory]
    [InlineData(":4 0.1 5.2 r r |")]
    [InlineData(":4 (0.1 6.2) r r r |")]
    public void NotesThatOnlyTouch_OrDifferInPitch_DoNotOverlap(string bar)
    {
        Assert.Empty(RollOverlaps.Among(Model(bar).NotesInBar(0)));
    }

    [Fact]
    public void ThePointer_FindsTwoNotesOnlyOnTheDoubledNote()
    {
        var model = Model(":4 (0.1 5.2) 3.2 r r |");
        int doubled = model.NotesInBar(0)[0].Pitch;

        Assert.True(RollOverlaps.IsAt(model, 100, doubled));
        Assert.False(RollOverlaps.IsAt(model, 1000, doubled));
        Assert.False(RollOverlaps.IsAt(model, 100, doubled - 2));
    }

    [Fact]
    public void TheNotesOnTop_AreHatched_AndTheStatusLineSaysSo()
    {
        var model = Model(":4 (0.1 5.2) r r r |");
        var single = Model(":4 0.1 r r r |");
        var view = new RollViewport { Width = 848, Height = 424 };
        view.FitTo([.. model.NotesInBar(0)], model.Time);
        view.RowHeight = 20;
        var note = model.NotesInBar(0)[0];

        using var one = Render(single, view);
        using var two = Render(model, view);

        // Away from the fret number at the start of the bar.
        int left = (int)view.XOf(note.Start + (note.SoundTicks / 2));
        int top = (int)view.YOf(note.Pitch) + 3;
        var changed = Enumerable.Range(left, 40).SelectMany(x => Enumerable.Range(top, 14).Where(y => one.GetPixel(x, y) != two.GetPixel(x, y)));
        Assert.NotEmpty(changed);
        string hover = AppSource.Method(AppSource.File("ViewModels", "PianoRollViewModel.cs"), "public void HoverAt(");
        Assert.Contains("RollOverlaps.IsAt(model, hit.Tick, hit.Pitch)", hover);
    }
}
