using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Editing.Stage3;

/// <summary>
/// SS-ED3-MARK-FERMATA: a short, medium or long fermata on a note or a rest is kept by a Guitar Pro save and undone by undo, shows on every voice at that moment, and playing
/// holds the time by the chosen length (the MIDI the player uses).
/// </summary>
[Collection(AlphaTabCollection.Name)]
public class Stage3FermataTests
{
    private const string TwoVoices =
        "\\title \"T\" . \\tempo 120 \\track \"G\" :4 5.6 6.6 7.6 r | 5.6 6.6 7.6 8.6 | \\voice :4 7.5 7.5 7.5 7.5 | r.1 |";

    private const double SecondsPerQuarter = 0.5;

    private static Beat BeatOf(Score score, int bar, int voice, int beat) => score.Tracks[0].Staves[0].Bars[bar].Voices[voice].Beats[beat];

    private static SelectedItem Item(int bar, int voice, int beat) => new(new BeatPosition(0, 0, bar, voice, beat), null);

    private static string Fermatas(Score score) => string.Join(",", score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).Select(beat => beat.Fermata?.Type.ToString() ?? "-"));

    /// <summary>The second at which the given beat of the song sounds (the beats in time order, bar 1 then bar 2), read from the MIDI the player gets.</summary>
    private static double SecondOf(Score score, int beat)
    {
        var midi = MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score)));
        var tempoMap = midi.GetTempoMap();
        var starts = midi.GetNotes().Select(note => Math.Round(note.TimeAs<MetricTimeSpan>(tempoMap).TotalSeconds, 4)).Distinct().Order().ToList();
        return starts[beat];
    }

    [Theory]
    [InlineData(FermataType.Short, 0.5)]
    [InlineData(FermataType.Medium, 1.0)]
    [InlineData(FermataType.Long, 2.0)]
    public void AFermataOnANote_IsKeptByASave_AndUndone(FermataType type, double length)
    {
        var score = TestSongs.FromAlphaTex(TwoVoices);
        var before = EditTestHelper.SavedContent(score);
        var command = new FermataCommand([Item(0, 0, 1)], type);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal($"-,{type},-,-,-,-,-,-", Fermatas(score));
        var reopened = TestSongs.RoundTrip(score);
        Assert.Equal($"-,{type},-,-,-,-,-,-", Fermatas(reopened));
        Assert.Equal(length, BeatOf(reopened, 0, 0, 1).Fermata!.Length);
        command.Undo(score);
        Assert.Equal("-,-,-,-,-,-,-,-", Fermatas(score));
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void AFermataOnARest_IsKeptByASave()
    {
        var score = TestSongs.FromAlphaTex(TwoVoices);

        Assert.True(new FermataCommand([Item(0, 0, 3)], FermataType.Long).Apply(score).Success);

        Assert.Empty(BeatOf(score, 0, 0, 3).Notes);
        Assert.Equal("-,-,-,Long,-,-,-,-", Fermatas(score));
        Assert.Equal("-,-,-,Long,-,-,-,-", Fermatas(TestSongs.RoundTrip(score)));
    }

    [Fact]
    public void AFermata_ShowsOnTheOtherVoiceAtTheSameTime_AndNotOnItsOtherBeats()
    {
        var score = TestSongs.FromAlphaTex(TwoVoices);

        Assert.True(new FermataCommand([Item(0, 0, 2)], FermataType.Medium).Apply(score).Success);

        Assert.Equal(FermataType.Medium, BeatOf(score, 0, 1, 2).Fermata!.Type);
        Assert.Null(BeatOf(score, 0, 1, 1).Fermata);
        Assert.Null(BeatOf(score, 0, 1, 3).Fermata);
    }

    [Fact]
    public void NoneTakesTheFermataOff_ASecondOfTheSameKindIsRefused_AndAnotherKindReplacesIt()
    {
        var score = TestSongs.FromAlphaTex(TwoVoices);
        Assert.True(new FermataCommand([Item(0, 0, 1)], FermataType.Short).Apply(score).Success);

        var again = new FermataCommand([Item(0, 0, 1)], FermataType.Short).Apply(score);
        Assert.False(again.Success);
        Assert.Equal("The selected beats have this fermata already.", again.Message);

        Assert.True(new FermataCommand([Item(0, 0, 1)], FermataType.Long).Apply(score).Success);
        Assert.Equal("-,Long,-,-,-,-,-,-", Fermatas(TestSongs.RoundTrip(score)));

        Assert.True(new FermataCommand([Item(0, 0, 1)], null).Apply(score).Success);
        Assert.Equal("-,-,-,-,-,-,-,-", Fermatas(score));
        Assert.Equal("-,-,-,-,-,-,-,-", Fermatas(TestSongs.RoundTrip(score)));
        var none = new FermataCommand([Item(0, 0, 1)], null).Apply(score);
        Assert.Equal("The selected beats have no fermata.", none.Message);
    }

    [Fact]
    public void Playing_HoldsTheTimeByTheChosenLength_AndTheNotesAfterItMoveLater()
    {
        foreach (var (type, length) in new[] { (FermataType.Short, 0.5), (FermataType.Medium, 1.0), (FermataType.Long, 2.0) })
        {
            var score = TestSongs.FromAlphaTex(TwoVoices);
            double plain = SecondOf(score, 3);
            Assert.True(new FermataCommand([Item(0, 0, 1)], type).Apply(score).Success);

            double held = SecondOf(score, 3);

            Assert.Equal(length * SecondsPerQuarter, held - plain, 3);
            Assert.Equal(SecondOf(TestSongs.FromAlphaTex(TwoVoices), 1), SecondOf(score, 1), 3);
        }
    }

    [Fact]
    public void Playing_HoldsTheTimeOfAFermataOnARestToo()
    {
        var score = TestSongs.FromAlphaTex(TwoVoices);
        double plain = SecondOf(score, 4);

        Assert.True(new FermataCommand([Item(0, 0, 3)], FermataType.Medium).Apply(score).Success);

        Assert.Equal(SecondsPerQuarter, SecondOf(score, 4) - plain, 3);
    }

    [Fact]
    public void TheLine_OffersShortMediumLongAndNone_RunsOnTheSelection_AndIsOnTheMarksMenu()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(TwoVoices), "", SongPlace.New, [], []));
        screen.Selection.SelectRange(BeatOf(screen.Score, 0, 0, 0), BeatOf(screen.Score, 0, 0, 1));
        var tool = EditorTools.Registry.ForId("fermata")!;

        Assert.Equal(["Short", "Medium", "Long", "None"], tool.Fields.Single().Choices);
        Assert.True(tool.Run(screen, ToolValues.Defaults(tool.Fields).With("type", "Long")).Success);
        Assert.Equal("Long,Long,-,-,-,-,-,-", Fermatas(screen.Score));
        Assert.Equal("Undo Add fermata", screen.History.UndoText);
        Assert.True(tool.Run(screen, ToolValues.Defaults(tool.Fields).With("type", "None")).Success);
        Assert.Equal("-,-,-,-,-,-,-,-", Fermatas(screen.Score));
        Assert.Contains("fermata", TechniqueMenu.Groups.Single(group => group.Title == "Marks").ToolIds);
    }

    [Fact]
    public void AFermata_IsKeptByTheSaveCheck_AndShowsInTheHoverTip()
    {
        var score = TestSongs.FromAlphaTex(TwoVoices);
        Assert.True(new FermataCommand([Item(0, 0, 1), Item(0, 0, 3)], FermataType.Medium).Apply(score).Success);
        var written = Stage2Marks.Read(score);

        Assert.Equal("", written.LostSentence(Stage2Marks.Read(TestSongs.RoundTrip(score))));
        Assert.Equal("Fermata: Medium", Stage3Marks.TipFor(BeatOf(score, 0, 0, 3)));
    }
}
