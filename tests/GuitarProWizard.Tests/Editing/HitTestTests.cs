using System.Diagnostics;
using System.Text;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Sheets;
using SkiaSharp;
using Xunit.Abstractions;

namespace GuitarProWizard.Tests.Editing;

public class HitTestTests(ITestOutputHelper output)
{
    private const double PageWidth = 1200;

    // Guitar (chords and single notes), and with threeTracks also bass and drums, like a small band; barCount bars each.
    private static string Band(int barCount, bool threeTracks)
    {
        var text = new StringBuilder("\\title \"Hit\" . \\track \"Guitar\" ");
        for (int bar = 0; bar < barCount; bar++)
        {
            text.Append(bar % 2 == 0 ? ":8 (0.6 2.5 2.4) 3.6 2.5 0.4 2.4 3.5 5.3 7.2 | " : ":8 3.6 3.6 2.5 0.4 2.4 3.5 5.3 7.2 | ");
        }

        if (threeTracks)
        {
            text.Append("\\track \"Bass\" \\instrument 33 \\tuning G2 D2 A1 E1 ");
            text.Append(string.Concat(Enumerable.Repeat(":4 0.4 3.4 2.3 0.3 | ", barCount)));
            text.Append("\\track \"Drums\" \\instrument percussion ");
            text.Append(string.Concat(Enumerable.Repeat(":8 36 42 38 42 36 42 38 42 | ", barCount)));
        }

        return text.ToString();
    }

    // Bar 1 holds notes, bar 2 rests only: a click in bar 2 at a note's height is on an empty spot of the same staff.
    private static string NotesThenRests(string staffSetup, string notes) =>
        $"\\title \"Hit\" . \\track \"T\" {staffSetup} {notes} | :4 r r r r |";

    /// <summary>Clicks every recorded note head's centre in every window of the song, at the scale; returns (clicks, right).</summary>
    private static (int Clicks, int Right) ClickEveryNoteHead(Score score, int[] tracks, double scale)
    {
        using var page = new EditorPage(score, tracks, EditorLayout.Page, PageWidth);
        int clicks = 0;
        int right = 0;
        for (int first = 0; first < score.MasterBars.Count; first += page.BarsPerStep)
        {
            var lines = page.DrawWindow(first);
            foreach (var spot in lines.SelectMany(line => line.Notes.Select(note => (line, note))))
            {
                double x = (spot.line.Left + spot.note.Box.X + (spot.note.Box.Width / 2)) * scale;
                double y = (spot.line.Top + spot.note.Box.Y + (spot.note.Box.Height / 2)) * scale;
                var hit = HitTest.Find(lines, x, y, scale);
                clicks++;
                right += hit?.Note == spot.note.Note && hit.Kind == spot.note.Kind ? 1 : 0;
            }
        }

        return (clicks, right);
    }

    [Theory]
    [InlineData(400, false, 1)]
    [InlineData(150, true, 1)]
    [InlineData(40, true, 2.5)]
    public void Find_EveryNoteHeadCentreGivesThatNote(int barCount, bool threeTracks, double scale)
    {
        var score = TestSongs.FromAlphaTex(Band(barCount, threeTracks));

        var (clicks, right) = ClickEveryNoteHead(score, threeTracks ? [0, 1, 2] : [0], scale);

        output.WriteLine($"{barCount} bars, {score.Tracks.Count} tracks, scale {scale}: {right} of {clicks} note heads right");
        Assert.True(clicks > 0);
        Assert.Equal(clicks, right);
    }

    [Fact]
    public void Find_EmptyTabLineGivesItsStringAndTheNearestBeat()
    {
        var score = TestSongs.FromAlphaTex(NotesThenRests("", ":4 3.6 0.5 2.4 5.3"));
        using var page = new EditorPage(score, [0], EditorLayout.Page, PageWidth);
        var line = page.DrawWindow(0)[0];
        var restBar = line.Staves.Single(staff => staff.Kind == StaffKind.Tab && staff.Bar.Index == 1);
        var restBeats = line.Beats.Where(spot => spot.Kind == StaffKind.Tab && spot.Beat.Voice.Bar.Index == 1).ToList();
        int stringCount = score.Tracks[0].Staves[0].Tuning.Count;

        foreach (var beat in restBeats)
        {
            for (int stringNumber = 1; stringNumber <= stringCount; stringNumber++)
            {
                double y = restBar.Box.Y + ((stringCount - stringNumber) * restBar.Box.Height / (stringCount - 1));
                var hit = HitTest.Find(line, beat.Box.X + (beat.Box.Width / 2), y + 0.4, 1);

                Assert.Equal((stringNumber, StaffKind.Tab, beat.Beat), (hit?.StringNumber, hit?.Kind, hit?.Beat));
                Assert.Null(hit?.Note);
            }
        }

        Assert.Equal(4, restBeats.Count);
    }

    [Theory]
    [InlineData("", ":4 3.6 0.5 2.4 5.3")]
    [InlineData("\\instrument 33 \\tuning G2 D2 A1 E1", ":4 0.4 3.4 2.3 0.3")]
    [InlineData("\\clef F4", ":4 3.6 0.5 2.4 5.3")]
    [InlineData("", ":4 1.2 3.2 0.1 3.1")]
    public void Find_EmptyStaffSpotGivesThePitchOfItsLineOrSpace(string staffSetup, string notes)
    {
        var score = TestSongs.FromAlphaTex(NotesThenRests(staffSetup, notes));
        using var page = new EditorPage(score, [0], EditorLayout.Page, PageWidth);
        var line = page.DrawWindow(0)[0];
        var restBeat = line.Beats.First(spot => spot.Kind == StaffKind.Standard && spot.Beat.Voice.Bar.Index == 1);
        var heads = line.Notes.Where(spot => spot.Kind == StaffKind.Standard).ToList();

        foreach (var head in heads)
        {
            var hit = HitTest.Find(line, restBeat.Box.X + (restBeat.Box.Width / 2), head.Box.Y + (head.Box.Height / 2), 1);

            Assert.Equal((int)head.Note.RealValue, hit?.Pitch);
            Assert.Equal(restBeat.Beat, hit?.Beat);
        }

        Assert.Equal(4, heads.Count);
    }

    [Fact]
    public void Find_StaffShiftedForDisplayStillGivesTheSoundingPitch()
    {
        // Like the bass in the sheet: bass clef, drawn an octave above the sound (DisplayTranspositionPitch -12).
        var score = TestSongs.FromAlphaTex(NotesThenRests("\\instrument 33 \\tuning G2 D2 A1 E1 \\clef F4", ":4 0.4 3.4 2.3 0.3"));
        score.Tracks[0].Staves[0].DisplayTranspositionPitch = -12;
        using var page = new EditorPage(score, [0], EditorLayout.Page, PageWidth);
        var line = page.DrawWindow(0)[0];
        var restBeat = line.Beats.First(spot => spot.Kind == StaffKind.Standard && spot.Beat.Voice.Bar.Index == 1);

        var pitches = line.Notes.Where(spot => spot.Kind == StaffKind.Standard)
            .Select(head => HitTest.Find(line, restBeat.Box.X + (restBeat.Box.Width / 2), head.Box.Y + (head.Box.Height / 2), 1)?.Pitch)
            .ToList();

        Assert.Equal(line.Notes.Where(spot => spot.Kind == StaffKind.Standard).Select(spot => (int?)spot.Note.RealValue), pitches);
    }

    [Fact]
    public void Find_KeySignatureSharpensItsLettersOnTheStaff()
    {
        // In D major a note on the F line is F sharp (66), a note on the E line stays E (64).
        var score = TestSongs.FromAlphaTex(NotesThenRests("", "\\ks D :4 2.1 0.1 2.1 3.2"));
        using var page = new EditorPage(score, [0], EditorLayout.Page, PageWidth);
        var line = page.DrawWindow(0)[0];
        var restBeat = line.Beats.First(spot => spot.Kind == StaffKind.Standard && spot.Beat.Voice.Bar.Index == 1);
        var heads = line.Notes.Where(spot => spot.Kind == StaffKind.Standard).Select(spot => (int?)spot.Note.RealValue).ToList();

        var pitches = line.Notes.Where(spot => spot.Kind == StaffKind.Standard)
            .Select(head => HitTest.Find(line, restBeat.Box.X + (restBeat.Box.Width / 2), head.Box.Y + (head.Box.Height / 2), 1)?.Pitch)
            .ToList();

        Assert.Equal(heads, pitches);
        Assert.Contains(66, pitches);
    }

    [Fact]
    public void Find_PointsOffTheMusicGiveNothing()
    {
        var score = TestSongs.FromAlphaTex(Band(8, threeTracks: false));
        using var page = new EditorPage(score, [0], EditorLayout.Page, PageWidth);
        var lines = page.DrawWindow(0);
        var line = lines[0];
        var staff = line.Staves.First(spot => spot.Kind == StaffKind.Standard);
        var lastBar = line.Bars[^1];
        double inBarX = line.Bars[0].Box.X + 20;

        Assert.Null(HitTest.Find(line, line.Bars[0].Box.X - 1, staff.Box.Y, 1));
        Assert.Null(HitTest.Find(line, lastBar.Box.X + lastBar.Box.Width + 1, staff.Box.Y, 1));
        Assert.Null(HitTest.Find(line, inBarX, staff.Box.Y - (10 * staff.Box.Height), 1));
        Assert.Null(HitTest.Find(lines, 10, -5, 1));
        Assert.Null(HitTest.Find(lines, 10, (lines[^1].Top + lines[^1].Height + 5), 1));
        Assert.NotNull(HitTest.Find(line, inBarX, staff.Box.Y, 1));
        Assert.NotNull(HitTest.Find(line, lastBar.Box.X + lastBar.Box.Width, staff.Box.Y, 1));
    }

    [Fact]
    public void Inside_GivesEveryBeatTouchedAndEveryNoteWithItsHeadCentreInTheRectangle()
    {
        var score = TestSongs.FromAlphaTex(Band(4, threeTracks: true));
        using var page = new EditorPage(score, [0, 1, 2], EditorLayout.Page, PageWidth);
        var line = page.DrawWindow(0)[0];
        var wholeLine = new SpotBox(0, 0, line.Width * 2, line.Height * 2);
        var firstBar = line.Bars[0].Box;

        var all = HitTest.Inside(line, wholeLine, 2);
        var barOnly = HitTest.Inside(line, new SpotBox(firstBar.X * 2, 0, firstBar.Width * 2 - 1, line.Height * 2), 2);

        Assert.Equal(line.Notes.Select(spot => spot.Note).Distinct().Count(), all.Notes.Count);
        Assert.Equal(line.Beats.Select(spot => spot.Beat).Distinct().Count(), all.Beats.Count);
        Assert.All(barOnly.Notes, note => Assert.Equal(0, note.Beat.Voice.Bar.Index));
        Assert.NotEmpty(barOnly.Notes);
        Assert.True(barOnly.Notes.Count < all.Notes.Count);
        Assert.Empty(HitTest.Inside(line, new SpotBox(line.Width * 4, 0, 5, 5), 2).Notes);
    }

    [Fact]
    public void Hit_PlaybackStartIsTheBeatsTimeInTheSong()
    {
        var score = TestSongs.FromAlphaTex(Band(4, threeTracks: false));
        using var page = new EditorPage(score, [0], EditorLayout.Page, PageWidth);
        var lines = page.DrawWindow(0);
        var spot = lines.SelectMany(line => line.Notes).First(note => note.Note.Beat.Voice.Bar.Index == 2 && note.Note.Beat.Index == 3);
        var line = lines.First(candidate => candidate.Notes.Contains(spot));

        var hit = HitTest.Find(line, spot.Box.X + (spot.Box.Width / 2), spot.Box.Y + (spot.Box.Height / 2), 1);

        Assert.Equal(score.MasterBars[2].Start + spot.Note.Beat.PlaybackStart, hit?.PlaybackStart);
        Assert.True(hit?.PlaybackStart > score.MasterBars[2].Start);
    }

    private const string FieldSong =
        "\\title \"Fields\" . \\tempo 100 \\track \"T\" \\capo 2 \\ts 3 4 \\ks D \\ro :4 3.6 0.5 2.4 | \\rc 2 :4 3.6 0.5 2.4 | \\ts 4 4 \\ks C :4 3.6 0.5 2.4 5.3 | :4 3.6 0.5 2.4 5.3 |";

    // Eb major in 3/4, a new tempo in bar 2, A major in bar 4, 6/8 in bar 6: four short lines.
    private const string WrappedSong =
        "\\title \"Fields\" . \\tempo 100 \\track \"T\" \\ts 3 4 \\ks Eb :4 3.6 0.5 2.4 | :4 3.6 0.5 2.4 | \\tempo 140 :4 3.6 0.5 2.4 | :4 3.6 0.5 2.4 | "
        + "\\ks A :4 3.6 0.5 2.4 | :4 3.6 0.5 2.4 | \\ts 6 8 :4 3.6 0.5 2.4 | :4 3.6 0.5 2.4 | :4 3.6 0.5 2.4 |";

    /// <summary>
    /// Dark pixels in the box. For marks on the staff only the four spaces between its lines are looked at (the staff
    /// lines themselves are dark in every box); the box starts at the top line, and the marks never reach the lines.
    /// </summary>
    private static int DarkPixelsIn(SKBitmap bitmap, SpotBox box, double scale, bool onStaff)
    {
        const int SpacesInStaff = 4;
        double spaceHeight = SheetRenderer.StaffHeight / SpacesInStaff;
        int dark = 0;
        for (int x = Math.Max(0, (int)(box.X * scale)); x < Math.Min(bitmap.Width, (int)((box.X + box.Width) * scale)); x++)
        {
            for (int y = Math.Max(0, (int)(box.Y * scale)); y < Math.Min(bitmap.Height, (int)((box.Y + box.Height) * scale)); y++)
            {
                double fromTop = (y / scale) - box.Y;
                bool inSpace = Math.Abs(((fromTop % spaceHeight) / spaceHeight) - 0.5) < 0.25 && fromTop < SheetRenderer.StaffHeight;
                dark += (!onStaff || inSpace) && bitmap.GetPixel(x, y).Red < 128 ? 1 : 0;
            }
        }

        return dark;
    }

    /// <summary>Checks every field of the song: a click in the middle of its box gives its kind and bar, and its box holds drawn pixels (the boxes were measured on pictures).</summary>
    private static List<(FieldKind Kind, int Bar)> CheckFields(string alphaTex, double width, bool bothTracks = false)
    {
        var score = TestSongs.FromAlphaTex(alphaTex);
        using var page = new EditorPage(score, bothTracks ? [0, 1] : [0], EditorLayout.Page, width);
        var lines = page.DrawWindow(0);
        const double Scale = 2;
        var found = new List<(FieldKind, int)>();
        foreach (var line in lines)
        {
            using var bitmap = EditorPage.ToBitmap(line, Scale);
            foreach (var field in line.Fields)
            {
                double x = (line.Left + field.Box.X + (field.Box.Width / 2)) * Scale;
                double y = (line.Top + field.Box.Y + (field.Box.Height / 2)) * Scale;

                Assert.Equal(new FieldHit(field.Kind, field.Bar), HitTest.FindField(lines, x, y, Scale));
                if (field.Kind != FieldKind.Tuning)
                {
                    Assert.True(DarkPixelsIn(bitmap, field.Box, Scale, field.Kind is not (FieldKind.Tempo or FieldKind.Capo)) > 0, $"{field.Kind} in bar {field.Bar} covers no drawn pixel");
                }

                found.Add((field.Kind, field.Bar));
            }
        }

        // Points on plain music (a note head, an empty tab line) are no field.
        var note = lines[0].Notes[0];
        Assert.Null(HitTest.FindField(lines, (lines[0].Left + note.Box.X + (note.Box.Width / 2)) * Scale, (lines[0].Top + note.Box.Y + (note.Box.Height / 2)) * Scale, Scale));
        return found;
    }

    [Fact]
    public void FindField_TempoCapoSignaturesRepeatsAndTuningGiveTheirKindAndBar()
    {
        var found = CheckFields(FieldSong, 1000);

        var expected = new List<(FieldKind, int)>
        {
            (FieldKind.Tempo, 0), (FieldKind.Capo, 0), (FieldKind.TimeSignature, 0), (FieldKind.KeySignature, 0),
            (FieldKind.RepeatStart, 0), (FieldKind.RepeatEnd, 1), (FieldKind.KeySignature, 2), (FieldKind.TimeSignature, 2),
            (FieldKind.Tuning, 0), (FieldKind.Title, 0),
        };
        Assert.Equal(expected.OrderBy(field => field).ToList(), found.OrderBy(field => field).ToList());
    }

    [Fact]
    public void ATabOnlyTrack_HasNoKeyField_AndKeepsItsTimeField()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" :4 3.6 5.6 7.5 5.5 | \\ks E :4 3.6 5.6 7.5 5.5 |");
        score.Tracks[0].Staves[0].ShowStandardNotation = false;
        using var page = new EditorPage(score, [0], EditorLayout.Page, PageWidth);

        var fields = page.DrawWindow(0).SelectMany(line => line.Fields).ToList();

        Assert.DoesNotContain(fields, field => field.Kind == FieldKind.KeySignature);
        Assert.Contains(fields, field => field.Kind == FieldKind.TimeSignature);
    }

    [Fact]
    public void ATabOnlyTrackOverANoteStaff_HasTheKeyFieldOnTheNoteStaff()
    {
        var score = TestSongs.FromAlphaTex(
            "\\title \"T\" . \\track \"A\" :4 3.6 5.6 7.5 5.5 | \\ks E :4 3.6 5.6 7.5 5.5 | \\track \"B\" :4 3.6 5.6 7.5 5.5 | \\ks E :4 3.6 5.6 7.5 5.5 |");
        score.Tracks[0].Staves[0].ShowStandardNotation = false;
        using var page = new EditorPage(score, [0, 1], EditorLayout.Page, PageWidth);

        var fields = page.DrawWindow(0).SelectMany(line => line.Fields).ToList();

        var time = fields.First(field => field.Kind == FieldKind.TimeSignature);
        var key = fields.First(field => field.Kind == FieldKind.KeySignature);
        Assert.True(key.Box.Y > time.Box.Y + time.Box.Height, "The key field stands on the lower staff.");
    }

    [Fact]
    public void FindField_SignaturesAreFoundWhereTheyAreDrawnOnWrappedLines()
    {
        var found = CheckFields(WrappedSong, 500);

        // Key at the start of every line, time only on its change, tempo only where it changes.
        Assert.Equal([0, 2, 4, 6, 8], found.Where(field => field.Kind == FieldKind.KeySignature).Select(field => field.Bar).Order());
        Assert.Equal([0, 6], found.Where(field => field.Kind == FieldKind.TimeSignature).Select(field => field.Bar).Order());
        Assert.Equal([0, 2], found.Where(field => field.Kind == FieldKind.Tempo).Select(field => field.Bar).Order());
        Assert.Single(found, field => field.Kind == FieldKind.Tuning);
    }

    [Theory]
    [InlineData("\\title \"T\" . \\tempo 120 \\track \"T\" :4 3.6 5.6 7.5 5.5 | :4 3.6 5.6 7.5 5.5 |")]
    [InlineData("\\title \"T\" . \\tempo 120 \\track \"T\" \\capo 2 :4 3.6 5.6 7.5 5.5 | :4 3.6 5.6 7.5 5.5 |")]
    [InlineData("\\title \"T\" . \\tempo 90 \\track \"T\" \\instrument 29 :4 3.6{dy f} 5.6 7.5 5.5 | \\tempo 120 :4 3.6 5.6 7.5 5.5 |")]
    public void FindField_TempoBoxHoldsTheDrawnTempoMark(string alphaTex)
    {
        var score = TestSongs.FromAlphaTex(alphaTex);
        using var page = new EditorPage(score, [0], EditorLayout.Page, PageWidth);
        var lines = page.DrawWindow(0);
        var line = lines[0];
        var tempo = line.Fields.First(field => field.Kind == FieldKind.Tempo);
        using var bitmap = EditorPage.ToBitmap(line, 1);

        // The tempo mark is the only ink in its columns above the capo text (which sits just over the staff, from 22 units down); the title frame, when the line has one, is above the bar.
        const int CapoTop = 22;
        int barTop = (int)line.Bars[0].Box.Y;
        int minX = int.MaxValue, maxX = -1, minY = int.MaxValue, maxY = -1;
        for (int y = barTop; y < barTop + CapoTop; y++)
        {
            for (int x = (int)tempo.Box.X; x < Math.Min(bitmap.Width, (int)(tempo.Box.X + tempo.Box.Width)); x++)
            {
                if (bitmap.GetPixel(x, y).Red < 128)
                {
                    (minX, maxX, minY, maxY) = (Math.Min(minX, x), Math.Max(maxX, x), Math.Min(minY, y), Math.Max(maxY, y));
                }
            }
        }

        Assert.True(maxX >= 0, "no tempo mark is drawn in the tempo box");
        Assert.True(tempo.Box.Contains(minX, minY) && tempo.Box.Contains(maxX, maxY), $"the drawn mark ({minX},{minY})-({maxX},{maxY}) is not inside the box {tempo.Box}");
        Assert.True(maxX - minX > tempo.Box.Width / 2, "the box is much wider than the drawn mark");
        Assert.Equal(new FieldHit(FieldKind.Tempo, 0), HitTest.FindField(line, (minX + maxX) / 2.0, (minY + maxY) / 2.0));
    }

    [Fact]
    public void Find_TimingProbeOnA400BarSong()
    {
        var score = TestSongs.FromAlphaTex(Band(400, threeTracks: false));
        using var page = new EditorPage(score, [0], EditorLayout.Page, PageWidth);
        var clicks = new List<(IReadOnlyList<EditorLine> Lines, double X, double Y)>();
        for (int first = 0; first < score.MasterBars.Count; first += page.BarsPerStep)
        {
            var lines = page.DrawWindow(first);
            clicks.AddRange(lines.SelectMany(line => line.Notes.Select(note => (lines, line.Left + note.Box.X + (note.Box.Width / 2), line.Top + note.Box.Y + (note.Box.Height / 2)))));
        }

        // Only the lookups are timed (target 0.01 ms each); no assert, the number is printed.
        const int Rounds = 5;
        clicks.ForEach(click => HitTest.Find(click.Lines, click.X, click.Y, 1));
        var watch = Stopwatch.StartNew();
        for (int round = 0; round < Rounds; round++)
        {
            clicks.ForEach(click => HitTest.Find(click.Lines, click.X, click.Y, 1));
        }

        watch.Stop();
        output.WriteLine($"{score.MasterBars.Count} bars: {clicks.Count * Rounds} lookups in {watch.Elapsed.TotalMilliseconds:0.0} ms = {watch.Elapsed.TotalMilliseconds / (clicks.Count * Rounds):0.0000} ms each");
        Assert.NotEmpty(clicks);
    }

    // Drop D over several lines of one bar each.
    private const string DropDSong =
        "\\title \"T\" . \\track \"A\" \\tuning E4 B3 G3 D3 A2 D2 :4 1.6 1.6 1.6 1.6 | 1.6 1.6 1.6 1.6 | 1.6 1.6 1.6 1.6 | 1.6 1.6 1.6 1.6 | 1.6 1.6 1.6 1.6 | 1.6 1.6 1.6 1.6 | 1.6 1.6 1.6 1.6 | 1.6 1.6 1.6 1.6 | 1.6 1.6 1.6 1.6 | 1.6 1.6 1.6 1.6 | 1.6 1.6 1.6 1.6 | 1.6 1.6 1.6 1.6";

    private const double NarrowPage = 500;

    private static void AssertNoTuningField(EditorLine line)
    {
        Assert.DoesNotContain(line.Fields, field => field.Kind == FieldKind.Tuning);
        Assert.All(line.Fields, field => Assert.True(field.Box.Height >= 0, $"{field.Kind} has a negative height"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FindField_OnlyTheLineUnderTheDrawnTuningHasATuningField(bool hasTitle)
    {
        var score = TestSongs.FromAlphaTex(DropDSong);
        score.Title = hasTitle ? "T" : "";
        using var page = new EditorPage(score, [0], EditorLayout.Page, NarrowPage);
        var lines = page.DrawWindow(0);
        Assert.True(lines.Count > 2);
        Assert.Contains(lines[0].Fields, field => field.Kind == FieldKind.Tuning);
        Assert.All(lines.Skip(1), AssertNoTuningField);

        var redrawn = page.RedrawChangedLine(lines[1].FirstBar);
        AssertNoTuningField(redrawn);
        AssertNoTuningField(page.DrawWindow(0)[1]);
    }

    [Fact]
    public void FindField_AWindowInTheMiddleOfTheSongHasNoTuningField_AlsoAfterAScrollOneLineUp()
    {
        using var page = new EditorPage(TestSongs.FromAlphaTex(DropDSong), [0], EditorLayout.Page, NarrowPage);
        var all = page.DrawWindow(0);
        int secondLine = all[1].FirstBar;
        int thirdLine = all[2].FirstBar;

        Assert.All(page.DrawWindow(thirdLine), AssertNoTuningField);
        Assert.All(page.DrawWindow(secondLine), AssertNoTuningField);
    }
    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void OnADrumStaffWithFewerLines_TheCursorAndAClickAreAtTheDrawnHeads(int lineCount)
    {
        var score = TestSongs.FromAlphaTex("\\title \"Hit\" . \\track \"D\" \\instrument percussion :4 38 42 36 38 | r r r r |");
        score.Tracks[0].Staves[0].StandardNotationLineCount = lineCount;
        using var page = new EditorPage(score, [0], EditorLayout.Page, PageWidth);
        var line = page.DrawWindow(0)[0];
        var restBeat = line.Beats.First(spot => spot.Kind == StaffKind.Standard && spot.Beat.Voice.Bar.Index == 1);
        var restStaff = line.Staves.Single(spot => spot.Kind == StaffKind.Standard && spot.Bar.Index == 1);
        double centerX = restBeat.Box.X + (restBeat.Box.Width / 2);

        foreach (var head in line.Notes.Where(spot => spot.Kind == StaffKind.Standard))
        {
            double headY = head.Box.Y + (head.Box.Height / 2);
            int drum = EditorCursor.SoundOf(head.Note);
            var cursor = HitTest.CursorBox(restStaff, centerX, 0, drum)!.Value;

            Assert.InRange(cursor.Y + (cursor.Height / 2) - headY, -1.5, 1.5);
            Assert.Equal(drum, HitTest.Find(line, centerX, headY, 1)?.Pitch);
        }
    }

    [Theory]
    [InlineData("\\track \"G\" :4 3.6 3.6 3.6 3.6 | r r r r |", StaffKind.Tab, 1.9)]
    [InlineData("\\track \"G\" :4 3.6 3.6 3.6 3.6 | r r r r |", StaffKind.Standard, 3)]
    [InlineData("\\track \"D\" \\instrument percussion :4 38 42 36 38 | r r r r |", StaffKind.Standard, 3)]
    public void TheFaintNote_StandsWhereTheCursorStandsAfterAClick(string track, StaffKind kind, double reachInSpaces)
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex("\\title \"Hover\" . " + track), "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        var placed = screen.Placed[0];
        var staff = placed.Line.Staves.First(spot => spot.Kind == kind && spot.Bar.Index == 1);
        var rest = placed.Line.Beats.First(spot => spot.Kind == kind && spot.Beat.Voice.Bar == staff.Bar);
        int lines = kind == StaffKind.Tab ? staff.Bar.Staff.Tuning.Count : 5;
        double space = staff.Box.Height / (lines - 1);
        double x = placed.X + ((rest.Box.X + (rest.Box.Width / 2)) * screen.DrawScale);
        var mouse = new EditorMouse(screen);
        int compared = 0;

        for (double units = staff.Box.Y - (reachInSpaces * space); units <= staff.Box.Y + staff.Box.Height + (reachInSpaces * space); units += space / 4)
        {
            double y = placed.Y + (units * screen.DrawScale);
            if (screen.HitAt(x, y) is null)
            {
                continue;
            }

            var faint = Assert.Single(EditorOverlay.Build(screen, pointer: (x, y)), shape => shape.Kind == OverlayKind.HoverNote);
            mouse.Press(x, y, false, false);
            mouse.Release();
            screen.Selection.Clear();
            var cursor = Assert.Single(EditorOverlay.Build(screen), shape => shape.Kind == OverlayKind.CursorNote);
            Assert.Equal((cursor.X, cursor.Y, cursor.Width, cursor.Height), (faint.X, faint.Y, faint.Width, faint.Height));
            compared++;
        }

        Assert.True(compared >= 16, $"Only {compared} places were compared.");
    }

    private const string TwoCapoTracks =
        "\\title \"T\" \\tempo 120 . \\track \"A\" \\capo 2 :4 3.6 5.6 7.5 5.5 | :4 3.6 5.6 7.5 5.5 | \\track \"B\" \\capo 3 :4 3.6 5.6 7.5 5.5 | :4 3.6 5.6 7.5 5.5 |";

    [Fact]
    public void FindField_EveryTrackHasItsSignaturesAndCapo_TheTempoIsThereOnce()
    {
        var found = CheckFields(TwoCapoTracks, 1000, bothTracks: true);

        Assert.Equal(2, found.Count(field => field.Kind == FieldKind.TimeSignature));
        Assert.Equal(2, found.Count(field => field.Kind == FieldKind.Capo));
        Assert.Single(found, field => field.Kind == FieldKind.Tempo);
    }

    [Theory]
    [InlineData(FieldKind.TimeSignature)]
    [InlineData(FieldKind.Capo)]
    public void AClickOnAMarkOfTheSecondTrack_GivesThatTrack(FieldKind kind)
    {
        var score = TestSongs.FromAlphaTex(TwoCapoTracks);
        using var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        var tracks = new HashSet<int?>();

        for (int y = 0; y < 700; y += 3)
        {
            for (int x = 0; x < 1100; x += 4)
            {
                if (screen.FieldAt(x, y)?.Kind == kind)
                {
                    tracks.Add(screen.TrackAt(x, y));
                }
            }
        }

        Assert.Equal([0, 1], tracks.Order());
    }

    [Fact]
    public void FindField_BothStavesOfAPianoHaveAKeyField()
    {
        var score = TestSongs.FromAlphaTex("\\title \"P\" . \\track \"Piano\" \\instrument 0 \\ks D :4 c5 c3 e4 g2 | c5 c3 e4 g2 |");
        Assert.True(new SetStavesCommand(0, true).Apply(score).Success);
        using var page = new EditorPage(score, [0], EditorLayout.Page, PageWidth);

        var fields = page.DrawWindow(0).SelectMany(line => line.Fields).ToList();

        Assert.Equal(2, fields.Count(field => field.Kind == FieldKind.KeySignature && field.Bar == 0));
        Assert.Equal(2, fields.Count(field => field.Kind == FieldKind.TimeSignature));
    }
}
