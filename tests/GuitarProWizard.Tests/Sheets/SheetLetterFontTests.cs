using AlphaTab.Model;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Tests.Tracks;
using SkiaSharp;

namespace GuitarProWizard.Tests.Sheets;

/// <summary>
/// Letters the sheet's fonts lack are drawn with another installed font. U+FFFF is in no font, so it shows what a missing letter looks like.
/// A PC without any font for a letter has nothing to draw it with, so such a test passes there without a check.
/// </summary>
[Collection(AlphaTabCollection.Name)]
public class SheetLetterFontTests
{
    private const string Japanese = "イントロ";
    private const string NoLetters = "\uFFFF\uFFFF\uFFFF\uFFFF";

    private static bool IsInstalled(int letter) => SKFontManager.Default.MatchCharacter(letter) is not null;

    private static Score Song() => TestSongs.FromAlphaTex("\\title \"T\" . :4 5.6 6.6 7.6 8.6 |");

    private static List<string> WithChordName(string name)
    {
        var score = Song();
        score.Tracks[0].Staves[0].AddChord("chord", new Chord { Name = name, ShowDiagram = false });
        score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].ChordId = "chord";
        return SheetPictures.Of(SheetPictures.Draw(score));
    }

    private static List<string> WithText(string text)
    {
        var score = Song();
        score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Text = text;
        return SheetPictures.Of(SheetPictures.Draw(score));
    }

    [Fact]
    public void AJapaneseTitle_IsNotEmptyBoxes()
    {
        if (!IsInstalled('イ'))
        {
            return;
        }

        var drawing = SheetPictures.Draw(Song());

        Assert.NotEqual(SheetPictures.FirstPage(drawing, NoLetters), SheetPictures.FirstPage(drawing, Japanese));
    }

    [Fact]
    public void AFlatInAChordName_IsNotAnEmptyBox()
    {
        if (IsInstalled(0x266D))
        {
            Assert.NotEqual(WithChordName("B\uFFFF5"), WithChordName("B\u266D5"));
        }
    }

    [Fact]
    public void APolytonicGreekLetterInAText_IsNotAnEmptyBox()
    {
        if (IsInstalled(0x1F04))
        {
            Assert.NotEqual(WithText("\uFFFFmen"), WithText("\u1F04men"));
        }
    }

    [Fact]
    public void AJapaneseNameInTheRulerOfThePianoRoll_IsNotEmptyBoxes()
    {
        if (!IsInstalled('イ'))
        {
            return;
        }

        static byte[] Draw(string text)
        {
            using var bitmap = new SKBitmap(200, 30);
            using var canvas = new SKCanvas(bitmap);
            canvas.Clear(SKColors.White);
            using var font = RollDrawing.NewFont(12);
            using var paint = new SKPaint { Color = SKColors.Black };
            RollDrawing.DrawText(canvas, text, 4, 15, font, paint);
            return bitmap.Bytes;
        }

        Assert.NotEqual(Draw(NoLetters), Draw(Japanese));
    }
}
