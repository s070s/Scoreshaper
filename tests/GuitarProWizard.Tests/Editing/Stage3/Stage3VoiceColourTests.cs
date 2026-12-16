using System.Diagnostics;
using System.Text;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;
using SkiaSharp;
using Xunit.Abstractions;

namespace GuitarProWizard.Tests.Editing.Stage3;

/// <summary>
/// Voice colours (VOI-002, CUS-016): the four voices drawn in fixed colours in the score and the piano roll, switched by the View line Colour voices.
/// The colours are a screen look only: a Guitar Pro save keeps none (STAGE3-WRITER-PROBE), so nothing is stored in the song and the print stays black.
/// </summary>
[Collection(AlphaTabCollection.Name)]
public class Stage3VoiceColourTests(ITestOutputHelper output)
{
    private const double PageWidth = 1200;
    private const double ReadableContrast = 2.5;
    private const double AllowedExtraShare = 0.2;
    private const int TimedBars = 200;
    private const int TimedDraws = 6;
    private const int CornerInset = 4;

    private const string OneVoice = "\\title \"T\" . \\track \"G\" :4 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 |";

    // Bar 1: four voices (frets 5, 7, 9, 11, one string each); bar 2: one voice.
    private const string FourVoices =
        "\\title \"T\" . \\track \"G\" :1 5.6 | :4 5.6 6.6 7.6 8.6 | \\voice :1 7.5 | r.1 | \\voice :1 9.4 | r.1 | \\voice :1 11.3 | r.1 |";

    private static readonly SKColor[] Sheets = [RollColours.Light.Sheet, RollColours.Dark.Sheet, new(255, 255, 255), new(43, 43, 43)];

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

    private static SKBitmap Draw(string alphaTex, bool colourVoices)
    {
        var score = TestSongs.FromAlphaTex(alphaTex);
        using var page = new EditorPage(score, [0], EditorLayout.Page, PageWidth, colourVoices: colourVoices);
        var line = page.DrawWindow(0, 2)[0];
        return EditorPage.ToBitmap(line, 1);
    }

    private static int PixelsNear(SKBitmap bitmap, SKColor colour)
    {
        int count = 0;
        for (int y = 0; y < bitmap.Height; y++)
        {
            for (int x = 0; x < bitmap.Width; x++)
            {
                var pixel = bitmap.GetPixel(x, y);
                if (Math.Abs(pixel.Red - colour.Red) < 12 && Math.Abs(pixel.Green - colour.Green) < 12 && Math.Abs(pixel.Blue - colour.Blue) < 12)
                {
                    count++;
                }
            }
        }

        return count;
    }

    [Fact]
    public void VoiceColours_AreAFixedTable_VoiceOneKeepsTheTheme_AndTheOthersReadOnEveryThemesSheet()
    {
        Assert.Null(VoiceColours.Of(0));
        Assert.Equal(new SKColor(0xE0, 0x7B, 0x00), VoiceColours.Of(1));
        Assert.Equal(new SKColor(0x2E, 0x9E, 0x4F), VoiceColours.Of(2));
        Assert.Equal(new SKColor(0x9B, 0x59, 0xB6), VoiceColours.Of(3));
        Assert.Equal(VoiceColours.Of(3), VoiceColours.Of(7));
        Assert.Equal(3, Enumerable.Range(1, 3).Select(voice => VoiceColours.Of(voice)).Distinct().Count());

        foreach (var sheet in Sheets)
        {
            foreach (int voice in Enumerable.Range(1, 3))
            {
                Assert.True(Contrast(VoiceColours.Of(voice)!.Value, sheet) >= ReadableContrast, $"voice {voice + 1} on sheet {sheet}");
            }
        }
    }

    [Fact]
    public void ColourVoices_IsOnByDefault_AndIsAViewMenuLine()
    {
        Assert.True(new EditorSettings().ColourVoices);

        var view = EditorMenuBar.Menus.Single(menu => menu.Title == "View");
        var line = view.Items.Single(item => item.Label == "Colour voices");
        Assert.Equal(MenuSetting.ColourVoices, line.Setting);
    }

    [Fact]
    public void Score_DrawsVoicesTwoToFourInTheirColours_VoiceOneStaysBlack_AndTheSongKeepsNoColour()
    {
        var score = TestSongs.FromAlphaTex(FourVoices);
        using var page = new EditorPage(score, [0], EditorLayout.Page, PageWidth, colourVoices: true);
        using var coloured = EditorPage.ToBitmap(page.DrawWindow(0, 2)[0], 1);
        using var plain = Draw(FourVoices, colourVoices: false);

        foreach (int voice in Enumerable.Range(1, 3))
        {
            var colour = VoiceColours.Of(voice)!.Value;
            Assert.True(PixelsNear(coloured, colour) > 20, $"voice {voice + 1} is drawn in its colour");
            Assert.Equal(0, PixelsNear(plain, colour));
        }

        Assert.All(score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats),
            beat =>
            {
                Assert.Null(beat.Style);
                Assert.All(beat.Notes, note => Assert.Null(note.Style));
            });
    }

    [Fact]
    public void Score_OneVoiceSong_LooksTheSameWithColourOnOrOff()
    {
        using var on = Draw(OneVoice, colourVoices: true);
        using var off = Draw(OneVoice, colourVoices: false);

        Assert.True(on.Bytes.AsSpan().SequenceEqual(off.Bytes));
    }

    [Fact]
    public void ColourVoices_NeverReachesAGuitarProSave()
    {
        var score = TestSongs.FromAlphaTex(FourVoices);
        using var page = new EditorPage(score, [0], EditorLayout.Page, PageWidth, colourVoices: true);
        page.DrawWindow(0, 2);

        var reopened = TestSongs.RoundTrip(score);

        Assert.All(reopened.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats), beat => Assert.Null(beat.Style));
    }

    [Fact]
    public void Roll_DrawsVoicesTwoToFourInTheirColours_AndOnlyWhenTheViewSaysSo()
    {
        var score = TestSongs.FromAlphaTex(FourVoices);
        var model = RollModel.Build(score, 0, 0);
        var view = new RollViewport { Width = 848, Height = 424, LaneHeight = RollLane.DefaultHeight };
        var notes = Enumerable.Range(0, model.Time.BarCount).SelectMany(model.NotesInBar).ToList();
        view.FitTo(notes, model.Time);
        var input = new RollPaintInput(model, view, RollColours.Light, new HashSet<SelectedItem>(), 0, RollRulerMarks.None);

        using var plain = RollPainter.Render(input);
        using var coloured = RollPainter.Render(input with { ColourVoices = true });
        using var byPitch = RollPainter.Render(input with { ColourVoices = true, ColourMode = RollNoteColourMode.Pitch });
        using var byPitchOnly = RollPainter.Render(input with { ColourMode = RollNoteColourMode.Pitch });

        SKColor CornerOf(SKBitmap bitmap, RollNote note) =>
            bitmap.GetPixel((int)(view.XOf(note.Start) + CornerInset), (int)(view.YOf(note.Pitch) + CornerInset));

        var voiceOne = notes.First(note => note.Voice == 0);
        var voiceTwo = notes.First(note => note.Voice == 1);
        Assert.Equal(CornerOf(plain, voiceOne), CornerOf(coloured, voiceOne));
        Assert.NotEqual(CornerOf(plain, voiceTwo), CornerOf(coloured, voiceTwo));
        foreach (int voice in Enumerable.Range(1, 3))
        {
            var note = notes.First(entry => entry.Voice == voice);
            Assert.NotEqual(CornerOf(plain, note), CornerOf(coloured, note));
        }

        // A colouring the user chose by pitch is kept: the voice colours only replace the plain velocity colouring.
        Assert.Equal(CornerOf(byPitchOnly, voiceTwo), CornerOf(byPitch, voiceTwo));
    }

    /// <summary>A song of the given bars and voices: each bar has a quarter-note run in voice 1 and a whole-note per further voice.</summary>
    private static string Song(int barCount, int voiceCount)
    {
        var text = new StringBuilder("\\title \"T\" . \\track \"G\" ");
        foreach (int voice in Enumerable.Range(0, voiceCount))
        {
            text.Append(voice == 0 ? "" : "\\voice ");
            foreach (int bar in Enumerable.Range(0, barCount))
            {
                text.Append(voice == 0 ? ":4 5.6 6.6 7.6 8.6 | " : $":1 {5 + (voice * 2)}.{6 - voice} | ");
            }
        }

        return text.ToString();
    }

    private static double MedianMilliseconds(string alphaTex, bool colourVoices)
    {
        var score = TestSongs.FromAlphaTex(alphaTex);
        using var page = new EditorPage(score, [0], EditorLayout.Page, PageWidth, colourVoices: colourVoices);
        page.DrawWindow(0);
        var times = new List<double>();
        for (int draw = 0; draw < TimedDraws; draw++)
        {

            var clock = Stopwatch.StartNew();
            page.DrawWindow(0);
            times.Add(clock.Elapsed.TotalMilliseconds);
        }

        times.Sort();
        return times[times.Count / 2];
    }

    [Fact]
    public void Redraw_OfAFourVoiceSongWithColour_StaysWithin20PercentOfTheSameSongWithoutColour()
    {
        string fourVoiceSong = Song(TimedBars, 4);
        string oneVoiceSong = Song(TimedBars, 1);
        double oneVoice = MedianMilliseconds(oneVoiceSong, colourVoices: true);
        double fourWithout = MedianMilliseconds(fourVoiceSong, colourVoices: false);
        double fourWith = MedianMilliseconds(fourVoiceSong, colourVoices: true);
        output.WriteLine($"one voice {oneVoice:0.0} ms; four voices without colour {fourWithout:0.0} ms; four voices with colour {fourWith:0.0} ms");

        Assert.True(fourWith <= fourWithout * (1 + AllowedExtraShare), $"colour costs {fourWith - fourWithout:0.0} ms on {fourWithout:0.0} ms");
    }
}
