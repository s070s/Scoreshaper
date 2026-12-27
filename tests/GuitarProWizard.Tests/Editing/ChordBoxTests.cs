using System.IO.Compression;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Editing.Stage2.Stage2MarkHelper;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Chord boxes: name, strings, frets, first fret and one barre on a beat, kept by a Guitar Pro save and one undo step; from the notes or from a name; deleted with the name.</summary>
[Collection(AlphaTabCollection.Name)]
public class ChordBoxTests
{
    // Beat 1: E minor (E B E G B E), beat 2: one note, beat 3: a rest. A second, 4-string track holds one note.
    private const string Notes = "\\title \"T\" . \\track \"G\" :4 (0.6 2.5 2.4 0.3 0.2 0.1) 5.6 r r | \\track \"B\" \\instrument 33 \\tuning G2 D2 A1 E1 :4 3.4 r r r |";

    private static readonly int[] BarreFrets = [5, 7, 7, 6, 5, 5];

    private static Score Song() => TestSongs.FromAlphaTex(Notes);

    private static Beat BeatOf(Score score, int track, int beat) => score.Tracks[track].Staves[0].Bars[0].Voices[0].Beats[beat];

    private static SelectedItem Item(Score score, int track, int beat) => new(BeatPosition.Of(BeatOf(score, track, beat)), null);

    private static ChordBox Barre() => new("F", BarreFrets, 5, 5);

    /// <summary>The box above each beat of the first track that has one: bar and beat, name, frets (lowest string first), first fret, barre.</summary>
    private static string Boxes(Score score) => string.Join(";", score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats)
        .Select(beat => (Beat: beat, Box: ChordBox.Of(beat.Chord))).Where(entry => entry.Box is not null)
        .Select(entry => $"{entry.Beat.Index + 1}={entry.Box!.Name} {string.Join(",", entry.Box.Frets)} first {entry.Box.FirstFret} barre {BarreText(entry.Box)}"));

    private static string BarreText(ChordBox box) => box.Barre is { } fret ? $"{fret}" : "none";

    [Fact]
    public void ABox_KeepsNameStringsFretsFirstFretAndBarre_ThroughASave_AndIsUndoneByUndo()
    {
        var score = Song();

        string applied = AssertKeptByASaveAndUndoneByUndo(score, new SetChordBoxCommand([Item(score, 0, 0)], Barre()), Boxes);

        Assert.Equal("1=F 5,7,7,6,5,5 first 5 barre 5", applied);
    }

    [Fact]
    public void ABarreFretListedTwiceByAlphaTab_IsOneBarre()
    {
        var chord = new Chord { Name = "F", FirstFret = 1, Strings = [1, 1, 2, 3, 3, 1] };
        chord.BarreFrets.Add(1);
        chord.BarreFrets.Add(1);

        var box = ChordBox.Of(chord)!;

        Assert.Equal(1, box.Barre);
        Assert.Equal([1, 3, 3, 2, 1, 1], box.Frets);
    }

    /// <summary>A beat of the given notes with a box; the frets as alphaTab holds them, the highest string first.</summary>
    private static Score WithBox(string notes, int firstFret, params double[] frets)
    {
        var score = TestSongs.FromAlphaTex($"\\title \"T\" . :4 {notes} r r r |");
        var beat = BeatOf(score, 0, 0);
        beat.Voice.Bar.Staff.AddChord("E5", new Chord { Name = "E5", FirstFret = firstFret, ShowDiagram = true, Strings = [.. frets] });
        beat.ChordId = "E5";
        return score;
    }

    /// <summary>The song as another program saves it: without the app's mark.</summary>
    private static Score FromAnotherProgram(Score score) => ScoreReader.Load(AlphaTabBytes.ExportGuitarPro(score));

    private static Score Saved(Score score) => ScoreReader.Load(GuitarProWriter.ToBytes(score));

    private static string Gpif(byte[] file)
    {
        using var zip = new ZipArchive(new MemoryStream(file));
        using var reader = new StreamReader(zip.GetEntry("Content/score.gpif")!.Open());
        return reader.ReadToEnd();
    }

    [Fact]
    public void OpenStringsOfABoxHighOnTheNeck_OpenAsOpen_AndStaySoThroughASave()
    {
        // The file holds 0, 1, 3, 3, 0, 0 from fret 7 on: alphaTab's writer makes that of these numbers.
        var opened = FromAnotherProgram(WithBox("7.5", 7, 6, 6, 9, 9, 7, 6));

        Assert.Equal("1=E5 0,7,9,9,0,0 first 7 barre none", Boxes(opened));
        Assert.Equal("", ChordBox.Of(BeatOf(opened, 0, 0).Chord)!.Problem(6));
        Assert.Equal(Boxes(opened), Boxes(Saved(opened)));
    }

    [Fact]
    public void ABoxMadeInTheApp_IsSavedWithoutANegativeFret()
    {
        var score = WithBox("7.5", 7, 0, 0, 9, 9, 7, 0);

        byte[] file = GuitarProWriter.ToBytes(score);

        Assert.DoesNotContain("fret=\"-", Gpif(file), StringComparison.Ordinal);
        Assert.Equal("1=E5 0,7,9,9,0,0 first 7 barre none", Boxes(ScoreReader.Load(file)));
    }

    [Fact]
    public void ATranspose_MovesTheOpenStringsOfAHighBox_AsThoseOfABoxOnTheFirstFret()
    {
        var opened = FromAnotherProgram(WithBox("7.5", 7, 6, 6, 9, 9, 7, 6));

        Repitcher.Apply(opened, new PitchPlan { Semitones = 2 });

        Assert.Equal([2, 9, 11, 11, 2, 2], ChordBox.Of(BeatOf(opened, 0, 0).Chord)!.Frets);
    }

    [Fact]
    public void AStringThatIsPlayedOnTheFretBelowTheBox_IsPressed_AndTheBoxStartsThere()
    {
        var opened = FromAnotherProgram(WithBox("6.6", 7, 6, 6, 9, 9, 7, 6));

        Assert.Equal("1=E5 6,7,9,9,0,0 first 6 barre none", Boxes(opened));
        Assert.Equal(Boxes(opened), Boxes(Saved(opened)));
    }

    [Fact]
    public void InAFileOfTheApp_AnOpenStringStaysOpen_AlsoWhenTheFretBelowTheBoxIsPlayed()
    {
        var score = WithBox("6.6", 7, 0, 0, 9, 9, 7, 0);

        Assert.Equal("1=E5 0,7,9,9,0,0 first 7 barre none", Boxes(Saved(score)));
    }

    [Fact]
    public void ADotBelowTheFirstFret_MovesTheFirstFretDown()
    {
        var opened = FromAnotherProgram(WithBox("7.5", 7, 0, 0, 9, 9, 5, 0));

        Assert.Equal("1=E5 0,5,9,9,0,0 first 5 barre none", Boxes(opened));
    }

    [Fact]
    public void ABoxOnTheFirstFret_KeepsItsFrets()
    {
        var opened = FromAnotherProgram(WithBox("0.6", 1, 0, 0, 0, 2, 2, 0));

        Assert.Equal("1=E5 0,2,2,0,0,0 first 1 barre none", Boxes(opened));
    }

    [Fact]
    public void FromNotes_FillsTheDotsFromTheBeatsStringsAndFrets()
    {
        var score = Song();

        var box = ChordBox.FromNotes(BeatOf(score, 0, 0), "Em");

        Assert.Equal([0, 2, 2, 0, 0, 0], box.Frets);
        Assert.Equal((1, null), (box.FirstFret, box.Barre));
        Assert.Equal("", box.Problem(6));
    }

    [Fact]
    public void FromNotes_OfHighFrets_StartsTheDiagramAtTheLowestFret()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 (7.6 9.5 9.4 8.3) r r r |");

        var box = ChordBox.FromNotes(BeatOf(score, 0, 0), "F#m");

        Assert.Equal([7, 9, 9, 8, -1, -1], box.Frets);
        Assert.Equal(7, box.FirstFret);
    }

    [Fact]
    public void FromAName_IsAShapeOfTheTracksStrings_AndAnUnknownNameStaysEmpty()
    {
        var score = Song();

        var guitar = ChordBox.FromName(score.Tracks[0].Staves[0], "Am");
        var bass = ChordBox.FromName(score.Tracks[1].Staves[0], "Am");
        var unknown = ChordBox.FromName(score.Tracks[0].Staves[0], "Xyz");

        Assert.Equal(6, guitar.Frets.Count);
        Assert.Contains(guitar.Frets, fret => fret >= 0);
        Assert.Equal(4, bass.Frets.Count);
        Assert.Equal([-1, -1, -1, -1, -1, -1], unknown.Frets);
        Assert.Equal("Xyz", unknown.Name);
    }

    [Fact]
    public void AChordBoxOfAShape_PutsTheShapeOnTheBeat_AndTheNotesAreNotChanged()
    {
        var score = Song();
        var box = ChordBox.FromName(score.Tracks[0].Staves[0], "Am");
        var notesBefore = BeatOf(score, 0, 0).Notes.Select(note => (int)note.RealValue).ToList();

        Assert.True(new SetChordBoxCommand([Item(score, 0, 0)], box).Apply(score).Success);

        Assert.Equal("Am", BeatOf(score, 0, 0).Chord!.Name);
        Assert.Equal(notesBefore, BeatOf(score, 0, 0).Notes.Select(note => (int)note.RealValue));
    }

    [Fact]
    public void ABoxNeverChanges_WhenTheNotesChange()
    {
        var score = Song();
        Assert.True(new SetChordBoxCommand([Item(score, 0, 0)], ChordBox.FromNotes(BeatOf(score, 0, 0), "Em")).Apply(score).Success);

        Assert.True(new TransposeNotesCommand([Item(score, 0, 0)], 2).Apply(score).Success);

        // The name moves with the notes; the drawing stays as it was.
        Assert.Equal("1=F#m 0,2,2,0,0,0 first 1 barre none", Boxes(score));
    }

    [Fact]
    public void AnEmptyName_IsRefused_AndSoIsABoxThatDoesNotFitTheTrack()
    {
        var score = Song();

        Assert.Equal("A chord box needs a chord name: type the name first.", new SetChordBoxCommand([Item(score, 0, 0)], Barre() with { Name = "  " }).Apply(score).Message);
        Assert.Equal("This track has 6 strings, so the chord box needs 6 frets.", new SetChordBoxCommand([Item(score, 0, 0)], Barre() with { Frets = [0, 0, 0, 0] }).Apply(score).Message);
        Assert.Equal("The first fret of a chord box is from 1 to 24.", new SetChordBoxCommand([Item(score, 0, 0)], Barre() with { FirstFret = 25 }).Apply(score).Message);
        Assert.Equal("The first fret of a chord box is from 1 to 24.", new SetChordBoxCommand([Item(score, 0, 0)], Barre() with { FirstFret = 0 }).Apply(score).Message);
        Assert.Equal("A fret of a chord box is from 0 (open) to 24.", new SetChordBoxCommand([Item(score, 0, 0)], Barre() with { Frets = [25, 0, 0, 0, 0, 0] }).Apply(score).Message);
        Assert.Equal("", Boxes(score));
    }

    [Fact]
    public void EmptySpace_IsRefused_AndOtherBeatsOfTheSelectionGetTheBox()
    {
        var score = Song();
        BeatOf(score, 0, 2).IsEmpty = true;

        Assert.Equal("A chord box goes on a note or a rest.", new SetChordBoxCommand([Item(score, 0, 2)], Barre()).Apply(score).Message);
        var result = new SetChordBoxCommand([Item(score, 0, 0), Item(score, 0, 2)], Barre()).Apply(score);

        Assert.True(result.Success);
        Assert.Equal("1 beat is empty space and got no chord box.", result.Message);
        Assert.Equal("1=F 5,7,7,6,5,5 first 5 barre 5", Boxes(score));
    }

    [Fact]
    public void ABoxOnARest_IsKeptByASave_AndUndoneByUndo()
    {
        var score = Song();

        string applied = AssertKeptByASaveAndUndoneByUndo(score, new SetChordBoxCommand([Item(score, 0, 2)], Barre()), Boxes);

        Assert.Equal("3=F 5,7,7,6,5,5 first 5 barre 5", applied);
    }

    [Fact]
    public void AnEmptyName_TakesOffADiagramThatHasNoName_AndUndoPutsItBack()
    {
        var score = WithNamelessBox();
        var history = new EditHistory(score);
        var before = EditTestHelper.SavedContent(score);

        var result = history.Do(new SetChordNameCommand([Item(score, 0, 0)], ""));

        Assert.True(result.Success, result.Message);
        Assert.Null(BeatOf(score, 0, 0).Chord);
        Assert.True(history.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        Assert.NotNull(BeatOf(score, 0, 0).Chord);
    }

    [Fact]
    public void GoingOnToTheNextBeat_WithTheNameLeftEmpty_KeepsADiagramThatHasNoName()
    {
        var screen = new EditorScreen(new EditorSong(WithNamelessBox(), "", SongPlace.New, [], []));
        var values = ToolValues.Defaults(ChordNameTool.Fields).With("next", ToolField.ToggleText(true));

        var result = ChordNameTool.Run(screen, values);

        Assert.True(result.Success, result.Message);
        Assert.NotNull(BeatOf(screen.Score, 0, 0).Chord);
        Assert.Equal(0, screen.History.UndoSteps);
    }

    private static Score WithNamelessBox()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 7.5 r r r |");
        var beat = BeatOf(score, 0, 0);
        beat.Voice.Bar.Staff.AddChord("box", new Chord { Name = "", FirstFret = 1, ShowDiagram = true, Strings = [-1, -1, -1, -1, 3, -1] });
        beat.ChordId = "box";
        return score;
    }

    [Fact]
    public void DeletingTheChordName_DeletesTheBoxToo_AndUndoPutsBothBack()
    {
        var score = Song();
        Assert.True(new SetChordBoxCommand([Item(score, 0, 0)], Barre()).Apply(score).Success);
        var deleting = new SetChordNameCommand([Item(score, 0, 0)], "");

        Assert.True(deleting.Apply(score).Success);

        Assert.Null(BeatOf(score, 0, 0).Chord);
        deleting.Undo(score);
        Assert.Equal("1=F 5,7,7,6,5,5 first 5 barre 5", Boxes(score));
    }

    [Fact]
    public void ABoxOnATrackWithFourStrings_NeedsFourFrets()
    {
        var score = Song();
        var box = ChordBox.FromNotes(BeatOf(score, 1, 0), "C");

        Assert.Equal(4, box.Frets.Count);
        Assert.True(new SetChordBoxCommand([Item(score, 1, 0)], box).Apply(score).Success);
        Assert.Equal(box.Frets, ChordBox.Of(BeatOf(TestSongs.RoundTrip(score), 1, 0).Chord)!.Frets);
    }

    private const string OneDotSentence = "The barre on fret 1 needs a dot on fret 1 on at least two strings.";

    [Theory]
    [InlineData(new[] { -1, -1, 3, 2, -1, -1 })]
    [InlineData(new[] { 1, 3, 3, 2, -1, -1 })]
    public void ABarreWithFewerThanTwoDotsOnItsFret_IsRefusedWithASentence(int[] frets)
    {
        var score = Song();

        var result = new SetChordBoxCommand([Item(score, 0, 0)], new ChordBox("F", frets, 1, 1)).Apply(score);

        Assert.False(result.Success);
        Assert.Equal(OneDotSentence, result.Message);
    }

    [Fact]
    public void ABarreWithTwoDotsOnItsFret_IsKeptByASave()
    {
        var score = Song();

        string applied = AssertKeptByASaveAndUndoneByUndo(score, new SetChordBoxCommand([Item(score, 0, 0)], new ChordBox("F", [1, 3, 3, 2, 1, -1], 1, 1)), Boxes);

        Assert.Equal("1=F 1,3,3,2,1,-1 first 1 barre 1", applied);
    }

    [Fact]
    public void ASongThatHasABarreWithOneDot_SavesAndNamesTheBarInTheWarning()
    {
        var score = Song();
        var chord = new Chord { Name = "F", FirstFret = 1, ShowDiagram = true, Strings = [-1, -1, 2, 3, 3, 1] };
        chord.BarreFrets.Add(1);
        var beat = BeatOf(score, 0, 0);
        beat.Voice.Bar.Staff.AddChord("one-dot", chord);
        beat.ChordId = "one-dot";

        var written = Stage2Marks.Read(score);
        var reopened = Stage2Marks.Read(TestSongs.RoundTrip(score));

        Assert.Equal("", written.LostSentence(reopened));
        Assert.Equal(["A barre with fewer than two dots on its fret is left out (bar 1)"], written.RoundedParts(reopened));
    }

    // A box high up the neck, as a file can have it: first fret 29, dots on 29, 29, 31 and 29 (the highest string first).
    private static Score HighBox() => WithBox("5.6", 29, 29, 29, 31, 29, -1, -1);

    [Fact]
    public void ABoxAboveFret24_OpensWithItsDots_IsWrittenAgainUnderANewName_AndKeptByASave()
    {
        var score = HighBox();
        var state = new ChordBoxWindowState(BeatOf(score, 0, 0)) { Name = "G5" };

        Assert.Equal(29, state.FirstFret);
        Assert.Equal((int?)3, state.DotRow(3));
        Assert.Equal((int?)1, state.DotRow(2));
        Assert.True(state.SetFirstFret(29).Success);
        state.SetBarre(29);
        Assert.Contains(31, state.BarreChoices);
        Assert.Equal("", state.Problem());

        var command = new SetChordBoxCommand([Item(score, 0, 0)], state.ToBox());
        string applied = AssertKeptByASaveAndUndoneByUndo(score, command, Boxes);

        Assert.Contains("G5", applied);
        Assert.Contains("31", applied);
    }

    [Fact]
    public void ABoxAboveFret24_RefusesAFretAboveItsOwnHighest_AndANewBoxStillStopsAt24()
    {
        var score = HighBox();
        var higher = new ChordBox("G5", [-1, -1, 29, 32, 29, 29], 29, null);
        var ordinary = new ChordBox("Am", [-1, -1, -1, -1, -1, 25], 21, null);

        Assert.Equal("A fret of a chord box is from 0 (open) to 31.", new SetChordBoxCommand([Item(score, 0, 0)], higher).Apply(score).Message);
        Assert.Equal("A fret of a chord box is from 0 (open) to 24.", new SetChordBoxCommand([Item(score, 0, 1)], ordinary).Apply(score).Message);
    }

    [Fact]
    public void ABoxThatIsSwitchedOff_DoesNotRaiseTheLimit()
    {
        var score = HighBox();
        BeatOf(score, 0, 0).Chord!.ShowDiagram = false;
        var high = new ChordBox("G5", [-1, -1, 29, 31, 29, 29], 29, null);

        var result = new SetChordBoxCommand([Item(score, 0, 0)], high).Apply(score);

        Assert.Equal("A fret of a chord box is from 0 (open) to 24.", result.Message);
    }
}
