using AlphaTab.Model;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Sheets;
using GuitarProWizard.Core.Validation;
using SkiaSharp;

namespace GuitarProWizard.Tests.Sheets;

public class SheetTests
{
    private const int Quarter = MeterGrid.QuarterTicks;
    private const int Eighth = Quarter / 2;

    private static MasterBar Meter(int numerator, int denominator) =>
        new() { TimeSignatureNumerator = numerator, TimeSignatureDenominator = denominator };

    private static List<Duration> Durations(List<NoteLength>? lengths) => lengths!.Select(length => length.Duration).ToList();

    [Fact]
    public void MeterGrid_SixteenthRestsOnFirstBeat_BecomeOneEighthRest()
    {
        var rests = MeterGrid.RestsFor(0, Eighth, Meter(4, 4));

        Assert.Equal([Duration.Eighth], Durations(rests));
    }

    [Fact]
    public void MeterGrid_RestsOnBeatsTwoAndThreeInFourFour_StayTwoQuarterRests()
    {
        Assert.Equal([Duration.Quarter, Duration.Quarter], Durations(MeterGrid.RestsFor(Quarter, 2 * Quarter, Meter(4, 4))));
        Assert.Equal([Duration.Half], Durations(MeterGrid.RestsFor(2 * Quarter, 2 * Quarter, Meter(4, 4))));
    }

    [Fact]
    public void MeterGrid_DottedQuarterRestInFourFour_SplitsToShowTheBeat()
    {
        Assert.Equal([Duration.Quarter, Duration.Eighth], Durations(MeterGrid.RestsFor(0, Quarter + Eighth, Meter(4, 4))));
    }

    [Fact]
    public void MeterGrid_SixEightBeatOfRests_BecomesDottedQuarterRest()
    {
        var rests = MeterGrid.RestsFor(0, 3 * Eighth, Meter(6, 8))!;

        Assert.Single(rests);
        Assert.Equal(Duration.Quarter, rests[0].Duration);
        Assert.Equal(1, rests[0].Dots);
    }

    [Fact]
    public void MeterGrid_SixEightRestsAcrossTheBeat_AreNotJoined()
    {
        Assert.Equal([Duration.Eighth, Duration.Eighth], Durations(MeterGrid.RestsFor(Eighth, 2 * Eighth, Meter(6, 8))));
    }

    [Fact]
    public void SheetCleaner_TwoSixteenthRests_BecomeOneEighthRest()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :16 r r 0.6 0.6 :4 0.6 0.6 0.6 |");

        SheetCleaner.Clean(score, new SheetSettings());

        var beats = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        Assert.Equal(6, beats.Count);
        Assert.True(beats[0].IsRest);
        Assert.Equal(Duration.Eighth, beats[0].Duration);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SheetCleaner_ASecondVoiceOfRests_DoesNotStopTheTidying(bool hideEmptyVoices)
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"A\" \\voice :16 0.6 r r r :4 0.6 0.6 0.6 | \\voice :4 r r r r |");

        SheetCleaner.Clean(score, new SheetSettings { HideEmptyVoices = hideEmptyVoices, CloseGaps = SheetGapLimit.Off });

        var beats = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        Assert.Equal([Duration.Sixteenth, Duration.Sixteenth, Duration.Eighth, Duration.Quarter, Duration.Quarter, Duration.Quarter],
            beats.Select(beat => beat.Duration).ToList());
    }

    [Fact]
    public void SheetCleaner_BarOfRests_BecomesOneWholeBarRest()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 r r r r | 0.6 0.6 0.6 0.6 |");

        SheetCleaner.Clean(score, new SheetSettings());

        var beats = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        Assert.Single(beats);
        Assert.True(beats[0].IsRest);
        Assert.Equal(Duration.Whole, beats[0].Duration);
    }

    [Theory]
    [InlineData(SheetGapLimit.Off, Duration.Sixteenth)]
    [InlineData(SheetGapLimit.ThirtySecond, Duration.Sixteenth)]
    [InlineData(SheetGapLimit.Sixteenth, Duration.Eighth)]
    public void SheetCleaner_GapAfterNote_IsClosedOnlyWithinTheLimit(SheetGapLimit limit, Duration expected)
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :16 0.6 r :8 0.6 :4 0.6 0.6 0.6 |");

        SheetCleaner.Clean(score, new SheetSettings { CloseGaps = limit });

        Assert.Equal(expected, score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Duration);
    }

    [Fact]
    public void SheetVerifier_TidiedCopy_MatchesThePart()
    {
        const string Song = "\\title \"T\" . :16 r r 0.6 0.6 :4 0.6 r r | :16 0.6 r :8 0.6 :4 0.6 0.6 0.6 |";
        var original = TestSongs.FromAlphaTex(Song);
        var copy = TestSongs.FromAlphaTex(Song);

        SheetCleaner.Clean(copy, new SheetSettings { CloseGaps = SheetGapLimit.Sixteenth });

        Assert.Equal("", SheetVerifier.Compare(original, copy, SheetGapLimit.Sixteenth));
    }

    [Fact]
    public void SheetCleaner_BarWithGraceNote_KeepsItsRestsAndNotes()
    {
        const string Song = "\\title \"T\" . :2 r :8 3.3{gr} 5.3 5.3 5.3 5.3 |";
        var original = TestSongs.FromAlphaTex(Song);
        var copy = TestSongs.FromAlphaTex(Song);

        SheetCleaner.Clean(copy, new SheetSettings());

        Assert.Equal("", SheetVerifier.Compare(original, copy, SheetGapLimit.Off));
        Assert.Equal(Duration.Half, copy.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Duration);
    }

    [Fact]
    public void SheetVerifier_LongerNoteWithGapsOff_Fails()
    {
        const string Song = "\\title \"T\" . :16 0.6 r :8 0.6 :4 0.6 0.6 0.6 |";
        var original = TestSongs.FromAlphaTex(Song);
        var copy = TestSongs.FromAlphaTex(Song);

        SheetCleaner.Clean(copy, new SheetSettings { CloseGaps = SheetGapLimit.Sixteenth });

        Assert.NotEqual("", SheetVerifier.Compare(original, copy, SheetGapLimit.Off));
    }

    [Theory]
    [InlineData(":4 0.6 2.6 3.6 r |", "4 notes in the part, 3 on the sheet")]
    [InlineData(":4 0.6 2.6 3.6 :8 5.6 r |", "a note in bar 1 of track 1 changed its length")]
    public void SheetVerifier_AMissingOrShorterNote_IsNamed(string copySong, string expected)
    {
        var original = TestSongs.FromAlphaTex(":4 0.6 2.6 3.6 5.6 |");

        Assert.Equal(expected, SheetVerifier.Compare(original, TestSongs.FromAlphaTex(copySong), SheetGapLimit.Off));
    }

    [Fact]
    public void SheetVerifier_AnotherTimeSignature_IsNamed()
    {
        const string Song = ":4 0.6 2.6 3.6 5.6 |";
        var copy = TestSongs.FromAlphaTex(Song);
        copy.MasterBars[0].TimeSignatureNumerator = 3;

        Assert.Equal("the time signature of bar 1 changed", SheetVerifier.Compare(TestSongs.FromAlphaTex(Song), copy, SheetGapLimit.Off));
    }

    [Fact]
    public void SheetVerifier_ChangedFret_Fails()
    {
        const string Song = "\\title \"T\" . :4 0.6 2.6 3.6 5.6 |";
        var original = TestSongs.FromAlphaTex(Song);
        var copy = TestSongs.FromAlphaTex(Song);
        copy.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[1].Notes[0].Fret = 4;

        Assert.NotEqual("", SheetVerifier.Compare(original, copy, SheetGapLimit.Off));
    }

    [Fact]
    public void PagePlanner_Lines_AreNeverCutAndFullPagesAreSpread()
    {
        var pages = PagePlanner.Plan([100, 100, 100], 250, 250, 20);

        Assert.Equal(2, pages.Count);
        Assert.Equal([0, 1], pages[0].Select(placement => placement.Piece));
        Assert.Equal(120, pages[0][1].Top);
        Assert.Equal(0, pages[1][0].Top);
    }

    [Fact]
    public void PagePlanner_LineTallerThanAPage_IsShrunkToFit()
    {
        var pages = PagePlanner.Plan([500], 250, 250, 20);

        Assert.Equal(0.5, pages[0][0].Scale);
    }

    [Fact]
    public void PagePlanner_TallLineAfterSmallPiece_IsShrunkOnTheSamePage()
    {
        var pages = PagePlanner.Plan([20, 500], 250, 250, 20);

        Assert.Single(pages);
        Assert.Equal(20, pages[0][1].Top);
        Assert.Equal(230.0 / 500, pages[0][1].Scale, 6);
    }

    [Fact]
    public void PagePlanner_LineSlightlyTooTallForAMostlyEmptyPage_IsShrunkThere()
    {
        var pages = PagePlanner.Plan([100, 200], 250, 250, 20);

        Assert.Single(pages);
        Assert.Equal(0.75, pages[0][1].Scale, 6);
    }

    [Fact]
    public void PagePlanner_LineTooTallForAHalfUsedPage_StartsANewPage()
    {
        var pages = PagePlanner.Plan([150, 200], 250, 250, 20);

        Assert.Equal(2, pages.Count);
        Assert.Equal(1, pages[1][0].Scale);
    }

    [Fact]
    public void PagePlanner_TallLineOnHalfFullPage_StartsANewPage()
    {
        var pages = PagePlanner.Plan([125, 500], 250, 250, 20);

        Assert.Equal(2, pages.Count);
        Assert.Equal(0.5, pages[1][0].Scale);
    }

    [Fact]
    public void SheetWriter_SamePartTwice_GivesTheSameCheckedPdf()
    {
        var part = TestSongs.FromAlphaTex("\\title \"Riff\" . :8 0.6 0.6 3.6 0.6 5.6 0.6 3.6 r | :4 r r r r | :4 0.6 2.6 3.6 r |");
        byte[] bytes = GuitarProWriter.ToBytes(part);
        var heading = new SheetHeading("Riff", "Part 1 of 1 · bars 1-3", "Key E/C#m");

        var first = SheetWriter.Make(bytes, heading, new SheetSettings());
        var second = SheetWriter.Make(bytes, heading, new SheetSettings());

        Assert.Equal(first.Bytes, second.Bytes);
        Assert.Equal("", OutputValidator.CheckPdf(first.Bytes, first.PageCount));
        Assert.NotEqual("", OutputValidator.CheckPdf(first.Bytes, first.PageCount + 1));
    }

    private const float PointsPerMillimetre = 72f / 25.4f;

    /// <summary>No ink in the side margins of a 72 dpi page picture, from the top down to the given row.</summary>
    private static void AssertSideMarginsWhite(byte[] png, float untilRow)
    {
        using var bitmap = SKBitmap.Decode(png);
        int marginPixels = (int)(15 * PointsPerMillimetre) - 1;
        for (int y = 0; y < (int)untilRow; y++)
        {
            for (int x = 0; x < marginPixels; x++)
            {
                Assert.Equal(SKColors.White, bitmap.GetPixel(x, y));
                Assert.Equal(SKColors.White, bitmap.GetPixel(bitmap.Width - 1 - x, y));
            }
        }
    }

    /// <summary>A sheet of about three pages (a dense band, so the music needs them) with the given heading.</summary>
    private static byte[] PreviewOfLongSheet(SheetHeading heading, PaperSize paper, int pageIndex)
    {
        var sheet = new SheetSettings();
        var drawing = SheetWriter.Draw(GuitarProWriter.ToBytes(DenseBand(3, 12)), sheet);
        double scale = SheetWriter.DrawingScale(sheet);
        Assert.True(SheetPdfWriter.Write(drawing, heading, paper, scale).PageCount > pageIndex, "the test sheet needs more pages");
        return SheetPdfWriter.PreviewPage(drawing, heading, paper, scale, pageIndex, 72);
    }

    [Fact]
    public void SheetPdfWriter_LongTitle_OnLaterPages_IsCutInsideThePageMargins()
    {
        string title = string.Join(" ", Enumerable.Repeat("a very long song title that goes on and on", 4));

        byte[] png = PreviewOfLongSheet(new SheetHeading(title, "Part 1 of 1 · bars 1-12", ""), PaperSize.A4, 1);

        AssertSideMarginsWhite(png, 12 * PointsPerMillimetre + 12);
    }

    [Fact]
    public void SheetPdfWriter_BreakAtAnEmoji_NeverSplitsItsTwoCharacters()
    {
        string emoji = char.ConvertFromUtf32(0x1F3B8);
        // One word wider than the page, with emoji all along it, so a cut falls on or next to one of them.
        string title = string.Concat(Enumerable.Repeat("ab" + emoji, 120));

        var layout = SheetPdfWriter.LayOutTitle(title, PaperSize.A4);

        Assert.All(layout.Lines, line => Assert.True(IsWellFormed(line), $"'{line}' has half an emoji"));
    }

    private static bool IsWellFormed(string text)
    {
        for (int index = 0; index < text.Length; index++)
        {
            if (char.IsHighSurrogate(text[index]) && (index + 1 >= text.Length || !char.IsLowSurrogate(text[index + 1])))
            {
                return false;
            }

            if (char.IsLowSurrogate(text[index]) && (index == 0 || !char.IsHighSurrogate(text[index - 1])))
            {
                return false;
            }
        }

        return true;
    }

    [Fact]
    public void SheetPdfWriter_LongTitle_IsDrawnInsideThePageMarginsOnAtMostTwoLines()
    {
        string title = "A very long song title that goes on and on to see how the sheet heading and the file names cope with it (Live, Remastered 2011) [tab by someone]";
        Assert.InRange(title.Length, 130, 160);
        var part = TestSongs.FromAlphaTex("\\title \"T\" . :4 0.6 2.6 3.6 0.6 |");
        var drawing = SheetWriter.Draw(GuitarProWriter.ToBytes(part), new SheetSettings());
        var sheet = new SheetSettings();

        byte[] png = SheetPdfWriter.PreviewPage(drawing, new SheetHeading(title, "", ""), PaperSize.A4, SheetWriter.DrawingScale(sheet), 0, 72);

        AssertSideMarginsWhite(png, 12 * PointsPerMillimetre + 2 * 16 * 1.35f);
        Assert.InRange(SheetPdfWriter.LayOutTitle(title, PaperSize.A4).Lines.Count, 1, 2);
    }

    [Fact]
    public void SheetPdfWriter_ShortTitle_StaysOnOneLineAtFullSize()
    {
        var layout = SheetPdfWriter.LayOutTitle("Riff", PaperSize.A4);

        Assert.Equal(["Riff"], layout.Lines);
        Assert.Equal(16, layout.Size);
    }

    [Fact]
    public void SheetPdfWriter_TitleTooLongForTwoLines_IsCutWithDotsAndStillFits()
    {
        string title = string.Join(" ", Enumerable.Repeat("endless", 80));

        var layout = SheetPdfWriter.LayOutTitle(title, PaperSize.Letter);

        Assert.Equal(2, layout.Lines.Count);
        Assert.EndsWith("…", layout.Lines[1]);
        Assert.Equal(11, layout.Size);
        AssertSideMarginsWhite(PreviewOfLongSheet(new SheetHeading(title, "", ""), PaperSize.Letter, 0), 12 * PointsPerMillimetre + 2 * 11 * 1.35f);
    }

    [Fact]
    public void SheetPdfWriter_TitleWithoutSpaces_IsBrokenCutAndStillFits()
    {
        string title = new('W', 300);

        var layout = SheetPdfWriter.LayOutTitle(title, PaperSize.A4);

        Assert.Equal(2, layout.Lines.Count);
        Assert.EndsWith("…", layout.Lines[1]);
        AssertSideMarginsWhite(PreviewOfLongSheet(new SheetHeading(title, "", ""), PaperSize.A4, 0), 12 * PointsPerMillimetre + 2 * 11 * 1.35f);
    }

    [Fact]
    public void SheetRenderer_DrumTrack_UsesTheNeutralClef()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"Drums\" \\instrument percussion :4 36 38 36 38 | 36 38 36 38 |");

        SheetRenderer.Draw(score, new SheetSettings(), 800);

        var drumBars = score.Tracks.SelectMany(track => track.Staves).Where(staff => staff.IsPercussion).SelectMany(staff => staff.Bars).ToList();
        Assert.NotEmpty(drumBars);
        Assert.All(drumBars, bar => Assert.Equal(Clef.Neutral, bar.Clef));
    }

    [Fact]
    public void SheetWriter_SectionsInOneLine_AreLabelledAtTheirBars()
    {
        var part = TestSongs.FromAlphaTex("\\title \"Riff\" . \\section \"Intro\" :4 0.6 0.6 0.6 0.6 | \\section \"Verse\" 3.6 3.6 3.6 3.6 |");
        var sheet = new SheetSettings { BarsPerLine = 4 };

        var drawing = SheetWriter.Draw(GuitarProWriter.ToBytes(part), sheet);

        var labels = drawing.Pieces.Single(piece => piece.FirstBar == 0).Labels;
        Assert.Equal(["Intro", "Verse"], labels.Select(label => label.Text));
        Assert.True(labels[1].X > labels[0].X + 50, "the second name should stand above the second bar");
    }

    [Fact]
    public void SheetWriter_SongBarsGiven_EachLineCarriesTheSongsNumberOfItsFirstBar()
    {
        var part = TestSongs.FromAlphaTex("\\title \"Riff\" . :4 0.6 0.6 0.6 0.6 | 3.6 3.6 3.6 3.6 | 5.6 5.6 5.6 5.6 |");
        var sheet = new SheetSettings { BarsPerLine = 1, FitTwoBarsPerLine = false };
        int[] songBars = [31, 33, 40];

        var drawing = SheetWriter.Draw(GuitarProWriter.ToBytes(part), sheet, songBars: songBars);

        var lines = drawing.Pieces.Where(piece => piece.FirstBar != SheetRenderer.NoBar).ToList();
        Assert.Equal([31, 33, 40], lines.Select(piece => piece.SongBar));
    }

    [Fact]
    public void SheetWriter_NoSongBars_LinesKeepNoNumberOfTheirOwn()
    {
        var part = TestSongs.FromAlphaTex("\\title \"Riff\" . :4 0.6 0.6 0.6 0.6 | 3.6 3.6 3.6 3.6 |");

        var drawing = SheetWriter.Draw(GuitarProWriter.ToBytes(part), new SheetSettings());

        Assert.All(drawing.Pieces, piece => Assert.Equal(0, piece.SongBar));
    }

    /// <summary>Drop D: a tuning other than standard, so alphaTab lists it above the first line of music.</summary>
    private const string DropDTuning = "\\tuning E4 B3 G3 D3 A2 D2 ";

    /// <summary>A band where every track plays 16th notes in every bar (alphaTab spaces all staves by the busiest one).</summary>
    private static Score DenseBand(int trackCount, int barCount, string tuning = "")
    {
        const int NotesPerBar = 16;
        string bar = ":16 " + string.Join(" ", Enumerable.Range(0, NotesPerBar).Select(note => $"{note % 12}.{1 + note % 6}")) + " | ";
        var tracks = Enumerable.Range(1, trackCount).Select(track => $"\\track \"Gtr {track}\" " + tuning + string.Concat(Enumerable.Repeat(bar, barCount)));
        return TestSongs.FromAlphaTex(string.Join(" ", tracks));
    }

    /// <summary>How many bars each line of music holds, top to bottom.</summary>
    private static List<int> BarsPerLine(SheetDrawing drawing, int barCount)
    {
        var lineStarts = drawing.Pieces.Select(piece => piece.FirstBar).Where(bar => bar != SheetRenderer.NoBar).Distinct().ToList();
        return lineStarts.Zip(lineStarts.Skip(1).Append(barCount), (start, next) => next - start).ToList();
    }

    [Fact]
    public void SheetWriter_FitTwoBarsPerLine_DrawsADenseBandSmallerWithTwoBarsOnEveryLine()
    {
        const int Bars = 6;
        byte[] part = GuitarProWriter.ToBytes(DenseBand(3, Bars));

        var normal = SheetWriter.Draw(part, new SheetSettings { FitTwoBarsPerLine = false });
        var fitted = SheetWriter.Draw(part, new SheetSettings { FitTwoBarsPerLine = true });

        Assert.Contains(1, BarsPerLine(normal, Bars).SkipLast(1));
        Assert.Equal(1, normal.MusicSize);
        Assert.True(fitted.MusicSize < 1, "the music should be drawn smaller");
        Assert.All(BarsPerLine(fitted, Bars).SkipLast(1), bars => Assert.True(bars >= 2, $"a line holds {bars} bar"));
    }

    [Fact]
    public void SheetWriter_FitTwoBarsPerLine_KeepsTheTuningAtTheNormalSize()
    {
        const int Bars = 6;
        byte[] part = GuitarProWriter.ToBytes(DenseBand(3, Bars, DropDTuning));

        var normal = SheetWriter.Draw(part, new SheetSettings { FitTwoBarsPerLine = false });
        var fitted = SheetWriter.Draw(part, new SheetSettings { FitTwoBarsPerLine = true });

        var normalHeader = normal.Pieces.TakeWhile(piece => piece.FirstBar == SheetRenderer.NoBar).ToList();
        var fittedHeader = fitted.Pieces.TakeWhile(piece => piece.FirstBar == SheetRenderer.NoBar).ToList();
        var fittedMusic = fitted.Pieces.Skip(fittedHeader.Count).ToList();
        Assert.NotEmpty(fittedHeader);
        // The normal drawing's tuning list (the smaller drawing's own list is laid out wider than the page).
        Assert.Equal(normalHeader.Select(piece => (piece.Width, piece.Height)), fittedHeader.Select(piece => (piece.Width, piece.Height)));
        Assert.All(fittedHeader, piece => Assert.Equal(1, piece.Size));
        Assert.True(fitted.MusicSize < 1, "the music should be drawn smaller");
        Assert.All(fittedMusic, piece => Assert.Equal(fitted.MusicSize, piece.Size));
        Assert.DoesNotContain(fittedMusic, piece => piece.FirstBar == SheetRenderer.NoBar);
    }

    [Fact]
    public void SheetWriter_FitTwoBarsPerLineWithFixedBarsPerLine_KeepsTheNoteSize()
    {
        byte[] part = GuitarProWriter.ToBytes(DenseBand(3, 4));

        var drawing = SheetWriter.Draw(part, new SheetSettings { FitTwoBarsPerLine = true, BarsPerLine = 1 });

        Assert.Equal(1, drawing.MusicSize);
    }

    [Theory]
    [InlineData(0, 1.0)]
    // 0.85 of Large is a 7.2 mm staff, never below the 7.0 mm of Normal.
    [InlineData(4, 0.85)]
    public void SheetWriter_LargeNotes_OfADensePart_NeverGetSmallerThanNormalNotes(int barsPerLine, double smallestSize)
    {
        byte[] part = GuitarProWriter.ToBytes(DenseBand(3, 8));
        var large = new SheetSettings { NoteSize = SheetNoteSize.Large, BarsPerLine = barsPerLine };
        var normal = new SheetSettings { BarsPerLine = barsPerLine };

        var largeDrawing = SheetWriter.Draw(part, large);
        var normalDrawing = SheetWriter.Draw(part, normal);

        Assert.True(largeDrawing.MusicSize >= smallestSize, $"Large was drawn at {largeDrawing.MusicSize}");
        Assert.True(SheetWriter.DrawingScale(large) * largeDrawing.MusicSize >= SheetWriter.DrawingScale(normal) * normalDrawing.MusicSize);
    }

    [Fact]
    public void SheetWriter_FitTwoBarsPerLineOnALightPart_GivesTheSamePdf()
    {
        var part = TestSongs.FromAlphaTex("\\title \"Riff\" . :8 0.6 0.6 3.6 0.6 5.6 0.6 3.6 r | :4 r r r r | :4 0.6 2.6 3.6 r | 0.6 0.6 0.6 0.6 |");
        byte[] bytes = GuitarProWriter.ToBytes(part);
        var heading = new SheetHeading("Riff", "Part 1 of 1 · bars 1-4", "Key E/C#m");

        var plain = SheetWriter.Make(bytes, heading, new SheetSettings { FitTwoBarsPerLine = false });
        var fitted = SheetWriter.Make(bytes, heading, new SheetSettings { FitTwoBarsPerLine = true });

        Assert.Equal(plain.Bytes, fitted.Bytes);
    }

    [Fact]
    public void SheetWriter_GraceNotesAtTheSameMomentInTwoTracks_AreDrawn()
    {
        // One grace note in track A and two in track B, both before beat 1 (alphaTab gave both groups one name).
        var part = TestSongs.FromAlphaTex("\\track \"A\" :16 3.3 :4 5.3 5.3 5.3 5.3 | \\track \"B\" :16 3.3 2.3 :4 5.3 5.3 5.3 5.3 |");
        part.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].GraceType = GraceType.BeforeBeat;
        foreach (var beat in part.Tracks[1].Staves[0].Bars[0].Voices[0].Beats.Take(2))
        {
            beat.GraceType = GraceType.BeforeBeat;
        }

        part.Finish(GuitarProWizard.Core.Loading.ScoreReader.CreateAlphaTabSettings());

        var drawing = SheetWriter.Draw(GuitarProWriter.ToBytes(part), new SheetSettings());

        Assert.NotEmpty(drawing.Pieces);
    }

    [Fact]
    public void SheetWriter_FamiliesFromTheSong_DecideTabEvenWithoutLyrics()
    {
        // A singer stored with a guitar sound; the part lost its lyrics, so on its own it looks like a guitar.
        byte[] part = GuitarProWriter.ToBytes(TestSongs.FromAlphaTex("\\track \"Timo\" :4 0.3 2.3 3.3 2.3 |"));
        var asGuitar = GuitarProWizard.Core.Loading.ScoreReader.Load(part);
        var asSinger = GuitarProWizard.Core.Loading.ScoreReader.Load(part);

        SheetWriter.Draw(part, new SheetSettings(), asGuitar);
        SheetWriter.Draw(part, new SheetSettings(), asSinger, [GuitarProWizard.Core.Music.InstrumentFamily.Vocals]);

        Assert.True(asGuitar.Tracks[0].Staves[0].ShowTablature);
        Assert.False(asSinger.Tracks[0].Staves[0].ShowTablature);
        Assert.Equal("Voc.", asSinger.Tracks[0].ShortName);
    }

    [Fact]
    public void SheetWriter_AUkulelePartWithWords_PrintsItsTab_AndIsNoSinger()
    {
        byte[] part = GuitarProWriter.ToBytes(TestSongs.FromAlphaTex("\\track \"Ukulele\" \\instrument 24 \\lyrics \"Ev-ery night I dream\" :4 0.1 2.1 3.1 5.1 | 3.1 2.1 0.1 r |"));
        var printed = GuitarProWizard.Core.Loading.ScoreReader.Load(part);

        SheetWriter.Draw(part, new SheetSettings(), printed);

        Assert.True(printed.Tracks[0].Staves[0].ShowTablature);
        Assert.DoesNotContain("Voc.", printed.Tracks[0].ShortName);
    }

    [Fact]
    public void SheetSettings_StartWithFitTwoBarsPerLineOn()
    {
        Assert.True(new SheetSettings().FitTwoBarsPerLine);
        Assert.True(new WizardSettings().Sheets.FitTwoBarsPerLine);
    }

    [Fact]
    public void SheetPresets_StartWithFitTwoBarsPerLineOn()
    {
        var sheetPresets = BuiltInPresets.Names.Select(BuiltInPresets.Create).Where(settings => settings.Sheets.MakeSheets).ToList();

        Assert.NotEmpty(sheetPresets);
        Assert.All(sheetPresets, settings => Assert.True(settings.Sheets.FitTwoBarsPerLine, settings.PresetName));
    }

    [Fact]
    public void SheetWriter_DefaultSettings_PutAtLeastTwoBarsOnEveryLineOfABusyPart()
    {
        const int Bars = 24;
        byte[] part = GuitarProWriter.ToBytes(DenseBand(3, Bars));

        var byDefault = SheetWriter.Draw(part, new SheetSettings());
        var boxOff = SheetWriter.Draw(part, new SheetSettings { FitTwoBarsPerLine = false });

        Assert.Contains(1, BarsPerLine(boxOff, Bars).SkipLast(1));
        Assert.All(BarsPerLine(byDefault, Bars).SkipLast(1), bars => Assert.True(bars >= 2, $"a line holds {bars} bar"));

        var heading = new SheetHeading("Band", "Part 1 of 1", "Key E/C#m");
        var pagesByDefault = SheetWriter.Make(part, heading, new SheetSettings()).PageCount;
        var pagesWithBoxOff = SheetWriter.Make(part, heading, new SheetSettings { FitTwoBarsPerLine = false }).PageCount;
        Assert.True(pagesByDefault <= pagesWithBoxOff, $"{pagesByDefault} pages by default, {pagesWithBoxOff} with the box off");
    }

    [Fact]
    public void Settings_WithoutSheetSection_LoadSheetDefaults()
    {
        var settings = System.Text.Json.JsonSerializer.Deserialize<WizardSettings>("{\"FormatVersion\":1}")!;

        Assert.False(settings.Sheets.MakeSheets);
        Assert.True(settings.Sheets.TidyRests);
        Assert.True(settings.Sheets.FitTwoBarsPerLine);
        Assert.True(settings.HasAllParts() || settings.Input.InputFolder == "");
    }

    private const string TunedBar = "\\tuning E4 B3 G3 D3 A2 E2 :4 3.6 5.6 3.6 5.6 |";

    private static List<string> PrintedShortNames(Score score)
    {
        SheetRenderer.Draw(score, new SheetSettings(), 1200);
        return score.Tracks.Select(track => track.ShortName).ToList();
    }

    [Fact]
    public void SheetRenderer_WindTracks_AreCalledByTheirOwnNames_AndGuitarsAreNumbered()
    {
        var score = TestSongs.FromAlphaTex(
            $"\\track \"Alto Sax 1\" \\instrument 65 {TunedBar} \\track \"Tenor Sax\" \\instrument 66 {TunedBar} \\track \"Trumpet 1\" \\instrument 56 {TunedBar} "
            + $"\\track \"Rhythm\" \\instrument 25 {TunedBar} \\track \"Lead\" \\instrument 25 {TunedBar}");

        Assert.Equal(["Alto Sax 1", "Tenor Sax", "Trumpet 1", "Gtr. 1", "Gtr. 2"], PrintedShortNames(score));
    }

    [Fact]
    public void SheetRenderer_WindTracksThatWouldShareAShortName_OrHaveNone_AreNumbered()
    {
        var score = TestSongs.FromAlphaTex(
            $"\\track \"Alto Saxophone 1\" \\instrument 65 {TunedBar} \\track \"Alto Saxophone 2\" \\instrument 65 {TunedBar} "
            + $"\\track \"Horn\" \\instrument 60 {TunedBar}");
        score.Tracks[2].Name = "";

        Assert.Equal(["Wind 1", "Wind 2", "Wind 3"], PrintedShortNames(score));
    }

    /// <summary>One guitar with 16th notes on fret 12 in every bar: wide numbers close together.</summary>
    private static byte[] FastHighFrets(int barCount)
    {
        string bar = ":16 " + string.Join(" ", Enumerable.Repeat("12.1", 16)) + " | ";
        return GuitarProWriter.ToBytes(TestSongs.FromAlphaTex("\\title \"Fast\" . " + string.Concat(Enumerable.Repeat(bar, barCount))));
    }

    [Fact]
    public void SheetWriter_FourFastBarsOnALine_AreDrawnSmaller()
    {
        var drawing = SheetWriter.Draw(FastHighFrets(4), new SheetSettings { BarsPerLine = 4 });

        Assert.True(drawing.MusicSize < 1, "the music should be drawn smaller");
    }

    [Fact]
    public void SheetWriter_LinesStillTooFull_GetFewerBars_AndEveryGroupStartsALine()
    {
        const int Bars = 12;
        byte[] part = FastHighFrets(Bars);
        var copy = GuitarProWizard.Core.Loading.ScoreReader.Load(part);

        var drawing = SheetWriter.Draw(part, new SheetSettings { BarsPerLine = 8 }, copy);

        Assert.Equal(0.65, drawing.MusicSize);
        Assert.True(BarsPerLine(drawing, Bars)[0] < 8, "the first line should hold fewer than 8 bars");
        Assert.Contains(8, drawing.Pieces.Select(piece => piece.FirstBar));
        Assert.All(copy.Tracks, track => Assert.Null(track.LineBreaks));
    }

    [Fact]
    public void SheetWriter_CalmBarsWithFixedBarsPerLine_AreDrawnAsBefore()
    {
        byte[] part = GuitarProWriter.ToBytes(TestSongs.FromAlphaTex(string.Concat(Enumerable.Repeat(":4 0.6 2.6 3.6 5.6 | ", 8))));
        var sheet = new SheetSettings { BarsPerLine = 4 };

        var drawing = SheetWriter.Draw(part, sheet);

        Assert.Equal(1, drawing.MusicSize);
        Assert.Equal([4, 4], BarsPerLine(drawing, 8));
        Assert.Equal(SheetPictures.Of(SheetPictures.Draw(GuitarProWizard.Core.Loading.ScoreReader.Load(part), sheet)), SheetPictures.Of(drawing));
    }
}
