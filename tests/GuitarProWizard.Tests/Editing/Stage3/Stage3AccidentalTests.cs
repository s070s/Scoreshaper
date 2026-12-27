using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing.Stage3;

/// <summary>
/// SS-ED3-MARK-ACCIDENTAL: the selected notes show their accidental, show none, or follow the key; the shown sign is kept by a Guitar Pro save, "none" comes back as a natural
/// sign and the save check says so; one undo step; the sound is the same. Brackets are not built (alphaTab has no field).
/// </summary>
[Collection(AlphaTabCollection.Name)]
public class Stage3AccidentalTests
{
    // Open string 6 is E (white key); fret 1 on string 6 is F, fret 2 is F# (black key).
    private const string Song = "\\title \"T\" . \\track \"G\" :4 0.6 2.6 3.6 r | 0.6 2.6 3.6 r |";

    private const string Drums = "\\title \"T\" . \\track \"D\" \\instrument percussion :4 42 38 42 38 |";

    private static Beat BeatOf(Score score, int bar, int beat) => score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[beat];

    private static SelectedItem Item(int bar, int beat) => new(new BeatPosition(0, 0, bar, 0, beat), null);

    private static string Modes(Score score) => string.Join(",", score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats)
        .Select(beat => beat.Notes.Count == 0 ? "-" : beat.Notes[0].AccidentalMode.ToString()));

    [Fact]
    public void Shown_WritesANaturalForAWhiteKeyAndASharpForABlackKey_IsKeptByASave_AndUndone()
    {
        var score = TestSongs.FromAlphaTex(Song);
        var before = EditTestHelper.SavedContent(score);
        var command = new AccidentalCommand([Item(0, 0), Item(0, 1), Item(0, 2)], AccidentalShow.Shown);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        string expected = "ForceNatural,ForceSharp,ForceNatural,-,Default,Default,Default,-";
        Assert.Equal(expected, Modes(score));
        // The file keeps the sign of bar 1 (the reader also gives the same pitches of bar 2 the same sign, so only bar 1 is compared).
        Assert.Equal(expected[..38], Modes(TestSongs.RoundTrip(score))[..38]);
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void Shown_InAFlatKey_WritesAFlatForABlackKey()
    {
        var score = TestSongs.FromAlphaTex(Song);
        score.MasterBars[0].KeySignature = KeySignature.F;
        score.Tracks[0].Staves[0].Bars[0].KeySignature = KeySignature.F;

        Assert.True(new AccidentalCommand([Item(0, 1)], AccidentalShow.Shown).Apply(score).Success);

        Assert.Equal("Default,ForceFlat,Default,-,Default,Default,Default,-", Modes(score));
    }

    [Fact]
    public void None_IsRoundedByASave_TheSaveCheckWarnsAndDoesNotRefuse_AndAsTheKeySaysTakesItOff()
    {
        var score = TestSongs.FromAlphaTex(Song);
        Assert.True(new AccidentalCommand([Item(0, 0), Item(1, 1)], AccidentalShow.None).Apply(score).Success);
        var marks = Stage2Marks.Read(score);

        var back = Stage2Marks.Read(TestSongs.RoundTrip(score));

        Assert.Equal("ForceNone,Default,Default,-,Default,ForceNone,Default,-", Modes(score));
        Assert.Equal("", marks.LostSentence(back));
        Assert.Equal(["hidden accidental came back as a natural sign (2 beats)"], marks.RoundedParts(back));
        Assert.True(new AccidentalCommand([Item(0, 0), Item(1, 1)], AccidentalShow.Automatic).Apply(score).Success);
        Assert.Equal("Default,Default,Default,-,Default,Default,Default,-", Modes(score));
    }

    [Fact]
    public void ACourtesySign_AfterAReopen_GivesNoFalseWarningOrRefusalOnTheSecondSave()
    {
        // The reader gives the same pitches of later bars the sign too; only the marked notes count for the save check.
        var score = TestSongs.FromAlphaTex(Song);
        Assert.True(new AccidentalCommand([Item(0, 1)], AccidentalShow.Shown).Apply(score).Success);
        var marks = Stage2Marks.Read(score);
        var reopened = TestSongs.RoundTrip(score);

        var back = Stage2Marks.Read(reopened);

        Assert.Equal("", marks.LostSentence(back));
        Assert.Empty(marks.RoundedParts(back));
        var secondSave = Stage2Marks.Read(reopened);
        var reopenedAgain = Stage2Marks.Read(TestSongs.RoundTrip(reopened));
        Assert.Equal("", secondSave.LostSentence(reopenedAgain));
        Assert.Empty(secondSave.RoundedParts(reopenedAgain));
    }

    [Fact]
    public void ASongSavedAndReopened_HasASignForcedOnEveryNote_AndAsTheKeySaysCountsThemAsDrawnLikeTheKeySays()
    {
        var reopened = TestSongs.RoundTrip(TestSongs.FromAlphaTex(Song));
        Assert.StartsWith("ForceNatural,ForceSharp,ForceNatural,-", Modes(reopened));
        var before = EditTestHelper.SavedContent(reopened);

        var result = new AccidentalCommand([Item(0, 0), Item(0, 1), Item(0, 2)], AccidentalShow.Automatic).Apply(reopened);

        Assert.False(result.Success);
        Assert.Equal("The selected notes show their accidental like this already.", result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(reopened));
    }

    [Fact]
    public void AsTheKeySays_StillWritesANoteWithAHiddenSignOrADifferentSpelling()
    {
        var reopened = TestSongs.RoundTrip(TestSongs.FromAlphaTex(Song));
        reopened.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[1].Notes[0].AccidentalMode = NoteAccidentalMode.ForceFlat;
        reopened.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[2].Notes[0].AccidentalMode = NoteAccidentalMode.ForceNone;

        Assert.True(new AccidentalCommand([Item(0, 1)], AccidentalShow.Automatic).Apply(reopened).Success);
        Assert.True(new AccidentalCommand([Item(0, 2)], AccidentalShow.Automatic).Apply(reopened).Success);

        Assert.StartsWith("ForceNatural,Default,Default,-", Modes(reopened));
    }

    [Fact]
    public void ShownIsNotOffered_BecauseItDrawsNoSignThatTheKeyAndTheBarDoNotGiveAnyway_AsAlphaTabHasNoCourtesySign()
    {
        // alphaTab 1.8.4 draws a sign only where the key and the bar do not already give it, so "Shown" never adds a drawn sign (measured here): the dialog does not offer it.
        var score = TestSongs.FromAlphaTex(Song);
        var plain = Stage3Drawing.Symbols(score);
        Assert.True(new AccidentalCommand([Item(0, 0), Item(0, 1), Item(0, 2)], AccidentalShow.Shown).Apply(score).Success);

        Assert.Equal(plain, Stage3Drawing.Symbols(score));
        Assert.Equal(2, plain.Count(symbol => symbol == MusicFontSymbol.AccidentalSharp));
        Assert.DoesNotContain(MusicFontSymbol.AccidentalNatural, plain);
        Assert.Equal("No sign|As the key says", string.Join("|", EditorTools.Registry.ForId("show-accidental")!.Fields.Single().Choices!));
    }

    [Fact]
    public void ShowingTwice_SaysThereIsNothingToChange_AndADrumTrackIsRefused()
    {
        var score = TestSongs.FromAlphaTex(Song);
        Assert.True(new AccidentalCommand([Item(0, 0)], AccidentalShow.Shown).Apply(score).Success);

        Assert.False(new AccidentalCommand([Item(0, 0)], AccidentalShow.Shown).Apply(score).Success);
        Assert.False(new AccidentalCommand([new SelectedItem(new BeatPosition(0, 0, 0, 0, 0), null)], AccidentalShow.None).Apply(TestSongs.FromAlphaTex(Drums)).Success);
    }

    [Fact]
    public void TheDialogLine_IsOnTheMarksMenu_AndRunsOnTheSelection()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(Song), "", SongPlace.New, [], []));
        screen.Selection.SelectRange(BeatOf(screen.Score, 0, 0), BeatOf(screen.Score, 0, 1));
        var tool = EditorTools.Registry.ForId("show-accidental")!;

        Assert.Contains("show-accidental", TechniqueMenu.Groups.Single(group => group.Title == "Marks").ToolIds);
        Assert.True(tool.Run(screen, ToolValues.Defaults(tool.Fields)).Success);
        Assert.Equal("ForceNone,ForceNone,Default,-,Default,Default,Default,-", Modes(screen.Score));
    }

    // Beat 1 is a C sharp (fret 4 on the A string), beat 2 a B (the open B string).
    private const string SharpAndB = "\\title \"T\" . \\track \"G\" :4 4.5 0.2 r r |";

    [Theory]
    [InlineData(KeySignature.F, -2, 0, NoteAccidentalMode.ForceFlat)]
    [InlineData(KeySignature.Bb, -9, 0, NoteAccidentalMode.ForceFlat)]
    [InlineData(KeySignature.Gb, -12, 1, NoteAccidentalMode.ForceNatural)]
    public void AsTheKeySays_LooksAtTheNoteAsTheStaffWritesIt(KeySignature key, int shift, int beat, NoteAccidentalMode forced)
    {
        var score = TestSongs.FromAlphaTex(SharpAndB);
        var bar = score.Tracks[0].Staves[0].Bars[0];
        score.MasterBars[0].KeySignature = key;
        bar.KeySignature = key;
        bar.Staff.DisplayTranspositionPitch = shift;
        BeatOf(score, 0, beat).Notes[0].AccidentalMode = forced;

        var result = new AccidentalCommand([Item(0, beat)], AccidentalShow.Automatic).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(NoteAccidentalMode.Default, BeatOf(score, 0, beat).Notes[0].AccidentalMode);
    }
}
