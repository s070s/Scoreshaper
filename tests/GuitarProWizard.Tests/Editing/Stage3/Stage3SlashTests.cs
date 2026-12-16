using AlphaTab.Model;
using AlphaTab.Rendering.Utils;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing.Stage3;

/// <summary>
/// SS-ED3-RHY-SLASH: Make slashes and Back to notes on the selected beats; a Guitar Pro save keeps the beat slash (probes TXT-028, NOT-026 part) and the notes under it,
/// one undo step. Slash rows, numbered notation, notehead schemes and slashes above or below the staff are lost by the file and are not built.
/// </summary>
[Collection(AlphaTabCollection.Name)]
public class Stage3SlashTests
{
    private const string TwoVoices =
        "\\title \"T\" . \\track \"G\" :4 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 | \\voice :4 7.5 7.5 7.5 7.5 | r.1 |";

    private static Beat BeatOf(Score score, int bar, int voice, int beat) => score.Tracks[0].Staves[0].Bars[bar].Voices[voice].Beats[beat];

    private static SelectedItem Item(int bar, int voice, int beat) => new(new BeatPosition(0, 0, bar, voice, beat), null);

    private static List<SelectedItem> FourPlaces() => [Item(0, 0, 0), Item(0, 0, 2), Item(0, 0, 3), Item(0, 1, 1)];

    private static IEnumerable<Beat> AllBeats(Score score) => score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats);

    private static string Slashes(Score score) => string.Join(",", AllBeats(score).Select(beat => SlashTool.Slash.Read(beat) is null ? "-" : "s"));

    /// <summary>The frets and strings of every note: what the song plays.</summary>
    private static string Notes(Score score) => string.Join(",", AllBeats(score).SelectMany(beat => beat.Notes).Select(note => $"{note.String}.{note.Fret}.{note.RealValue}"));

    [Fact]
    public void Slashes_OnTheFirstMiddleAndLastNoteAndASecondVoice_AreKeptByASave_TheNotesStillSound_AndUndoUndoesThem()
    {
        var score = TestSongs.FromAlphaTex(TwoVoices);
        var before = EditTestHelper.SavedContent(score);
        string notes = Notes(score);
        var command = new Stage3MarkCommand(FourPlaces(), SlashTool.Slash, "slash");

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        string applied = Slashes(score);
        Assert.StartsWith("s,-,s,s,-,s,-,-,", applied);
        var reopened = TestSongs.RoundTrip(score);
        Assert.Equal(applied, Slashes(reopened));
        Assert.Equal(notes, Notes(reopened));
        Assert.Equal(notes, Notes(score));
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void TheSaveCheck_KeepsSlashes_WithNoRefusalAndNoWarning()
    {
        var score = TestSongs.FromAlphaTex(TwoVoices);
        Assert.True(new Stage3MarkCommand([Item(0, 0, 0), Item(0, 0, 1)], SlashTool.Slash, "slash").Apply(score).Success);
        var written = Stage2Marks.Read(score);

        var back = Stage2Marks.Read(TestSongs.RoundTrip(score));

        Assert.Equal("", written.LostSentence(back));
        Assert.Empty(written.RoundedParts(back));
    }

    [Fact]
    public void TheTwoLines_AreInTheBarMenu_MakeThenBackIsOneUndoStepEach_AndAMakeAgainSaysNothingChanges()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(TwoVoices), "", SongPlace.New, [], []));
        screen.Selection.SelectRange(BeatOf(screen.Score, 0, 0, 0), BeatOf(screen.Score, 0, 0, 1));
        var barMenu = EditorMenuBar.Menus.Single(menu => menu.Title == "Bar");
        Assert.Contains(barMenu.Items, item => item.Action == EditorAction.MakeSlashes);
        Assert.Contains(barMenu.Items, item => item.Action == EditorAction.BackToNotes);
        var make = EditorTools.Registry.ForId("make-slashes")!;
        var back = EditorTools.Registry.ForId("back-to-notes")!;

        Assert.True(make.Run(screen, ToolValues.Defaults(make.Fields)).Success);
        Assert.StartsWith("s,s,-,-", Slashes(screen.Score));
        Assert.Equal("Undo Add slash", screen.History.UndoText);
        Assert.False(make.Run(screen, ToolValues.Defaults(make.Fields)).Success);
        Assert.True(back.Run(screen, ToolValues.Defaults(back.Fields)).Success);
        Assert.StartsWith("-,-,-,-", Slashes(screen.Score));
        Assert.Equal("Undo Remove slash", screen.History.UndoText);
    }

    [Fact]
    public void ASlashedBeat_IsDrawnAsASlash_NotAsANoteHead()
    {
        var plain = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" \\staff {score} :4 5.6 6.6 7.6 8.6 |");
        var slashed = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" \\staff {score} :4 5.6 6.6 7.6 8.6 |");
        Assert.True(new Stage3MarkCommand([Item(0, 0, 0), Item(0, 0, 1)], SlashTool.Slash, "slash").Apply(slashed).Success);

        var before = Stage3Drawing.Symbols(plain);
        var after = Stage3Drawing.Symbols(slashed);

        Assert.NotEqual(before.Count(symbol => symbol == MusicFontSymbol.NoteheadBlack), after.Count(symbol => symbol == MusicFontSymbol.NoteheadBlack));
    }

    [Fact]
    public void ASlashedBeat_DrawsNoAccidental_WhileTheDrawingHidesIt_AndTheSongIsUnchangedAfterwards()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" \\staff {score} :4 2.6 5.6 5.6 5.6 |");
        Assert.True(new Stage3MarkCommand([Item(0, 0, 0)], SlashTool.Slash, "slash").Apply(score).Success);
        var before = EditTestHelper.SavedContent(score);
        int shownNow = Stage3Drawing.Symbols(score).Count(symbol => symbol == MusicFontSymbol.AccidentalSharp);

        var hidden = SlashedBeatSigns.Hide(score.Tracks[0].Staves[0].Bars);
        int shownWhileHidden = Stage3Drawing.Symbols(score).Count(symbol => symbol == MusicFontSymbol.AccidentalSharp);
        SlashedBeatSigns.Restore(hidden);

        Assert.Equal(1, shownNow); // the sharp of the slashed F is the stray sign
        Assert.Equal(0, shownWhileHidden);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        Assert.Equal(NoteAccidentalMode.Default, BeatOf(score, 0, 0, 0).Notes[0].AccidentalMode);
    }

    [Fact]
    public void APrintedSlash_DrawsNoAccidental_AndTheSongIsUnchangedAfterwards()
    {
        const string Song = "\\title \"T\" . \\track \"G\" \\staff {score} :4 2.6 5.6 5.6 5.6 |";
        var score = TestSongs.FromAlphaTex(Song);
        var withoutSign = TestSongs.FromAlphaTex(Song);
        foreach (var song in new[] { score, withoutSign })
        {
            Assert.True(new Stage3MarkCommand([Item(0, 0, 0)], SlashTool.Slash, "slash").Apply(song).Success);
        }

        BeatOf(withoutSign, 0, 0, 0).Notes[0].AccidentalMode = NoteAccidentalMode.ForceNone;

        var printed = PrintedPictures(score);

        Assert.Equal(PrintedPictures(withoutSign), printed);
        Assert.Equal(NoteAccidentalMode.Default, BeatOf(score, 0, 0, 0).Notes[0].AccidentalMode); // printing changes the staves of the copy it draws, never the signs
    }

    private static List<string> PrintedPictures(Score score) =>
        [.. GuitarProWizard.Core.Sheets.SheetRenderer.Draw(score, new GuitarProWizard.Core.Settings.SheetSettings(), 800).Pieces
            .Select(piece => Convert.ToBase64String(piece.Picture.Serialize().ToArray()))];
}
