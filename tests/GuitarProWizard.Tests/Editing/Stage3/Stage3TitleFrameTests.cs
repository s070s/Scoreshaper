using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;
using SkiaSharp;

namespace GuitarProWizard.Tests.Editing.Stage3;

/// <summary>
/// SS-ED3-TXT-TITLE: the Editor's first page has a title frame drawn by alphaTab's own score-info elements (title, subtitle, artist, album, words, music); a click on a line
/// of it is a field click that opens Song information at that box. No key, not movable: nothing in the frame can be moved or dragged. The copyright is the one score-info text
/// alphaTab draws under the music (not in a frame), so it is not drawn. The tuning's click box still works under a title.
/// </summary>
[Collection(AlphaTabCollection.Name)]
public class Stage3TitleFrameTests
{
    private const double PageWidth = 1000;
    private const string Bars = "\\tempo 100 \\track \"T\" :4 3.6 0.5 2.4 5.3 | :4 3.6 0.5 2.4 5.3 |";
    private const string FullFrame = "\\title \"My Song\" \\subtitle \"Sub\" \\artist \"The Artist\" \\album \"Alb\" \\words \"Wor\" \\music \"Mus\" . " + Bars;
    private const double Scale = 1;

    private static readonly FieldKind[] TitleKinds = [FieldKind.Title, FieldKind.Subtitle, FieldKind.Artist, FieldKind.Album, FieldKind.Words, FieldKind.Music];

    private static IReadOnlyList<EditorLine> Draw(Score score, int firstBar = 0, EditorColours? colours = null, EditorLayout layout = EditorLayout.Page)
    {
        var page = new EditorPage(score, [0], layout, PageWidth, colours: colours);
        // The pictures are used by the caller; the page is not disposed so they stay alive for the test.
        return page.DrawWindow(firstBar);
    }

    private static List<FieldSpot> TitleFields(EditorLine line) => [.. line.Fields.Where(field => TitleFrame.KeyOf(field.Kind) is not null)];

    private static int InkIn(SKBitmap bitmap, SpotBox box)
    {
        int ink = 0;
        for (int y = Math.Max(0, (int)box.Y); y < Math.Min(bitmap.Height, (int)(box.Y + box.Height)); y++)
        {
            for (int x = Math.Max(0, (int)box.X); x < Math.Min(bitmap.Width, (int)(box.X + box.Width)); x++)
            {
                ink += bitmap.GetPixel(x, y).Alpha >= 128 ? 1 : 0;
            }
        }

        return ink;
    }

    [Fact]
    public void TheFirstLine_HoldsEachLineOfTheFrame_AboveTheMusic_InOrder_WithDrawnTextInEveryBox()
    {
        var lines = Draw(TestSongs.FromAlphaTex(FullFrame));
        var line = lines[0];
        using var bitmap = EditorTestParts.Bitmap(line, Scale);

        var fields = TitleFields(line);

        Assert.Equal(TitleKinds, fields.Select(field => field.Kind));
        Assert.All(fields, field => Assert.True(InkIn(bitmap, field.Box) > 0, $"{field.Kind} covers no drawn text"));
        Assert.All(fields, field => Assert.True(field.Box.Y + field.Box.Height <= line.Bars[0].Box.Y, $"{field.Kind} is not above the music"));
        // Title, subtitle, artist and album are stacked; Words and Music share the next line, Words at the left and Music at the right.
        var stacked = fields.Take(4).ToList();
        Assert.Equal(stacked.OrderBy(field => field.Box.Y), stacked);
        var words = fields.Single(field => field.Kind == FieldKind.Words);
        var music = fields.Single(field => field.Kind == FieldKind.Music);
        Assert.True(words.Box.Y > stacked[^1].Box.Y);
        Assert.Equal(words.Box.Y, music.Box.Y, 1);
        Assert.True(words.Box.X + words.Box.Width < music.Box.X);
    }

    [Fact]
    public void AClickInTheMiddleOfEachLine_IsAFieldClickOfThatKind_AndANoteClickStillFindsItsNote()
    {
        var lines = Draw(TestSongs.FromAlphaTex(FullFrame));
        var line = lines[0];

        foreach (var field in TitleFields(line))
        {
            double x = (line.Left + field.Box.X + (field.Box.Width / 2)) * Scale;
            double y = (line.Top + field.Box.Y + (field.Box.Height / 2)) * Scale;

            Assert.Equal(new FieldHit(field.Kind, 0), HitTest.FindField(lines, x, y, Scale));
            Assert.Null(HitTest.Find(lines, x, y, Scale));
        }

        var note = line.Notes[0];
        double noteX = (line.Left + note.Box.X + (note.Box.Width / 2)) * Scale;
        double noteY = (line.Top + note.Box.Y + (note.Box.Height / 2)) * Scale;
        Assert.Equal(note.Note, HitTest.Find(lines, noteX, noteY, Scale)?.Note);
        Assert.Null(HitTest.FindField(lines, noteX, noteY, Scale));
    }

    [Fact]
    public void TheTuningsClickBox_StillWorksUnderATitle_AndIsDrawnBelowIt()
    {
        var lines = Draw(TestSongs.FromAlphaTex(FullFrame));
        var line = lines[0];
        using var bitmap = EditorTestParts.Bitmap(line, Scale);
        var tuning = Assert.Single(line.Fields, field => field.Kind == FieldKind.Tuning);

        Assert.True(InkIn(bitmap, tuning.Box) > 0, "the tuning box covers no drawn text");
        Assert.True(tuning.Box.Y >= TitleFields(line).Max(field => field.Box.Y + field.Box.Height), "the tuning box overlaps the title frame");
        Assert.True(tuning.Box.Y + tuning.Box.Height <= line.Bars[0].Box.Y);
        Assert.Equal(new FieldHit(FieldKind.Tuning, 0), HitTest.FindField(lines, (line.Left + tuning.Box.X + (tuning.Box.Width / 2)) * Scale, (line.Top + tuning.Box.Y + (tuning.Box.Height / 2)) * Scale, Scale));
    }

    [Fact]
    public void TheTuningsClickBox_IsTheSameWithATitleAsWithout_ExceptForItsHeightOnTheLine()
    {
        var withTitle = Draw(TestSongs.FromAlphaTex(FullFrame))[0];
        var without = Draw(TestSongs.FromAlphaTex("\\tempo 100 . " + Bars.Replace("\\tempo 100 ", "")))[0];

        var tuningWith = withTitle.Fields.Single(field => field.Kind == FieldKind.Tuning).Box;
        var tuningWithout = without.Fields.Single(field => field.Kind == FieldKind.Tuning).Box;

        Assert.Equal(tuningWithout.Width, tuningWith.Width, 1);
        Assert.Equal(tuningWithout.Height, tuningWith.Height, 1);
        Assert.Equal(tuningWithout.X, tuningWith.X, 1);
        // Measured from the bar: the same distance above it.
        Assert.Equal(without.Bars[0].Box.Y - tuningWithout.Y, withTitle.Bars[0].Box.Y - tuningWith.Y, 1);
    }

    [Fact]
    public void WordsAndMusicThatAreTheSame_AreOneLine_OpeningTheWordsBox()
    {
        var line = Draw(TestSongs.FromAlphaTex("\\title \"T\" \\words \"Same\" \\music \"Same\" . " + Bars))[0];

        var fields = TitleFields(line);

        Assert.Equal([FieldKind.Title, FieldKind.Words], fields.Select(field => field.Kind));
    }

    [Fact]
    public void ALineWithNoText_IsNotDrawn_AndASongWithNoTitleTextHasNoFrame()
    {
        var lines = Draw(TestSongs.FromAlphaTex("\\title \"Only\" . " + Bars));

        Assert.Equal([FieldKind.Title], TitleFields(lines[0]).Select(field => field.Kind));
        var bare = Draw(TestSongs.FromAlphaTex("\\tempo 100 . " + Bars.Replace("\\tempo 100 ", "")));
        Assert.Empty(TitleFields(bare[0]));
    }

    [Fact]
    public void OnlyThePageThatStartsAtTheFirstBarHasTheFrame_NotALaterWindow_NorTheOneLineLayout()
    {
        string manyBars = "\\title \"T\" \\artist \"A\" . \\tempo 100 \\track \"T\" " + string.Concat(Enumerable.Repeat(":4 3.6 0.5 2.4 5.3 | ", 12));
        var score = TestSongs.FromAlphaTex(manyBars);

        Assert.NotEmpty(TitleFields(Draw(score)[0]));
        Assert.All(Draw(score, firstBar: 4), line => Assert.Empty(TitleFields(line)));
        Assert.All(Draw(score, layout: EditorLayout.HorizontalLine), line => Assert.Empty(TitleFields(line)));
        Assert.All(Draw(score).Skip(1), line => Assert.Empty(TitleFields(line)));
    }

    [Fact]
    public void TheFrameIsFound_InALightTextColour_TheWayADarkThemeDrawsIt()
    {
        var colours = new EditorColours(new SKColor(235, 235, 235), new SKColor(120, 120, 120));
        var line = Draw(TestSongs.FromAlphaTex(FullFrame), colours: colours)[0];

        Assert.Equal(TitleKinds, TitleFields(line).Select(field => field.Kind));
        Assert.Single(line.Fields, field => field.Kind == FieldKind.Tuning);
    }

    [Fact]
    public void TheFrameFollowsTheSongsText_AfterSongInformationIsSetAndUndone()
    {
        using var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(FullFrame), "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        Assert.Equal(TitleKinds, TitleFields(screen.Placed[0].Line).Select(field => field.Kind));

        var empty = SongInformation.Of(screen.Score) with { Subtitle = "", Album = "" };
        var result = screen.Apply(new SongInformationCommand(empty));
        Assert.True(result.Success);
        // The window draws everything again after a change that names no bar (EditorViewModel.RunMenu).
        Assert.Empty(result.ChangedBars);
        screen.SetTracks(screen.ShownTracks.ToList());
        screen.Draw().Dispose();
        Assert.Equal([FieldKind.Title, FieldKind.Artist, FieldKind.Words, FieldKind.Music], TitleFields(screen.Placed[0].Line).Select(field => field.Kind));

        screen.Undo();
        screen.Draw().Dispose();
        Assert.Equal(TitleKinds, TitleFields(screen.Placed[0].Line).Select(field => field.Kind));
    }

    [Fact]
    public void ALineOfTheFrame_OpensItsSongInformationBox()
    {
        Assert.Equal("title", TitleFrame.KeyOf(FieldKind.Title));
        Assert.Equal("subtitle", TitleFrame.KeyOf(FieldKind.Subtitle));
        Assert.Equal("artist", TitleFrame.KeyOf(FieldKind.Artist));
        Assert.Equal("album", TitleFrame.KeyOf(FieldKind.Album));
        Assert.Equal("words", TitleFrame.KeyOf(FieldKind.Words));
        Assert.Equal("music", TitleFrame.KeyOf(FieldKind.Music));
        var otherKinds = Enum.GetValues<FieldKind>().Except(TitleKinds);
        Assert.All(otherKinds, kind => Assert.Null(TitleFrame.KeyOf(kind)));
        Assert.All(SongInformationTool.Fields.Where(field => TitleKinds.Select(kind => TitleFrame.KeyOf(kind)).Contains(field.Key)), field => Assert.NotEmpty(field.Label));
    }
}
