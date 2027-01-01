using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Editing.Stage3;

/// <summary>
/// SS-ED3-MARK-HAIRPIN: a crescendo or diminuendo from the first to the last selected note, kept by a Guitar Pro save as a mark on each beat, undone by undo, played as a
/// smooth change of velocity in the MIDI (the notes keep their own velocities); one selected note gives the plain line; hairpins can follow each other; the same line takes the hairpin off.
/// </summary>
[Collection(AlphaTabCollection.Name)]
public class Stage3HairpinTests
{
    private const string TwoVoices =
        "\\title \"T\" . \\track \"G\" :4 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 | \\voice :4 7.5 7.5 7.5 7.5 | r.1 |";

    private static Beat BeatOf(Score score, int bar, int voice, int beat) => score.Tracks[0].Staves[0].Bars[bar].Voices[voice].Beats[beat];

    private static SelectedItem Item(int bar, int voice, int beat) => new(new BeatPosition(0, 0, bar, voice, beat), null);

    private static string Marks(Score score) => string.Join(",", score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats)
        .Select(beat => beat.Crescendo == CrescendoType.None ? "-" : beat.Crescendo.ToString()));

    private static List<int> Velocities(Score score) => [.. score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).Select(beat => NoteFilter.VelocityOf(beat.Notes[0]))];

    [Theory]
    [InlineData(CrescendoType.Crescendo, "Crescendo")]
    [InlineData(CrescendoType.Decrescendo, "Decrescendo")]
    public void AHairpin_RunsFromTheFirstToTheLastSelectedNote_IsKeptByASave_AndUndone(CrescendoType type, string word)
    {
        var score = TestSongs.FromAlphaTex(TwoVoices);
        var before = EditTestHelper.SavedContent(score);
        var command = new HairpinCommand([Item(0, 0, 1), Item(1, 0, 1)], type);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        string expected = $"-,{word},{word},{word},{word},{word},-,-";
        Assert.Equal(expected, Marks(score));
        Assert.Equal(expected, Marks(TestSongs.RoundTrip(score)));
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        Assert.Equal("-,-,-,-,-,-,-,-", Marks(score));
    }

    private const string OneVoice = "\\title \"T\" . \\track \"G\" :4 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 |";

    /// <summary>The velocities of the notes in the MIDI the player gets, in time order.</summary>
    private static List<int> PlayedVelocities(Score score) =>
        [.. MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetNotes().OrderBy(note => note.Time).Select(note => (int)note.Velocity)];

    [Theory]
    [InlineData(CrescendoType.Crescendo, 127)]
    [InlineData(CrescendoType.Decrescendo, 63)]
    public void AHairpin_SwellsTheMidiInAStraightLine_AndLeavesTheNoteVelocitiesAlone(CrescendoType type, int lastVelocity)
    {
        var score = TestSongs.FromAlphaTex(OneVoice);
        var storedBefore = Velocities(score);
        var plainPlay = PlayedVelocities(score);
        Assert.True(new HairpinCommand([Item(0, 0, 0), Item(0, 0, 3)], type).Apply(score).Success);

        var played = PlayedVelocities(score).Take(4).ToList();

        Assert.Equal(storedBefore, Velocities(score));
        Assert.Equal(plainPlay[0], played[0]);
        Assert.Equal(lastVelocity, played[3]);
        bool rising = type == CrescendoType.Crescendo;
        Assert.True(played.Zip(played.Skip(1)).All(pair => rising ? pair.Second > pair.First : pair.Second < pair.First), string.Join(",", played));
        Assert.Equal(plainPlay.Skip(4), PlayedVelocities(score).Skip(4));
    }

    [Theory]
    [InlineData("5.6{dy mp} 6.6{dy mf} 7.6{dy f} 8.6{dy f} | 5.6{dy f}", CrescendoType.Crescendo, 2, 95)]
    [InlineData("5.6{dy mf} 6.6{dy mf} 7.6{dy mf} 8.6{dy pp} | 5.6{dy pp}", CrescendoType.Decrescendo, 3, 31)]
    [InlineData("5.6{dy p} 6.6{dy p} 7.6{dy p} 8.6{dy p} | 5.6{dy mp}", CrescendoType.Crescendo, 3, 63)]
    [InlineData("5.6{dy p} 6.6{dy p} 7.6{dy p} 8.6{dy p} | 5.6{dy ff}", CrescendoType.Crescendo, 3, 111)]
    [InlineData("5.6{dy p} 6.6{dy p} 7.6{dy p} 8.6{dy p} | 5.6{dy ppp}", CrescendoType.Crescendo, 3, 79)]
    public void AHairpin_EndsAtTheMarkOnItsLastNoteOrRightAfterIt(string bars, CrescendoType type, int last, int velocity)
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" :4 " + bars + " |");
        Assert.True(new HairpinCommand([Item(0, 0, 0), Item(0, 0, last)], type).Apply(score).Success);

        Assert.Equal(velocity, PlayedVelocities(score)[last]);
    }

    [Fact]
    public void AHairpin_GivesNoRoundingWarning_AndNoDynamicsOnReopening()
    {
        var score = TestSongs.FromAlphaTex(OneVoice);
        Assert.True(new HairpinCommand([Item(0, 0, 0), Item(0, 0, 3)], CrescendoType.Crescendo).Apply(score).Success);
        var reopened = TestSongs.RoundTrip(score);

        Assert.Empty(Stage2Marks.Read(score).RoundedParts(Stage2Marks.Read(reopened)));
        Assert.Equal(Velocities(score), Velocities(reopened));
        Assert.Equal(string.Join(",", score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).Select(beat => beat.Dynamics)),
            string.Join(",", reopened.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).Select(beat => beat.Dynamics)));
    }

    [Fact]
    public void OneSelectedNote_GivesThePlainLine_AndChangesNothing()
    {
        var score = TestSongs.FromAlphaTex(TwoVoices);

        var result = new HairpinCommand([Item(0, 0, 1)], CrescendoType.Crescendo).Apply(score);

        Assert.False(result.Success);
        Assert.Equal("A hairpin needs at least two selected notes.", result.Message);
        Assert.Equal("-,-,-,-,-,-,-,-", Marks(score));
    }

    [Fact]
    public void Hairpins_CanFollowEachOther_ACrescendoThenADiminuendo()
    {
        var score = TestSongs.FromAlphaTex(TwoVoices);

        Assert.True(new HairpinCommand([Item(0, 0, 0), Item(0, 0, 1)], CrescendoType.Crescendo).Apply(score).Success);
        Assert.True(new HairpinCommand([Item(0, 0, 2), Item(0, 0, 3)], CrescendoType.Decrescendo).Apply(score).Success);

        Assert.Equal("Crescendo,Crescendo,Decrescendo,Decrescendo,-,-,-,-", Marks(score));
        Assert.Equal("Crescendo,Crescendo,Decrescendo,Decrescendo,-,-,-,-", Marks(TestSongs.RoundTrip(score)));
    }

    [Fact]
    public void TheSameLine_TakesTheHairpinOff_AndTheLinesAreOnTheLoudnessMenu()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(TwoVoices), "", SongPlace.New, [], []));
        screen.Selection.SelectRange(BeatOf(screen.Score, 0, 0, 0), BeatOf(screen.Score, 0, 0, 2));
        var crescendo = EditorTools.Registry.ForId("crescendo")!;
        var diminuendo = EditorTools.Registry.ForId("diminuendo")!;

        Assert.True(crescendo.Run(screen, ToolValues.Defaults([])).Success);
        Assert.Equal("Crescendo,Crescendo,Crescendo,-,-,-,-,-", Marks(screen.Score));
        Assert.True(diminuendo.Run(screen, ToolValues.Defaults([])).Success);
        Assert.Equal("Decrescendo,Decrescendo,Decrescendo,-,-,-,-,-", Marks(screen.Score));
        Assert.True(diminuendo.Run(screen, ToolValues.Defaults([])).Success);
        Assert.Equal("-,-,-,-,-,-,-,-", Marks(screen.Score));
        Assert.Contains("crescendo", TechniqueMenu.Groups.Single(group => group.Title == "Loudness").ToolIds);
    }

    [Fact]
    public void AHairpin_IsKeptByTheSaveCheck_AndShowsInTheHoverTip()
    {
        var score = TestSongs.FromAlphaTex(TwoVoices);
        Assert.True(new HairpinCommand([Item(0, 0, 0), Item(0, 0, 1)], CrescendoType.Crescendo).Apply(score).Success);
        var written = Stage2Marks.Read(score);

        Assert.Equal("", written.LostSentence(Stage2Marks.Read(TestSongs.RoundTrip(score))));
        Assert.Equal("Hairpin: Crescendo", Stage3Marks.TipFor(BeatOf(score, 0, 0, 1)));
    }

    [Fact]
    public void ASecondVoice_GetsItsOwnHairpin()
    {
        var score = TestSongs.FromAlphaTex(TwoVoices);

        Assert.True(new HairpinCommand([Item(0, 1, 0), Item(0, 1, 2)], CrescendoType.Crescendo).Apply(score).Success);

        Assert.Equal("Crescendo,Crescendo,Crescendo,-", string.Join(",", score.Tracks[0].Staves[0].Bars[0].Voices[1].Beats.Select(beat => beat.Crescendo == CrescendoType.None ? "-" : "Crescendo")));
        Assert.Equal("-,-,-,-,-,-,-,-", Marks(score));
    }

    private static EditorScreen ScreenWith(string song) => new(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));

    private static EditResult Crescendo(EditorScreen screen, int beat)
    {
        screen.Selection.SelectRange(BeatOf(screen.Score, 0, 0, beat), BeatOf(screen.Score, 0, 0, beat));
        return EditorTools.Registry.ForId("crescendo")!.Run(screen, ToolValues.Defaults([]));
    }

    [Fact]
    public void ACrescendoOnOneNote_IsTakenOffFromThatNote_AndUndone()
    {
        var screen = ScreenWith(OneVoice);
        BeatOf(screen.Score, 0, 0, 1).Crescendo = CrescendoType.Crescendo;
        var before = EditTestHelper.SavedContent(screen.Score);

        var result = Crescendo(screen, 1);

        Assert.True(result.Success, result.Message);
        Assert.Equal("-,-,-,-,-,-,-,-", Marks(screen.Score));
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void OneNoteWithoutAHairpin_StillNeedsASecondOne()
    {
        var screen = ScreenWith(OneVoice);

        var result = Crescendo(screen, 1);

        Assert.Equal("A hairpin needs at least two selected notes.", result.Message);
        Assert.Equal("-,-,-,-,-,-,-,-", Marks(screen.Score));
    }

    [Fact]
    public void OneNoteInsideALongerCrescendo_LosesTheLineThere_AndTheRestKeepsIt()
    {
        var screen = ScreenWith(OneVoice);
        Assert.True(new HairpinCommand([Item(0, 0, 0), Item(0, 0, 3)], CrescendoType.Crescendo).Apply(screen.Score).Success);

        var result = Crescendo(screen, 1);

        Assert.True(result.Success, result.Message);
        Assert.Equal("Crescendo,-,Crescendo,Crescendo,-,-,-,-", Marks(screen.Score));
    }
}
