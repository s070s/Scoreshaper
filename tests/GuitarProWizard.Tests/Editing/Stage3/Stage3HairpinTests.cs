using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing.Stage3;

/// <summary>
/// SS-ED3-MARK-HAIRPIN: a crescendo or diminuendo from the first to the last selected note, kept by a Guitar Pro save as a mark on each beat, undone by undo, played as a
/// smooth change of velocity; one selected note gives the plain line; hairpins can follow each other; the same line takes the hairpin off.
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

    [Fact]
    public void AHairpin_ChangesTheVelocitySmoothly_UpForACrescendoAndDownForADiminuendo()
    {
        var up = TestSongs.FromAlphaTex(TwoVoices);
        Assert.True(new HairpinCommand([Item(0, 0, 0), Item(0, 0, 3)], CrescendoType.Crescendo).Apply(up).Success);
        var down = TestSongs.FromAlphaTex(TwoVoices);
        Assert.True(new HairpinCommand([Item(0, 0, 0), Item(0, 0, 3)], CrescendoType.Decrescendo).Apply(down).Success);

        var rising = Velocities(up).Take(4).ToList();
        var falling = Velocities(down).Take(4).ToList();

        Assert.Equal(95, rising[0]);
        Assert.Equal(127, rising[3]);
        Assert.True(rising.Zip(rising.Skip(1)).All(pair => pair.Second > pair.First), string.Join(",", rising));
        Assert.Equal(95, falling[0]);
        Assert.Equal(63, falling[3]);
        Assert.True(falling.Zip(falling.Skip(1)).All(pair => pair.Second < pair.First), string.Join(",", falling));
        Assert.Equal(95, Velocities(up)[4]);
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
}
