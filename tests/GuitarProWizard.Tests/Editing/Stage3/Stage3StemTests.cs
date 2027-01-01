using AlphaTab.Model;
using AlphaTab.Rendering.Utils;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing.Stage3;

/// <summary>
/// SS-ED3-RHY-STEM: Stem up, Stem down and Stem auto on the selected beats; a Guitar Pro save keeps up and down (probe RHY-015), one undo step, the timing is unchanged.
/// A stem turned over in Guitar Pro is kept by a save and has no menu line of its own; hidden stems are lost and are not built.
/// </summary>
[Collection(AlphaTabCollection.Name)]
public class Stage3StemTests
{
    private const string TwoVoices =
        "\\title \"T\" . \\track \"G\" :4 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 | \\voice :4 7.5 7.5 7.5 7.5 | r.1 |";

    private static readonly string[] StemToolIds = ["stem-auto", "stem-up", "stem-down"];

    private static Beat BeatOf(Score score, int bar, int voice, int beat) => score.Tracks[0].Staves[0].Bars[bar].Voices[voice].Beats[beat];

    private static SelectedItem Item(int bar, int voice, int beat) => new(new BeatPosition(0, 0, bar, voice, beat), null);

    /// <summary>First, a middle and the last note of voice 1 of bar 1, and a note of voice 2.</summary>
    private static List<SelectedItem> FourPlaces() => [Item(0, 0, 0), Item(0, 0, 2), Item(0, 0, 3), Item(0, 1, 1)];

    private static string Stems(Score score) => string.Join(",", score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats)
        .Select(beat => StemTool.Stem.Read(beat) ?? "-"));

    private static string Timing(Score score) => string.Join(",", score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats)
        .Select(beat => $"{beat.Duration}.{beat.Dots}"));

    [Theory]
    [InlineData("up")]
    [InlineData("down")]
    public void Stem_OnTheFirstMiddleAndLastNoteAndASecondVoice_IsKeptByASave_UndoneByUndo_AndTimingIsUnchanged(string direction)
    {
        var score = TestSongs.FromAlphaTex(TwoVoices);
        var before = EditTestHelper.SavedContent(score);
        string timing = Timing(score);
        var command = new Stage3MarkCommand(FourPlaces(), StemTool.Stem, direction);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        string applied = Stems(score);
        Assert.StartsWith($"{direction},-,{direction},{direction},-,{direction},-,-,", applied);
        Assert.Equal(applied, Stems(TestSongs.RoundTrip(score)));
        Assert.Equal(timing, Timing(TestSongs.RoundTrip(score)));
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    private static string Turned(Score score) => string.Join(",", score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices)
        .SelectMany(voice => voice.Beats).Select(beat => beat.InvertBeamDirection ? "turned" : "-"));

    private static Score WithTurnedStem()
    {
        var score = TestSongs.FromAlphaTex(TwoVoices);
        BeatOf(score, 0, 0, 1).InvertBeamDirection = true;
        return score;
    }

    [Fact]
    public void AStemTurnedOver_SurvivesASave_OnThatBeatOnly()
    {
        var score = WithTurnedStem();

        Assert.Equal(Turned(score), Turned(ScoreReader.Load(GuitarProWriter.ToBytes(score))));
    }

    [Fact]
    public void StemAutoAndCleanUp_TakeATurnedStemOff_AndUndoBringsItBack()
    {
        var score = WithTurnedStem();
        string before = Turned(score);
        IEditCommand[] commands = [new Stage3MarkCommand([Item(0, 0, 1)], StemTool.Stem, null), new CleanUpCommand([Item(0, 0, 1)])];

        foreach (var command in commands)
        {
            var result = command.Apply(score);

            Assert.True(result.Success, result.Message);
            Assert.DoesNotContain("turned", Turned(score), StringComparison.Ordinal);
            command.Undo(score);
            Assert.Equal(before, Turned(score));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MoveAndCopyToTheOtherVoice_TakeATurnedStemOff_AndUndoBringsItBack(bool swap)
    {
        var score = WithTurnedStem();
        // Bar 2, where voice 2 only rests.
        BeatOf(score, 1, 0, 1).InvertBeamDirection = true;
        var note = BeatOf(score, 1, 0, 1).Notes[0];
        string before = Turned(score);
        IEditCommand[] commands =
        [
            new MoveToVoiceCommand([new SelectedItem(new BeatPosition(0, 0, 1, 0, 1), Selection.NoteKey(note))], 2),
            new CopyVoiceCommand(0, 0, 1, 1, 1, 2, swap),
        ];

        foreach (var command in commands)
        {
            var result = command.Apply(score);

            Assert.True(result.Success, result.Message);
            var voices = score.Tracks[0].Staves[0].Bars[1].Voices;
            Assert.DoesNotContain(voices[1].Beats, beat => beat.InvertBeamDirection);
            command.Undo(score);
            Assert.Equal(before, Turned(score));
        }
    }

    [Fact]
    public void TheSaveCheck_KeepsStemUpAndDown_WithNoRefusalAndNoWarning()
    {
        var score = TestSongs.FromAlphaTex(TwoVoices);
        Assert.True(new Stage3MarkCommand([Item(0, 0, 0)], StemTool.Stem, "up").Apply(score).Success);
        Assert.True(new Stage3MarkCommand([Item(0, 0, 1)], StemTool.Stem, "down").Apply(score).Success);
        var written = Stage2Marks.Read(score);

        var back = Stage2Marks.Read(TestSongs.RoundTrip(score));

        Assert.Equal("", written.LostSentence(back));
        Assert.Empty(written.RoundedParts(back));
    }

    [Fact]
    public void TheThreeLines_AreOnTheMarksMenu_UpAndDownToggle_AndAutoGoesBackInOneStep()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(TwoVoices), "", SongPlace.New, [], []));
        screen.Selection.SelectRange(BeatOf(screen.Score, 0, 0, 0), BeatOf(screen.Score, 0, 0, 1));
        var marks = TechniqueMenu.Groups.Single(group => group.Title == "Marks").ToolIds;
        Assert.All(StemToolIds, id => Assert.Contains(id, marks));
        var up = EditorTools.Registry.ForId("stem-up")!;
        var down = EditorTools.Registry.ForId("stem-down")!;
        var auto = EditorTools.Registry.ForId("stem-auto")!;

        Assert.True(up.Run(screen, ToolValues.Defaults(up.Fields)).Success);
        Assert.StartsWith("up,up,-,-", Stems(screen.Score));
        Assert.True(down.Run(screen, ToolValues.Defaults(down.Fields)).Success);
        Assert.StartsWith("down,down,-,-", Stems(screen.Score));
        Assert.True(auto.Run(screen, ToolValues.Defaults(auto.Fields)).Success);
        Assert.StartsWith("-,-,-,-", Stems(screen.Score));
        Assert.Equal("Undo Remove stem", screen.History.UndoText);
        Assert.False(auto.Run(screen, ToolValues.Defaults(auto.Fields)).Success);
        Assert.True(up.Run(screen, ToolValues.Defaults(up.Fields)).Success);
        Assert.True(up.Run(screen, ToolValues.Defaults(up.Fields)).Success);
        Assert.StartsWith("-,-,-,-", Stems(screen.Score));
    }

    [Fact]
    public void ACopiedBeat_CarriesItsStem()
    {
        var score = TestSongs.FromAlphaTex(TwoVoices);
        Assert.True(new Stage3MarkCommand([Item(0, 0, 1)], StemTool.Stem, "down").Apply(score).Success);
        var copied = ClipboardContent.Copy(score, [Item(0, 0, 1)], out string problem);
        Assert.Equal("", problem);

        Assert.True(new PasteCommand(copied!, new BeatPosition(0, 0, 1, 0, 2)).Apply(score).Success);

        Assert.Equal("down", StemTool.Stem.Read(BeatOf(score, 1, 0, 2)));
    }

    [Fact]
    public void AnUnchosenStem_ReadsAsAuto_AndAFlippedStemIsNotOffered()
    {
        var score = TestSongs.FromAlphaTex(TwoVoices);
        BeatOf(score, 0, 0, 0).PreferredBeamDirection = BeamDirection.Up;

        Assert.Equal("up", StemTool.Stem.Read(BeatOf(score, 0, 0, 0)));
        Assert.Null(StemTool.Stem.Read(BeatOf(score, 0, 0, 1)));
        Assert.Equal(StemToolIds.Order(), EditorTools.Registry.All.Where(tool => tool.Id.StartsWith("stem-", StringComparison.Ordinal)).Select(tool => tool.Id).Order());
    }
    private static void SetEveryStem(Score score, BeamDirection direction)
    {
        foreach (var beat in score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats))
        {
            beat.PreferredBeamDirection = direction;
        }
    }

    private static List<BeamDirection?> StemsOfVoice(Score score, int voice) =>
        [.. score.Tracks[0].Staves[0].Bars[0].Voices[voice].Beats.Select(beat => beat.PreferredBeamDirection)];

    [Theory]
    [InlineData("5.6 6.6 7.6 8.6 |")]
    [InlineData("(5.6 5.5) 6.6 7.6 8.6 |")]
    public void ABeatMovedToAnotherVoice_HasNoStemDirection_AndUndoBringsItBack(string bars)
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" :4 " + bars);
        SetEveryStem(score, BeamDirection.Up);
        var before = EditTestHelper.SavedContent(score);
        var note = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0];
        var command = new MoveToVoiceCommand([new SelectedItem(new BeatPosition(0, 0, 0, 0, 0), Selection.NoteKey(note))], 2);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Null(StemsOfVoice(score, 1)[0]);
        Assert.Equal(BeamDirection.Up, StemsOfVoice(score, 0)[1]);
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void SwappedVoices_HaveNoStemDirections_AndUndoBringsThemBack()
    {
        var score = TestSongs.FromAlphaTex(TwoVoices);
        SetEveryStem(score, BeamDirection.Down);
        var before = EditTestHelper.SavedContent(score);
        var command = new CopyVoiceCommand(0, 0, 0, 0, 1, 2, true);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.All(StemsOfVoice(score, 0).Concat(StemsOfVoice(score, 1)), stem => Assert.Null(stem));
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void ACopiedVoice_HasNoStemDirections_AndItsSourceKeepsItsOwn()
    {
        var score = TestSongs.FromAlphaTex(TwoVoices);
        SetEveryStem(score, BeamDirection.Up);
        var before = EditTestHelper.SavedContent(score);
        var command = new CopyVoiceCommand(0, 0, 0, 0, 1, 2, false);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.All(StemsOfVoice(score, 1), stem => Assert.Null(stem));
        Assert.All(StemsOfVoice(score, 0), stem => Assert.Equal(BeamDirection.Up, stem));
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

}
