using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Core.Tracks;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Music;

/// <summary>A chord, note, key or section letter typed with the Greek or the Cyrillic keyboard on looks right, so it is read (SS-QB16-C07-C01).</summary>
public class LookAlikeLettersTests
{
    private const string GreekA = "\u0391";
    private const string GreekB = "\u0392";
    private const string GreekE = "\u0395";
    private const string CyrillicC = "\u0421";
    private const string Irene = "\u0395\u0399\u03A1\u0397\u039D\u0397";
    private const string Refrain = "\u03A1\u0395\u03A6\u03A1\u0395\u039D";

    [Theory]
    [InlineData(GreekA + "7", "A7", "B7")]
    [InlineData(GreekE + "/" + GreekB, "E/B", "F#/C#")]
    [InlineData(CyrillicC + "#5", "C#5", "D#5")]
    public void AChordTypedWithAnotherKeyboard_IsStoredInLatinLetters_AndMoves(string typed, string stored, string twoHigher)
    {
        Assert.Equal(stored, ChordName.Normalised(typed));
        Assert.Equal(twoHigher, ChordNames.Transpose(ChordName.Normalised(typed), 2, useFlats: false));
    }

    [Theory]
    [InlineData(Irene)]
    [InlineData(Refrain)]
    public void AGreekWord_StaysAsTyped(string word) => Assert.Equal(word, ChordName.Normalised(word));

    [Fact]
    public void NotesRangesAndKeys_ReadTheseLetters()
    {
        Assert.True(NoteNames.TryParse(GreekE + "2", out int pitch));
        Assert.Equal(40, pitch);
        Assert.True(PitchRanges.TryParse($"{GreekE}1-{GreekB}2", out var ranges, out _));
        Assert.Equal((28, 47), (ranges[0].Low, ranges[0].High));
        Assert.True(KeyNames.TryParse(GreekA, out var key));
        Assert.Equal("A", KeyNames.MajorName(key.Signature));
        Assert.Equal("A Major", KeyPick.Parse(GreekA + " Major")?.Text);
        Assert.True(PitchRemap.TryParse($"{GreekA}>C", out _, out _));
    }

    [Theory]
    [InlineData("A", GreekA)]
    [InlineData(GreekA, "A")]
    [InlineData(Irene, "\u03B5\u03B9\u03C1\u03B7\u03BD\u03B7")]
    public void GoTo_FindsTheSection_WhicheverKeyboardWroteIt(string section, string typed)
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . 5.3.1 | 5.3.1 | 5.3.1");
        score.MasterBars[2].Section = new AlphaTab.Model.Section { Marker = section.Length == 1 ? section : "", Text = section };
        var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));

        EditorGoTo.Run(screen, typed);

        Assert.Equal(2, screen.Cursor.Bar);
        Assert.Equal(section, score.MasterBars[2].Section?.Text);
    }
}
