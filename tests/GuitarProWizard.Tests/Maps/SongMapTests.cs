using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Maps;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Tests.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Maps;

/// <summary>The song map: places, what it reads from a song, scales as texts, and the commands that change the scales.</summary>
[Collection(AlphaTabCollection.Name)]
public class SongMapTests
{
    private const string PickupAndMeters = """\ac \ts 4 4 3.3.4 | \ts 3 4 3.3.2 3.3.4 | \ts 4 4 3.3.1 | \ts 7 8 3.3.2 3.3.4 3.3.8""";
    private const string FourBars = "3.3.4 3.3.4 3.3.4 3.3.4 | 5.3.1 | 3.3.2 3.3.2 | 3.3.1";

    private static ScaleChoice Scale(string root, string name) =>
        MapScaleText.Parse($"{root} {name}")!.Value.Choice;

    private static ScaleChoice OwnScale(int root) => new(new Scale("My scale", CustomScaleStore.MaskOf([0, 2, 4, 7])), root);

    private static List<(int Bar, int Tick, string Text)> ScalesOf(Score score) =>
        [.. SongMap.Read(score).Scales.Select(scale => (scale.Place.Bar, scale.Place.Tick, MapScaleText.Format(scale.Choice)))];

    private static EditHistory Do(Score score, params IEditCommand[] commands)
    {
        var history = new EditHistory(score);
        foreach (var command in commands)
        {
            var result = history.Do(command);
            Assert.True(result.Success, result.Message);
        }

        return history;
    }

    private static Score Reopened(Score score) => ScoreReader.Load(GuitarProWriter.ToBytes(score));

    [Fact]
    public void APlace_ComesBackFromItsSongTick_OverAPickupAndOtherTimeSignatures()
    {
        var ruler = new MapRuler(TestSongs.FromAlphaTex(PickupAndMeters));

        Assert.Equal([960, 2880, 3840, 3360], Enumerable.Range(0, 4).Select(ruler.BarTicks));
        for (long tick = 0; tick < ruler.SongTicks; tick += 120)
        {
            var place = ruler.PlaceAt(tick);
            Assert.True(ruler.Holds(place));
            Assert.Equal(tick, ruler.SongTick(place));
        }

        Assert.Equal(new MapPlace(3, 3359), ruler.PlaceAt(ruler.SongTicks + 50));
        Assert.Equal(960 + 2880, ruler.Distance(new MapPlace(0, 0), new MapPlace(2, 0)));
        Assert.True(new MapPlace(1, 10) < new MapPlace(2, 0) && new MapPlace(1, 10) > new MapPlace(1, 0));
    }

    [Fact]
    public void TheNextBeat_FollowsTheTimeSignature()
    {
        var ruler = new MapRuler(TestSongs.FromAlphaTex(PickupAndMeters));

        Assert.Equal(new MapPlace(1, 0), ruler.NextBeat(new MapPlace(0, 100)));
        Assert.Equal(new MapPlace(1, 960), ruler.NextBeat(new MapPlace(1, 0)));
        Assert.Equal(new MapPlace(3, 480), ruler.NextBeat(new MapPlace(3, 479)));
        Assert.Null(ruler.NextBeat(new MapPlace(3, 2880)));
    }

    [Fact]
    public void TempoTimeSignatureAndSections_AreReadAtTheirPlaces()
    {
        var score = TestSongs.FromAlphaTex("""\tempo 100 \section "Verse" 3.3.1 | 3.3.1 | \ts 3 4 \section "Chorus" 3.3.2 3.3.4 | 3.3.2 3.3.4""");
        score.MasterBars[1].TempoAutomations.Add(new Automation { Type = AutomationType.Tempo, Value = 200, RatioPosition = 0.5, IsLinear = true });
        score.MasterBars[2].TempoAutomations.Add(new Automation { Type = AutomationType.Tempo, Value = 150, RatioPosition = 0 });

        var map = SongMap.Read(score);

        Assert.Equal([new MapTempo(default, 100, false), new MapTempo(new MapPlace(1, 1920), 200, true), new MapTempo(new MapPlace(2, 0), 150, false)], map.Tempos);
        Assert.Equal([new MapMeter(0, 4, 4), new MapMeter(2, 3, 4)], map.Meters);
        Assert.Equal([new MapSection(0, "Verse"), new MapSection(2, "Chorus")], map.Sections);
        Assert.Equal(100, map.TempoAt(new MapPlace(1, 1919)));
        Assert.Equal(200, map.TempoAt(new MapPlace(1, 1920)));
        Assert.Equal(175, map.TempoAt(new MapPlace(1, 2880)));
        Assert.Equal(150, map.TempoAt(new MapPlace(2, 0)));
        Assert.Equal((4, 3), (map.MeterAt(1).Beats, map.MeterAt(3).Beats));
        Assert.Equal(("Verse", "Chorus"), (map.SectionAt(1)!.Name, map.SectionAt(2)!.Name));
        Assert.Null(map.ScaleAt(new MapPlace(3, 0)));
    }

    public static TheoryData<string> Roots => ["C", "C#", "Db", "D", "D#", "Eb", "E", "F", "F#", "Gb", "G", "G#", "Ab", "A", "A#", "Bb", "B"];

    [Theory]
    [MemberData(nameof(Roots))]
    public void EveryBuiltInScale_ComesBackFromItsText_OnEveryRoot(string root)
    {
        foreach (var scale in ScaleTable.All)
        {
            var read = MapScaleText.Parse($"{root} {scale.Name}");
            Assert.Equal(scale, read!.Value.Choice.Scale);
            Assert.Equal(NoteNames.TryParse(root + "4", out int pitch) ? pitch % 12 : -1, read.Value.Choice.Root);

            string written = MapScaleText.Format(read.Value.Choice, 3.5);
            Assert.EndsWith($" {scale.Name} (beat 3.5)", written, StringComparison.Ordinal);
            Assert.Equal((read.Value.Choice, 3.5), MapScaleText.Parse(written));
        }
    }

    [Fact]
    public void AnOwnScale_IsReadFromItsNotes()
    {
        Assert.Equal("E My scale: E F# G# B", MapScaleText.Format(OwnScale(4)));

        var read = MapScaleText.Parse("Bb Folk: Bb C D F (beat 2)")!.Value;

        Assert.Equal(("Folk", 10, 2.0), (read.Choice.Scale.Name, read.Choice.Root, read.Beat!.Value));
        Assert.Equal([0, 2, 4, 7], read.Choice.Scale.Intervals);
    }

    [Theory]
    [InlineData("E major feeling")]
    [InlineData("E Major feeling")]
    [InlineData("Lydian")]
    [InlineData("E")]
    [InlineData("")]
    [InlineData("A riff: play it loud")]
    [InlineData("A riff: B C D")]
    [InlineData("A riff: A")]
    [InlineData("A string: A4 B4")]
    [InlineData("Dorian: D E F")]
    public void OrdinaryWords_AreNoScale(string text) => Assert.Null(MapScaleText.Parse(text));

    [Fact]
    public void AScale_IsFoundAgainOnABeat_InsideAHeldNoteAndInAnEmptyBar()
    {
        var score = TestSongs.FromAlphaTex(FourBars);
        Do(score, new SetMapScaleCommand(new MapPlace(0, 960), Scale("E", "Lydian")));
        Do(score, new SetMapScaleCommand(new MapPlace(1, 1920), Scale("D", "Dorian")));
        var voice = score.Tracks[0].Staves[0].Bars[3].Voices[0];
        voice.Beats.Clear();
        voice.AddBeat(new Beat { IsEmpty = true, Duration = Duration.Quarter, Id = 900 });
        BarRules.Finish([voice.Bar]);
        Do(score, new SetMapScaleCommand(new MapPlace(3, 2400), OwnScale(9)));

        (int, int, string)[] expected = [(0, 960, "E Lydian"), (1, 1920, "D Dorian"), (3, 2400, "A My scale: A B C# E")];
        Assert.Equal(expected, ScalesOf(score));
        Assert.Equal("D Dorian (beat 3)", score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[0].Text);
        Assert.Equal("A My scale: A B C# E (beat 3.5)", voice.Beats[0].Text);
        Assert.Equal(expected, ScalesOf(Reopened(score)));
    }

    [Fact]
    public void TheTrackWithABeatThere_CarriesTheScale()
    {
        var score = TestSongs.FromAlphaTex("""\track "One" 3.3.1 \track "Two" 3.3.2 3.3.2""");

        Do(score, new SetMapScaleCommand(new MapPlace(0, 1920), Scale("E", "Lydian")));

        Assert.Equal("E Lydian", score.Tracks[1].Staves[0].Bars[0].Voices[0].Beats[1].Text);
    }

    [Fact]
    public void OtherTexts_OfTheBeatStay()
    {
        var score = TestSongs.FromAlphaTex(FourBars);
        var beat = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];
        beat.Text = "play softly";

        Do(score, new SetMapScaleCommand(default, Scale("E", "Lydian")), new SetMapScaleCommand(default, Scale("E", "Major")));
        Assert.Equal("play softly | E Major", beat.Text);

        Do(score, new RemoveMapScaleCommand(default));
        Assert.Equal("play softly", beat.Text);
    }

    [Fact]
    public void EachCommand_IsOneStep_ThatUndoAndRedoRepeat()
    {
        IEditCommand[] commands =
        [
            new SetMapScaleCommand(new MapPlace(1, 1920), Scale("E", "Lydian")),
            new SetMapScaleCommand(new MapPlace(1, 1920), Scale("A", "Dorian")),
            new MoveMapScaleCommand(new MapPlace(1, 1920), new MapPlace(3, 100)),
            new RemoveMapScaleCommand(new MapPlace(3, 100)),
        ];
        var score = TestSongs.FromAlphaTex(FourBars.Replace("3.3.1", "r.1", StringComparison.Ordinal));
        var voice = score.Tracks[0].Staves[0].Bars[3].Voices[0];
        voice.Beats[0].IsEmpty = true;
        BarRules.Finish([voice.Bar]);
        var states = new List<Dictionary<string, string>> { EditTestHelper.SavedContent(score) };
        var history = new EditHistory(score);
        foreach (var command in commands)
        {
            Assert.True(history.Do(command).Success);
            states.Add(EditTestHelper.SavedContent(score));
        }

        for (int step = commands.Length - 1; step >= 0; step--)
        {
            history.Undo();
            Assert.Equal(states[step], EditTestHelper.SavedContent(score));
        }

        for (int step = 1; step <= commands.Length; step++)
        {
            Assert.True(history.Redo().Success);
            Assert.Equal(states[step], EditTestHelper.SavedContent(score));
        }
    }

    [Fact]
    public void AChangeThatCannotBeMade_IsRefused_AndLeavesTheSong()
    {
        var score = TestSongs.FromAlphaTex(FourBars);
        Do(score, new SetMapScaleCommand(default, Scale("E", "Lydian")));
        var before = EditTestHelper.SavedContent(score);

        Assert.Equal("This scale starts here already.", new SetMapScaleCommand(default, Scale("E", "Lydian")).Apply(score).Message);
        Assert.Equal("The song has no such place.", new SetMapScaleCommand(new MapPlace(0, 3840), Scale("E", "Major")).Apply(score).Message);
        Assert.Equal("The song has no such place.", new MoveMapScaleCommand(default, new MapPlace(9, 0)).Apply(score).Message);
        Assert.Equal("The scale is at this place already.", new MoveMapScaleCommand(default, default).Apply(score).Message);
        Assert.Equal("No scale starts here.", new MoveMapScaleCommand(new MapPlace(2, 0), default).Apply(score).Message);
        Assert.Equal("No scale starts here.", new RemoveMapScaleCommand(new MapPlace(2, 0)).Apply(score).Message);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void TheKeptMap_IsReadAgainOnlyAfterAChange()
    {
        var score = TestSongs.FromAlphaTex(FourBars);
        var history = new EditHistory(score);
        var first = SongMapCache.Of(history, score);
        Assert.Same(first, SongMapCache.Of(history, score));

        history.Do(new SetMapScaleCommand(default, Scale("E", "Lydian")));
        var changed = SongMapCache.Of(history, score);
        Assert.Single(changed.Scales);
        history.Undo();
        var undone = SongMapCache.Of(history, score);
        Assert.Empty(undone.Scales);
        history.Redo();
        Assert.Single(SongMapCache.Of(history, score).Scales);
    }

    [Fact]
    public void TheWholeMap_ComesBackFromAGuitarProFile()
    {
        string first = string.Join(" | ", Enumerable.Repeat("3.3.2 3.3.4", 12));
        var score = TestSongs.FromAlphaTex($$"""\tempo 140 \ts 3 4 {{first}} | \ts 4 4 \tempo 150 3.3.1 | 3.3.1""");
        Do(score, new SetMapScaleCommand(default, Scale("E", "Lydian")), new SetMapScaleCommand(new MapPlace(12, 0), Scale("E", "Major")));

        foreach (var map in new[] { SongMap.Read(score), SongMap.Read(Reopened(score)) })
        {
            Assert.Equal([(0, "E Lydian"), (12, "E Major")], map.Scales.Select(scale => (scale.Place.Bar, MapScaleText.Format(scale.Choice))));
            Assert.Equal([new MapMeter(0, 3, 4), new MapMeter(12, 4, 4)], map.Meters);
            Assert.Equal([new MapTempo(default, 140, false), new MapTempo(new MapPlace(12, 0), 150, false)], map.Tempos);
            Assert.Equal("E Lydian", MapScaleText.Format(map.ScaleAt(new MapPlace(11, 1920))!.Choice));
            Assert.Equal("E Major", MapScaleText.Format(map.ScaleAt(new MapPlace(12, 0))!.Choice));
            Assert.Equal((140, 150), (map.TempoAt(new MapPlace(11, 2879)), map.TempoAt(new MapPlace(13, 0))));
        }
    }

    [Fact]
    public void Scales_GoWithTheirBars()
    {
        var score = TestSongs.FromAlphaTex("""3.3.1 | \section "Verse" 5.3.1 | \section "Chorus" 3.3.2 3.3.2 | 3.3.1""");
        Do(score, new SetMapScaleCommand(new MapPlace(1, 1920), Scale("E", "Lydian")));

        Do(score, new InsertBarsCommand(1, 2));
        Assert.Equal([(3, 1920, "E Lydian")], ScalesOf(score));
        Do(score, new DuplicateSectionCommand(3));
        Assert.Equal([(3, 1920, "E Lydian"), (4, 1920, "E Lydian")], ScalesOf(score));
        Do(score, new DeleteBarsCommand(0, 1));
        Assert.Equal([(1, 1920, "E Lydian"), (2, 1920, "E Lydian")], ScalesOf(score));
    }

    [Fact]
    public void APastedBar_BringsItsScale_AndACutLeavesTheScaleOfTheSong()
    {
        var score = TestSongs.FromAlphaTex(FourBars);
        Do(score, new SetMapScaleCommand(default, Scale("E", "Lydian")));
        var selection = new Selection();
        selection.SelectBars(score, 0, 0, 0, 0);
        var items = selection.ItemsInMusicOrder;
        var bar = ClipboardContent.Copy(score, items, out string problem);
        Assert.Equal("", problem);

        Do(score, new CutCommand(items), new PasteCommand(bar!, new BeatPosition(0, 0, 2, 0, 0)));

        Assert.Equal([(0, 0, "E Lydian"), (2, 0, "E Lydian")], ScalesOf(score));
    }

    [Fact]
    public void Scales_StayWhenTheirTrackIsDeleted()
    {
        var score = TestSongs.FromAlphaTex("""\track "One" 3.3.2 3.3.2 | 3.3.1 \track "Two" 3.3.1 | 3.3.1""");
        Do(score, new SetMapScaleCommand(default, Scale("E", "Lydian")), new SetMapScaleCommand(new MapPlace(0, 1920), Scale("E", "Major")));
        var before = EditTestHelper.SavedContent(score);

        var history = Do(score, new DeleteTrackCommand(0));

        Assert.Equal([(0, 0, "E Lydian"), (0, 1920, "E Major")], ScalesOf(score));
        history.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }
}
