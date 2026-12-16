using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing.Stage3;

/// <summary>
/// The shared plumbing of every stage 3 mark (<see cref="Stage3Mark"/>), proven with the octave line (a mark the writer keeps) and the dynamic (one it loses
/// for most values): apply and clear on the first, a middle and the last note and on a note of a second voice; one undo step; copy with the notes; the same menu
/// line clears; the save check refuses a lost mark and warns about a rounded one; the hover tip.
/// </summary>
[Collection(AlphaTabCollection.Name)]
public class Stage3MarkTests
{
    // Four notes in voice 1 and four in voice 2, in two bars.
    private const string TwoVoices =
        "\\title \"T\" . \\track \"G\" :4 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 | \\voice :4 7.5 7.5 7.5 7.5 | r.1 |";

    private const string Drums = "\\title \"T\" . \\track \"D\" \\instrument percussion :4 42 38 42 38 |";

    private const string OctaveText = "_8va";

    /// <summary>The octave line, a mark the Guitar Pro writer keeps exactly (probe EXP-007).</summary>
    private static readonly Stage3Mark OctaveLine = new(
        "octave line",
        beat => beat.Ottava == Ottavia.Regular ? null : beat.Ottava.ToString(),
        (beat, value) => beat.Ottava = Enum.Parse<Ottavia>(value),
        beat => beat.Ottava = Ottavia.Regular);

    /// <summary>The dynamic: the writer keeps PPP to FFF and loses the rest (probe EXP-010), so a loud mark is a lost mark.</summary>
    private static readonly Stage3Mark Dynamic = new(
        "dynamic",
        beat => beat.Dynamics == DynamicValue.F ? null : beat.Dynamics.ToString(),
        (beat, value) => beat.Dynamics = Enum.Parse<DynamicValue>(value),
        beat => beat.Dynamics = DynamicValue.F);

    private static Beat BeatOf(Score score, int bar, int voice, int beat) => score.Tracks[0].Staves[0].Bars[bar].Voices[voice].Beats[beat];

    private static SelectedItem Item(int bar, int voice, int beat) => new(new BeatPosition(0, 0, bar, voice, beat), null);

    /// <summary>The first, a middle and the last note of voice 1 in bar 1, and a note of voice 2.</summary>
    private static List<SelectedItem> FourPlaces() => [Item(0, 0, 0), Item(0, 0, 2), Item(0, 0, 3), Item(0, 1, 1)];

    private static string Lines(Score score) => string.Join(",", score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats)
        .Select(beat => OctaveLine.Read(beat) ?? "-"));

    private static Stage2Marks Marks(Score score, params Stage3Mark[] marks) => Stage2Marks.Read(score, marks);

    [Fact]
    public void Apply_OnTheFirstMiddleAndLastNoteAndASecondVoice_IsKeptByASaveAndUndone()
    {
        var score = TestSongs.FromAlphaTex(TwoVoices);
        var before = EditTestHelper.SavedContent(score);
        var command = new Stage3MarkCommand(FourPlaces(), OctaveLine, OctaveText);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        string applied = Lines(score);
        Assert.StartsWith("_8va,-,_8va,_8va,-,_8va,-,-,", applied); // voice 1: first, middle, last; voice 2: its second note
        Assert.Equal(4, applied.Split(',').Count(part => part == OctaveText));
        Assert.Equal(applied, Lines(TestSongs.RoundTrip(score)));
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void Apply_IsOneUndoStep_NamedInPlainWords_AndClearIsOneToo()
    {
        var score = TestSongs.FromAlphaTex(TwoVoices);
        var history = new EditHistory(score);

        Assert.True(history.Do(new Stage3MarkCommand(FourPlaces(), OctaveLine, OctaveText)).Success);
        Assert.Equal("Undo Add octave line", history.UndoText);
        Assert.True(history.Do(new Stage3MarkCommand(FourPlaces(), OctaveLine, null)).Success);
        Assert.Equal("Undo Remove octave line", history.UndoText);
        Assert.Equal(0, Lines(score).Split(',').Count(part => part == OctaveText));

        history.Undo();
        Assert.Equal(4, Lines(score).Split(',').Count(part => part == OctaveText));
        history.Undo();
        Assert.Equal(0, Lines(score).Split(',').Count(part => part == OctaveText));
        Assert.Equal(0, history.UndoSteps);
    }

    [Fact]
    public void ASelectionThatAlreadyHasTheMark_ReportsItInPlainWords()
    {
        var score = TestSongs.FromAlphaTex(TwoVoices);

        Assert.False(new Stage3MarkCommand(FourPlaces(), OctaveLine, null).Apply(score).Success);
        Assert.True(new Stage3MarkCommand(FourPlaces(), OctaveLine, OctaveText).Apply(score).Success);
        var again = new Stage3MarkCommand(FourPlaces(), OctaveLine, OctaveText).Apply(score);

        Assert.False(again.Success);
        Assert.Equal("The selected notes have this octave line already.", again.Message);
    }

    [Fact]
    public void AMarkNotForDrums_IsRefusedOnADrumTrack_WithASentence()
    {
        var score = TestSongs.FromAlphaTex(Drums);
        var notForDrums = OctaveLine with { AppliesToDrums = false };

        var result = new Stage3MarkCommand([new SelectedItem(new BeatPosition(0, 0, 0, 0, 0), null)], notForDrums, OctaveText).Apply(score);

        Assert.False(result.Success);
        Assert.Equal("Octave line does not apply to a drum track.", result.Message);
    }

    [Fact]
    public void CopyAndPaste_CarryTheMarkWithTheNotes_AndPasteUndoesInOneStep()
    {
        var score = TestSongs.FromAlphaTex(TwoVoices);
        Assert.True(new Stage3MarkCommand([Item(0, 0, 1)], OctaveLine, OctaveText).Apply(score).Success);
        var copied = ClipboardContent.Copy(score, [Item(0, 0, 1)], out string problem);
        Assert.Equal("", problem);
        var paste = new PasteCommand(copied!, new BeatPosition(0, 0, 1, 0, 2));

        Assert.True(paste.Apply(score).Success);

        Assert.Equal(OctaveText, OctaveLine.Read(BeatOf(score, 1, 0, 2)));
        Assert.Equal(OctaveText, OctaveLine.Read(BeatOf(TestSongs.RoundTrip(score), 1, 0, 2)));
        paste.Undo(score);
        Assert.Null(OctaveLine.Read(BeatOf(score, 1, 0, 2)));
    }

    [Fact]
    public void TheSameMenuLine_ClearsTheMarkOfASelectionThatHasItAll()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(TwoVoices), "", SongPlace.New, [], []));
        screen.Selection.SelectRange(BeatOf(screen.Score, 0, 0, 0), BeatOf(screen.Score, 0, 0, 1));

        Assert.True(Stage3MarkTool.Run(screen, OctaveLine, OctaveText).Success);
        Assert.Equal(OctaveText, OctaveLine.Read(BeatOf(screen.Score, 0, 0, 1)));
        Assert.True(Stage3MarkTool.Run(screen, OctaveLine, OctaveText).Success);

        Assert.Null(OctaveLine.Read(BeatOf(screen.Score, 0, 0, 0)));
        Assert.Null(OctaveLine.Read(BeatOf(screen.Score, 0, 0, 1)));
    }

    [Fact]
    public void ASave_KeepsAMarkTheWriterKeeps_WithNoRefusalAndNoWarning()
    {
        var score = TestSongs.FromAlphaTex(TwoVoices);
        Assert.True(new Stage3MarkCommand(FourPlaces(), OctaveLine, OctaveText).Apply(score).Success);
        var written = Marks(score, OctaveLine);
        var back = Marks(TestSongs.RoundTrip(score), OctaveLine);

        Assert.Equal("", written.LostSentence(back));
        Assert.Empty(written.RoundedParts(back));
    }

    [Fact]
    public void ASave_RefusesAMarkTheWriterWouldLose_NamingTheMarkAndTheBar()
    {
        var score = TestSongs.FromAlphaTex(TwoVoices);
        Assert.True(new Stage3MarkCommand([Item(1, 0, 2)], Dynamic, nameof(DynamicValue.FFFF)).Apply(score).Success);
        var written = Marks(score, Dynamic);

        string sentence = written.LostSentence(Marks(TestSongs.RoundTrip(score), Dynamic));

        Assert.Equal("The Guitar Pro file would lose the dynamic in bar 2, so nothing was saved.", sentence);
    }

    [Fact]
    public void ASave_OnlyWarns_AboutAMarkDeclaredAsRounded()
    {
        var score = TestSongs.FromAlphaTex(TwoVoices);
        var rounded = Dynamic with { RoundedWhat = "became a plain F" };
        Assert.True(new Stage3MarkCommand([Item(0, 0, 0), Item(0, 0, 1)], rounded, nameof(DynamicValue.SFZ)).Apply(score).Success);
        var written = Marks(score, rounded);
        var back = Marks(TestSongs.RoundTrip(score), rounded);

        Assert.Equal("", written.LostSentence(back));
        Assert.Equal(["dynamic became a plain F (2 beats)"], written.RoundedParts(back));
    }

    [Fact]
    public void TheHoverTip_NamesTheMarksOfABeat_AndIsEmptyWithoutOne()
    {
        var score = TestSongs.FromAlphaTex(TwoVoices);
        Assert.True(new Stage3MarkCommand([Item(0, 0, 0)], OctaveLine, OctaveText).Apply(score).Success);
        Assert.True(new Stage3MarkCommand([Item(0, 0, 0)], Dynamic, nameof(DynamicValue.PP)).Apply(score).Success);
        var both = new[] { OctaveLine, Dynamic };

        Assert.Equal("Octave line: _8va; Dynamic: PP", Stage3Marks.TipFor(BeatOf(score, 0, 0, 0), both));
        Assert.Equal("", Stage3Marks.TipFor(BeatOf(score, 0, 0, 1), both));
        Assert.Equal("Dynamic: PP; Octave line: _8va", Stage3Marks.TipFor(BeatOf(score, 0, 0, 0))); // the real marks, in their registered order
    }
}
