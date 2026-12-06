using System.Text;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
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
}
