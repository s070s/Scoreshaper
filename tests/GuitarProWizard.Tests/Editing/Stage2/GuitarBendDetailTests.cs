using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Editing.Stage2.Stage2MarkHelper;

namespace GuitarProWizard.Tests.Editing.Stage2;

/// <summary>The Bend dialog's details (SS-ED2-BEND-DETAIL): short notes, bass and keyboard tracks, a slide on the same note, vibrato, the tie, any string, "No bend", and a bend that stays when its note moves.</summary>
[Collection(AlphaTabCollection.Name)]
public class GuitarBendDetailTests
{
    private const string Sixteenths = "\\title \"T\" . \\track \"G\" :16 5.6 6.6 7.6 8.6 :32 5.6 6.6 7.6 8.6 :8 5.6 6.6 |";
    private const string Slides = "\\title \"T\" . \\track \"G\" :4 5.6 6.6 7.6 8.6 |";
    private const string Bass = "\\title \"T\" . \\track \"B\" \\staff {tabs} \\tuning E1 A1 D2 G2 :4 3.4 5.4 7.4 r |";
    private const string Chord = "\\title \"T\" . \\track \"G\" :4 (5.6 5.5 5.4) 6.6 7.6 8.6 |";

    private static GuitarBendSettings Wide(GuitarBendKind kind, int quarters) => new(kind, quarters);

    private static Beat BeatAt(Score score, int beat) => score.Tracks[GuitarTrack].Staves[0].Bars[0].Voices[0].Beats[beat];

    private static string BendOf(Note note) => note.BendPoints is { Count: > 0 } points ? $"{points[0].Value}>{points[^1].Value}" : "none";

    [Fact]
    public void ANoteShorterThanASixteenth_IsRefusedWithItsLengthInTheSentence_AndASixteenthTakesTheBend()
    {
        var score = TestSongs.FromAlphaTex(Sixteenths);

        var sixteenth = new GuitarBendCommand(Beats(GuitarTrack, 0), GuitarBendSettings.Default).Apply(score);
        var thirtySecond = new GuitarBendCommand(Beats(GuitarTrack, 4), GuitarBendSettings.Default).Apply(score);

        Assert.True(sixteenth.Success, sixteenth.Message);
        Assert.False(thirtySecond.Success);
        Assert.Contains("1/32", thirtySecond.Message);
        Assert.Contains("bar 1 beat 5", thirtySecond.Message);
        Assert.Equal("none", BendOf(BeatAt(score, 4).Notes[0]));
    }

    [Fact]
    public void ABassNote_TakesABend_WithTheSameLimitRule()
    {
        var score = TestSongs.FromAlphaTex(Bass);

        var result = new GuitarBendCommand([Beat(GuitarTrack, 0, 1)], GuitarBendSettings.Default).Apply(score);
        var tooHigh = new GuitarBendCommand([Beat(GuitarTrack, 0, 2)], new GuitarBendSettings(GuitarBendKind.Bend, 8)).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.False(tooHigh.Success);
        Assert.Contains("semitones up", tooHigh.Message);
    }

    [Fact]
    public void AKeyboardTrackAndADrumTrack_AreRefusedWithAPlainSentence()
    {
        var score = TestSongs.FromAlphaTex(GuitarAndDrums + " \\track \"P\" \\instrument piano :4 C4 D4 E4 F4 |");

        var piano = new GuitarBendCommand(Beats(2, 0), GuitarBendSettings.Default).Apply(score);
        var drums = new GuitarBendCommand(Beats(DrumTrack, 0), GuitarBendSettings.Default).Apply(score);

        Assert.False(piano.Success);
        Assert.Equal("A keyboard track has no strings, so it has no bends.", piano.Message);
        Assert.False(drums.Success);
        Assert.Equal("A drum track has no bends.", drums.Message);
    }

    [Fact]
    public void ABendOnANoteWithASlide_ReplacesTheSlide_AndSaysSo_AndUndoPutsBothBack()
    {
        var score = TestSongs.FromAlphaTex(Slides);
        Assert.True(new SlideCommand(Beats(GuitarTrack, 0), SlideKind.OutDown).Apply(score).Success);
        var history = new EditHistory(score);

        var result = history.Do(new GuitarBendCommand(Beats(GuitarTrack, 0), GuitarBendSettings.Default));

        Assert.True(result.Success, result.Message);
        Assert.Contains("replaced the slide", result.Message);
        Assert.Equal(SlideOutType.None, BeatAt(score, 0).Notes[0].SlideOutType);
        history.Undo();
        Assert.Equal(SlideOutType.OutDown, BeatAt(score, 0).Notes[0].SlideOutType);
        Assert.Equal("none", BendOf(BeatAt(score, 0).Notes[0]));
    }

    [Fact]
    public void ASlideOnABentNote_ReplacesTheBend_AndSaysSo()
    {
        var score = TestSongs.FromAlphaTex(Slides);
        Assert.True(new GuitarBendCommand(Beats(GuitarTrack, 1), GuitarBendSettings.Default).Apply(score).Success);

        var result = new SlideCommand(Beats(GuitarTrack, 1), SlideKind.InFromBelow).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Contains("replaced the bend", result.Message);
        Assert.Equal("none", BendOf(BeatAt(score, 1).Notes[0]));
        Assert.Equal(SlideInType.IntoFromBelow, BeatAt(score, 1).Notes[0].SlideInType);
    }

    [Fact]
    public void AVibratoOnTheSameNote_Stays_AndTheBendIsKeptByASave()
    {
        var score = TestSongs.FromAlphaTex(Slides);
        BeatAt(score, 2).Notes[0].Vibrato = VibratoType.Slight;

        string applied = AssertKeptByASaveAndUndoneByUndo(score, new GuitarBendCommand(Beats(GuitarTrack, 2), GuitarBendSettings.Default),
            result => $"{BendOf(BeatAt(result, 2).Notes[0])} {BeatAt(result, 2).Notes[0].Vibrato}");

        Assert.Equal("0>4 Slight", applied);
    }

    [Fact]
    public void ABendOnAChord_GoesOnEachSelectedNote_OnAnyStringOfTheTrack()
    {
        var score = TestSongs.FromAlphaTex(Chord);
        var strings = BeatAt(score, 0).Notes.Select(note => (int)note.String).ToList();

        var result = new GuitarBendCommand(Beats(GuitarTrack, 0), GuitarBendSettings.Default).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(3, strings.Count);
        Assert.All(BeatAt(score, 0).Notes, note => Assert.Equal("0>4", BendOf(note)));
    }

    [Fact]
    public void NoBend_TakesTheBendOff_ThroughTheDialog_AndAVibratoStays()
    {
        var score = TestSongs.FromAlphaTex(Slides);
        BeatAt(score, 0).Notes[0].Vibrato = VibratoType.Wide;
        Assert.True(new GuitarBendCommand(Beats(GuitarTrack, 0), GuitarBendSettings.Default).Apply(score).Success);
        var tool = EditorTools.Registry.ForId("guitar-bend")!;
        var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
        screen.Selection.SelectNote(NoteAt(score, GuitarTrack, 0));

        var result = tool.Run(screen, ToolValues.Defaults(tool.Fields).With("type", "No bend"));

        Assert.True(result.Success, result.Message);
        Assert.Equal("none", BendOf(BeatAt(score, 0).Notes[0]));
        Assert.Equal(VibratoType.Wide, BeatAt(score, 0).Notes[0].Vibrato);
        Assert.Contains("No bend", GuitarBendTool.Fields[0].Choices!);
    }

    [Fact]
    public void ABentNote_MovedToAnotherString_KeepsItsBend()
    {
        var score = TestSongs.FromAlphaTex(Slides);
        Assert.True(new GuitarBendCommand(Beats(GuitarTrack, 0), GuitarBendSettings.Default).Apply(score).Success);

        var result = new MoveToStringCommand(new BeatPosition(GuitarTrack, 0, 0, 0, 0), 1, true).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.NotEqual(1, (int)BeatAt(score, 0).Notes[0].String);
        Assert.Equal("0>4", BendOf(BeatAt(score, 0).Notes[0]));
    }

    [Fact]
    public void ABendOnTheFirstNoteOfATie_ShowsOnlyOnThatNote_AfterASave()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" :4 5.6 -.6 7.6 8.6 |");

        string applied = AssertKeptByASaveAndUndoneByUndo(score, new GuitarBendCommand(Beats(GuitarTrack, 0), GuitarBendSettings.Default),
            result => $"{BendOf(BeatAt(result, 0).Notes[0])} {BendOf(BeatAt(result, 1).Notes[0])}");

        Assert.Equal("0>4 none", applied);
    }
}
