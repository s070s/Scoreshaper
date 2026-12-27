using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

[Collection(AlphaTabCollection.Name)]
public class SpellBlackKeysTests
{
    private static EditorScreen Open(string song) => new(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));

    private static Beat BeatAt(Score score, int beat, int bar = 0, int track = 0) => score.Tracks[track].Staves[0].Bars[bar].Voices[0].Beats[beat];

    private const string Bar = "\\title \"T\" . :4 8.6 9.6 1.6 6.6 |";
    private const string Naturals = "\\title \"T\" . :4 0.6 2.5 r r |";

    private static EditResult Spell(EditorScreen screen, string label)
    {
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        var toolbar = new EditorToolbar(screen);
        var menu = new EditorMenu(screen, toolbar, new EditorKeyActions(screen, toolbar));
        return menu.Items(MenuTarget.Note).Single(item => item.Label == "Accidental").Children!.Single(item => item.Label == label).Run!();
    }

    private static List<NoteAccidentalMode> Signs(Score score) =>
        [.. score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.SelectMany(beat => beat.Notes).Select(note => note.AccidentalMode)];

    [Theory]
    [InlineData("Spell sharp", NoteAccidentalMode.ForceSharp)]
    [InlineData("Spell flat", NoteAccidentalMode.ForceFlat)]
    public void ABar_ChangesOnlyTheBlackKeys_AndOneUndoTakesItBack(string label, NoteAccidentalMode sign)
    {
        var screen = Open(Bar);
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        var before = EditTestHelper.SavedContent(screen.Score);
        var plain = Signs(screen.Score);

        var result = Spell(screen, label);

        Assert.True(result.Success, result.Message);
        Assert.Equal([plain[0], sign, plain[2], sign], Signs(screen.Score));
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.Equal(sign, Signs(TestSongs.RoundTrip(screen.Score))[1]);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Theory]
    [InlineData("Spell sharp", "E sharp or B sharp")]
    [InlineData("Spell flat", "F flat or C flat")]
    public void ASelectionOfNaturalNotes_IsRefused(string label, string names)
    {
        var screen = Open(Naturals);
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);

        var result = Spell(screen, label);

        Assert.False(result.Success);
        Assert.Equal($"The selected notes are natural notes and stay as they are. To write {names}, choose one single note.", result.Message);
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void ASignOfTheOtherKindOnANaturalNote_ComesOff_AndASecondRunAddsNoStep()
    {
        var screen = Open(Naturals);
        var e = BeatAt(screen.Score, 0).Notes[0];
        e.AccidentalMode = NoteAccidentalMode.ForceFlat;
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);

        Assert.True(Spell(screen, "Spell sharp").Success);
        Assert.Equal(NoteAccidentalMode.Default, e.AccidentalMode);
        Assert.False(Spell(screen, "Spell sharp").Success);
        Assert.Equal(1, screen.History.UndoSteps);
    }

    [Fact]
    public void OneSingleC_CanBecomeBSharp_AndASecondTimeIsRefused()
    {
        var screen = Open("\\title \"T\" . :4 8.6 r r r |");

        Assert.True(Spell(screen, "Spell sharp").Success);
        Assert.Equal(NoteAccidentalMode.ForceSharp, BeatAt(screen.Score, 0).Notes[0].AccidentalMode);
        var again = Spell(screen, "Spell sharp");

        Assert.Equal("The selected notes are written so already.", again.Message);
        Assert.Equal(1, screen.History.UndoSteps);
    }

    [Theory]
    [InlineData("Spell sharp", "This note has no name with a sharp.")]
    [InlineData("Spell flat", "This note has no name with a flat.")]
    public void OneSingleD_IsRefused(string label, string sentence)
    {
        var screen = Open("\\title \"T\" . :4 10.6 r r r |");

        var result = Spell(screen, label);

        Assert.Equal(sentence, result.Message);
        Assert.Equal(0, screen.History.UndoSteps);
    }
}
