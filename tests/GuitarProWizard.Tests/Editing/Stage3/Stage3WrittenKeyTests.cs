using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing.Stage3;

/// <summary>A track with a written pitch shows its own key (concert C is written D for a B flat clarinet), so in-key notes carry no sign; the song keeps its concert key.</summary>
[Collection(AlphaTabCollection.Name)]
public class Stage3WrittenKeyTests
{
    // Four bars of an open high E: written 2 higher it is an F sharp, which the key of D already has.
    private const string Notes = "\\title \"T\" . \\track \"G\" :1 0.1 | 0.1 | 0.1 | 0.1 |";

    private static int Sharps(Score score) => Stage3Drawing.Symbols(score).Count(symbol => symbol == MusicFontSymbol.AccidentalSharp);

    [Theory]
    [InlineData(0, 2, 2)]
    [InlineData(0, 12, 0)]
    [InlineData(0, -12, 0)]
    [InlineData(0, 0, 0)]
    [InlineData(2, 2, 4)]
    [InlineData(-1, 2, 1)]
    [InlineData(0, 3, -3)]
    [InlineData(0, -2, -2)]
    [InlineData(0, 7, 1)]
    public void TheKeyShown_IsTheSongsKeyMovedByTheWrittenPitch(int concertFifths, int semitonesAbove, int expectedFifths)
    {
        var score = TestSongs.FromAlphaTex(Notes);
        var bar = score.Tracks[0].Staves[0].Bars[0];
        bar.KeySignature = (KeySignature)concertFifths;
        score.Tracks[0].Staves[0].DisplayTranspositionPitch = -semitonesAbove;

        Assert.Equal(expectedFifths, (int)WrittenKeySignature.Shown(bar));
        Assert.Equal(concertFifths, (int)WrittenKeySignature.Shown(bar, concertPitch: true));
    }

    [Fact]
    public void AWrittenPitchStaff_DrawsItsKeySignature_SoInKeyNotesHaveNoSign_AndTheSongKeepsItsKey()
    {
        var score = TestSongs.FromAlphaTex(Notes);
        Assert.True(new SetWrittenPitchCommand(0, 2).Apply(score).Success);
        var bars = score.Tracks[0].Staves[0].Bars;
        var saved = EditTestHelper.SavedContent(score);

        int signsOnEveryNote = Sharps(score);
        var shown = WrittenKeySignature.Show(bars);
        int signsInTheKey = Sharps(score);
        Assert.All(bars, bar => Assert.Equal(KeySignature.D, bar.KeySignature));
        WrittenKeySignature.Restore(shown);

        Assert.Equal(4, signsOnEveryNote);
        Assert.Equal(2, signsInTheKey);
        Assert.All(bars, bar => Assert.Equal(KeySignature.C, bar.KeySignature));
        Assert.Equal(saved, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void TheEditorPage_ShowsTheWrittenKey_NotInConcertPitch_AndPutsTheSongsKeyBack()
    {
        var score = TestSongs.FromAlphaTex(Notes);
        Assert.True(new SetWrittenPitchCommand(0, 2).Apply(score).Success);

        foreach (bool concertPitch in new[] { false, true })
        {
            using var page = new EditorPage(score, [0], EditorLayout.Page, 1200, concertPitch: concertPitch);
            var line = page.DrawWindow(0)[0];

            Assert.Equal(!concertPitch, line.Fields.Any(field => field.Kind == FieldKind.KeySignature));
            Assert.All(score.Tracks[0].Staves[0].Bars, bar => Assert.Equal(KeySignature.C, bar.KeySignature));
        }
    }
}
