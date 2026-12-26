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

        var hidden = SlashDrawing.Hide(score.Tracks[0].Staves[0].Bars);
        int shownWhileHidden = Stage3Drawing.Symbols(score).Count(symbol => symbol == MusicFontSymbol.AccidentalSharp);
        SlashDrawing.Restore(hidden);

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

    private static void SlashEveryBeat(Score score)
    {
        var beats = score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats);
        foreach (var beat in beats.Where(beat => !beat.IsRest))
        {
            beat.Slashed = true;
        }
    }

    private static void ShowStaves(Score score, bool notes, bool tab)
    {
        score.Tracks[0].Staves[0].ShowStandardNotation = notes;
        score.Tracks[0].Staves[0].ShowTablature = tab;
    }

    private static void DrawEditorPage(Score score)
    {
        using var page = new EditorPage(score, [0], EditorLayout.Page, 1200);
        Assert.NotEmpty(page.DrawWindow(0, score.MasterBars.Count));
    }

    private const string EveryLength = "\\title \"T\" . \\track \"G\" :4 3.6 3.6 3.6 3.6 | :8 3.6 3.6 3.6 3.6 3.6 3.6 3.6 3.6 | :2 3.6 3.6 | :2 3.6{d} :4 3.6 |";

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void SlashesOfEveryLength_DrawOnEveryKindOfStaff_AndTheSongStaysTheSame(bool notes, bool tab)
    {
        var score = TestSongs.FromAlphaTex(EveryLength);
        SlashEveryBeat(score);
        ShowStaves(score, notes, tab);
        var before = EditTestHelper.SavedContent(score);

        DrawEditorPage(score);

        Assert.Equal(before, EditTestHelper.SavedContent(score));
        Assert.True(BeatOf(score, 0, 0, 0).Slashed);
    }

    [Theory]
    [InlineData("NotesOnly")]
    [InlineData("TabOnly")]
    [InlineData("NotesAndTab")]
    public void ASheetAndPrint_OfSlashes_AreDrawnForEveryChoiceOfStaves(string staves)
    {
        var score = TestSongs.FromAlphaTex(EveryLength);
        SlashEveryBeat(score);
        byte[] part = GuitarProWizard.Core.Export.GuitarProWriter.ToBytes(score);
        var sheet = new GuitarProWizard.Core.Settings.SheetSettings { Staves = Enum.Parse<GuitarProWizard.Core.Settings.SheetStaves>(staves) };

        var drawing = GuitarProWizard.Core.Sheets.SheetWriter.Draw(part, sheet);
        var printed = GuitarProWizard.Core.Sheets.SheetWriter.Make(part, new GuitarProWizard.Core.Sheets.SheetHeading("T", "", ""), sheet);

        Assert.NotEmpty(drawing.Pieces);
        Assert.True(printed.PageCount > 0);
    }

    [Fact]
    public void MakeSlashes_OnATrackThatShowsOnlyTheTab_SaysThatSlashesNeedTheStandardStaff()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(TwoVoices), "", SongPlace.New, [], []));
        ShowStaves(screen.Score, notes: false, tab: true);
        screen.Selection.SelectRange(BeatOf(screen.Score, 0, 0, 0), BeatOf(screen.Score, 0, 0, 1));
        var make = EditorTools.Registry.ForId("make-slashes")!;

        var result = make.Run(screen, ToolValues.Defaults(make.Fields));

        Assert.True(result.Success);
        Assert.Equal("Slashes are drawn on the standard staff only. This track shows only the tab.", result.Message);
    }

    /// <summary>The first bar is a low power chord as a slash, dotted as given; the staff shows the notes only.</summary>
    private static Score DottedSlash(string clef, string dots)
    {
        var score = TestSongs.FromAlphaTex($"\\title \"T\" . \\track \"G\" \\staff {{score}} \\clef {clef} :2 (0.6 2.5){{{dots}}} :4 r |");
        BeatOf(score, 0, 0, 0).Slashed = true;
        return score;
    }

    [Theory]
    [InlineData("G2", "d", 1)]
    [InlineData("F4", "d", 1)]
    [InlineData("G2", "dd", 2)]
    public void ADottedSlash_DrawsItsDotsBesideTheSlash_AndTheSongStaysTheSame(string clef, string dots, int count)
    {
        var score = DottedSlash(clef, dots);
        var before = EditTestHelper.SavedContent(score);

        var hidden = SlashDrawing.Hide(score.Tracks[0].Staves[0].Bars);
        var places = Stage3Drawing.Places(score);
        SlashDrawing.Restore(hidden);

        var slash = places.First(place => place.Symbol.ToString().Contains("Slash", StringComparison.Ordinal));
        var drawnDots = places.Where(place => place.Symbol == MusicFontSymbol.AugmentationDot).ToList();
        Assert.Equal(count, drawnDots.Count);
        double oneStaffSpace = GuitarProWizard.Core.Sheets.SheetRenderer.StaffHeight / 4;
        Assert.All(drawnDots, dot => Assert.InRange(Math.Abs(dot.Y - slash.Y), 0, oneStaffSpace));
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Theory]
    [InlineData("g")]
    [InlineData("ph")]
    [InlineData("b (0 4)")]
    [InlineData("lf 2")]
    public void ASlashedNote_DrawsNoMarkOfTheHiddenNote(string mark)
    {
        var marked = TestSongs.FromAlphaTex($"\\title \"T\" . \\track \"G\" :4 3.3{{{mark}}} 5.6 5.6 5.6 |");
        var plain = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" :4 3.3 5.6 5.6 5.6 |");
        BeatOf(marked, 0, 0, 0).Slashed = true;
        BeatOf(plain, 0, 0, 0).Slashed = true;

        Assert.Equal(PrintedPictures(plain), PrintedPictures(marked));

        // Read after the printing: a print changes the staves of the score it draws.
        var before = EditTestHelper.SavedContent(marked);
        var hidden = SlashDrawing.Hide(marked.Tracks[0].Staves[0].Bars);
        SlashDrawing.Restore(hidden);
        Assert.Equal(before, EditTestHelper.SavedContent(marked));
    }

    [Theory]
    [InlineData(true, false, false)]
    [InlineData(true, false, true)]
    [InlineData(false, true, false)]
    [InlineData(false, true, true)]
    [InlineData(true, true, false)]
    [InlineData(true, true, true)]
    public void ADottedSlashTiedOverTheBarLine_IsDrawn_AndTheSongStaysTheSame(bool notes, bool tab, bool secondSlashed)
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" :4 r :2 (7.6 9.5){d} | :2 (-.6 -.5){d} :4 r |");
        BeatOf(score, 0, 0, 1).Slashed = true;
        BeatOf(score, 1, 0, 0).Slashed = secondSlashed;
        ShowStaves(score, notes, tab);
        var before = EditTestHelper.SavedContent(score);

        DrawEditorPage(score);

        Assert.Equal(before, EditTestHelper.SavedContent(score));
        Assert.True(BeatOf(score, 1, 0, 0).Notes[0].IsTieDestination);
    }

    [Theory]
    // A slashed beat tied over the bar line: no number on either beat.
    [InlineData("(7.6 9.5) r r r | (-.6 -.5) r r r |", true, true)]
    // A slashed chord with one held and one new note.
    [InlineData("(7.6 9.5) r r r | (-.6 12.5) r r r |", false, true)]
    // A slashed beat tied to a normal one.
    [InlineData("(7.6 9.5) r r r | (-.6 -.5) r r r |", true, false)]
    public void SlashedBeats_OnStaffAndTab_DrawNoFretNumber(string bars, bool firstSlashed, bool secondSlashed)
    {
        var score = TestSongs.FromAlphaTex($"\\title \"T\" . \\track \"G\" :4 {bars}");
        BeatOf(score, 0, 0, 0).Slashed = firstSlashed;
        BeatOf(score, 1, 0, 0).Slashed = secondSlashed;
        ShowStaves(score, notes: true, tab: true);
        var before = EditTestHelper.SavedContent(score);

        var hidden = SlashDrawing.Hide(score.Tracks[0].Staves[0].Bars);
        var texts = Stage3Drawing.Texts(score);
        SlashDrawing.Restore(hidden);

        int normalBeats = (firstSlashed ? 0 : 1) + (secondSlashed ? 0 : 1);
        // Fret 12 is the new note of a slashed beat: a slash draws no fret number.
        Assert.DoesNotContain("12", texts);
        Assert.True(texts.Count(text => text == "7") <= normalBeats, $"texts: {string.Join(' ', texts)}");
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }
}
