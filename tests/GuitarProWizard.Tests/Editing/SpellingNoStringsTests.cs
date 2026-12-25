using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>R2-B15-004: Spell sharp, flat and natural work on tracks without strings.</summary>
public class SpellingNoStringsTests
{
    private const string Piano = "\\title \"T\" . \\track \"Piano\" \\instrument piano :4 F#4 A#4 C#5 G#4 |";
    private const int FSharp = 66;

    private static EditorScreen Open(string song) => new(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));

    private static EditorMenu Menu(EditorScreen screen)
    {
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        var toolbar = new EditorToolbar(screen);
        return new EditorMenu(screen, toolbar, new EditorKeyActions(screen, toolbar));
    }

    private static MenuEntry SpellFlat(EditorMenu menu) =>
        menu.Items(MenuTarget.Note).Single(item => item.Label == "Accidental").Children!.Single(item => item.Label == "Spell flat");

    private static Note First(Score score) => score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0];

    [Fact]
    public void FSharpOnAPiano_SpelledFlat_KeepsItsPitch_AndOneUndoTakesItBack()
    {
        var score = TestSongs.FromAlphaTex(Piano);
        SpellingCommand Flat() => new(new BeatPosition(0, 0, 0, 0, 0), FSharp, NoteAccidentalMode.ForceFlat);

        EditTestHelper.AssertUndoAndRedo(score, Flat());
        var result = Flat().Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal((NoteAccidentalMode.ForceFlat, FSharp), (First(score).AccidentalMode, (int)First(score).RealValue));
        Assert.Equal(NoteAccidentalMode.ForceFlat, First(TestSongs.RoundTrip(score)).AccidentalMode);
    }

    [Fact]
    public void AWholePianoBar_IsSpelledAtOnce()
    {
        var screen = Open(Piano);
        var menu = Menu(screen);
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);

        var result = SpellFlat(menu).Run!();

        Assert.True(result.Success, result.Message);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.All(screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats, beat => Assert.Equal(NoteAccidentalMode.ForceFlat, beat.Notes[0].AccidentalMode));
    }

    [Fact]
    public void TheNoteUnderTheCursorOfAPiano_IsSpelled_WithNothingSelected()
    {
        var screen = Open(Piano);
        var menu = Menu(screen);
        var beat = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];
        screen.Cursor.MoveTo(beat, StaffKind.Standard, null, FSharp);
        screen.Selection.Clear();

        var result = SpellFlat(menu).Run!();

        Assert.True(result.Success, result.Message);
        Assert.Equal(NoteAccidentalMode.ForceFlat, beat.Notes[0].AccidentalMode);
    }

    [Fact]
    public void ADrumHit_IsRefusedWithASentenceOfItsOwn()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"Drums\" \\instrument percussion :4 36 42 38 42 |");
        var hit = First(score);

        var result = new SpellingCommand(new BeatPosition(0, 0, 0, 0, 0), (int)hit.RealValue, NoteAccidentalMode.ForceSharp).Apply(score);

        Assert.False(result.Success);
        Assert.Equal("A drum hit has no pitch, so it has no sharp or flat.", result.Message);
    }
}
