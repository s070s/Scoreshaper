using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Tracks;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Editing.Stage2.Stage2MarkHelper;

namespace GuitarProWizard.Tests.Editing.Stage2;

/// <summary>The right-hand tools as lines of the Technique menu: tapping, tremolo picking, slap, pop, pick strokes and the strum line; a save keeps each mark and undo puts the file back.</summary>
[Collection(AlphaTabCollection.Name)]
public class RightHandMenuTests
{
    private static Beat BeatAt(Score score, int track, int beat) => score.Tracks[track].Staves[0].Bars[0].Voices[0].Beats[beat];

    private static string Styles(Score score) =>
        string.Join(",", Enumerable.Range(0, 4).Select(index =>
        {
            var beat = BeatAt(score, GuitarTrack, index);
            return $"{(beat.Tap ? "t" : "")}{(beat.Slap ? "s" : "")}{(beat.Pop ? "p" : "")}{(beat.PickStroke == PickStroke.None ? "" : beat.PickStroke.ToString()[0])}{(beat.TremoloPicking is { } tremolo ? $"{(int)tremolo.Marks}" : "")}-";
        }));

    private static EditorScreen Open() => new(new EditorSong(Song(), "", SongPlace.New, [], []));

    private static EditResult Run(EditorScreen screen, string toolId, params (string Key, string Text)[] values) =>
        EditorTools.Registry.ForId(toolId)!.Run(screen, values.Aggregate(ToolValues.Defaults(EditorTools.Registry.ForId(toolId)!.Fields), (current, value) => current.With(value.Key, value.Text)));

    [Fact]
    public void TheRightHandGroup_ListsTheSevenLinesInOrder_InTheMenu()
    {
        var lines = EditorMenuBar.Menus.Single(bar => bar.Title == "Note").Items.Single(item => item.Label == TechniqueMenu.Title)
            .Children!.Single(group => group.Label == "Right hand").Children!.Select(line => line.Label).ToList();

        Assert.Equal(["Tapping", "Tremolo picking, last speed", "Slap and pop…", "Pick stroke…", "Chord to strum…", "Golpe…", "Rasgueado…"], lines);
    }

    [Theory]
    [InlineData(RollMark.Tapping, "t-,-,t-,-")]
    [InlineData(RollMark.Slap, "s-,-,s-,-")]
    [InlineData(RollMark.Pop, "p-,-,p-,-")]
    [InlineData(RollMark.PickDown, "D-,-,D-,-")]
    [InlineData(RollMark.PickUp, "U-,-,U-,-")]
    public void EachMark_IsKeptByASave_AndUndoPutsTheFileBack(RollMark mark, string expected)
    {
        var score = Song();

        string applied = AssertKeptByASaveAndUndoneByUndo(score, new RollMarkCommand(Beats(GuitarTrack, 0, 2), mark, true), Styles);

        Assert.Equal(expected, applied);
    }

    [Fact]
    public void ASlapOnATappedBeat_TakesTheTapOff()
    {
        var screen = Open();
        screen.Selection.SelectNote(NoteAt(screen.Score, GuitarTrack, 0));

        Assert.True(Run(screen, "roll-tapping").Success);
        Assert.True(BeatAt(screen.Score, GuitarTrack, 0).Tap);
        Assert.True(Run(screen, "slap-and-pop", ("type", "Slap")).Success);
        Assert.True(BeatAt(screen.Score, GuitarTrack, 0).Slap);
        Assert.False(BeatAt(screen.Score, GuitarTrack, 0).Tap);
        Assert.Equal(2, screen.History.UndoSteps);
    }

    [Fact]
    public void ATappedChord_TapsAsOneBeat_AndAHammerOnAndAPickStrokeAndAStrumDirectionShareABeat()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" :4 (5.6 5.5) 7.6 r r | 5.6 r r r |"), "", SongPlace.New, [], []));
        var beat = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];
        screen.Selection.SelectNote(beat.Notes[0]);

        Assert.True(Run(screen, "roll-tapping").Success);
        Assert.True(Run(screen, "pick-stroke", ("type", "Up stroke")).Success);
        Assert.True(Run(screen, "hammer-pull-off").Success);
        beat.BrushType = BrushType.BrushDown;

        Assert.True(beat.Tap);
        Assert.Equal(PickStroke.Up, beat.PickStroke);
        Assert.True(beat.Notes[0].IsHammerPullOrigin);
        Assert.Equal(BrushType.BrushDown, beat.BrushType);
    }

    [Fact]
    public void TheTremoloLine_RunsAtOnce_WithTheSpeedTheTremoloDialogLastHad()
    {
        using var folder = new TempFolder("righthandmenu");
        var store = new ToolSettingsStore(folder.Path);
        var dialogTool = EditorTools.Registry.ForId("roll-tremolo-picking")!;
        var lineTool = EditorTools.Registry.ForId("tremolo-picking-last")!;
        var runner = new ToolRunner(store, request => null);
        Assert.Empty(lineTool.Fields);

        var defaultSpeed = Open();
        defaultSpeed.Selection.SelectNote(NoteAt(defaultSpeed.Score, GuitarTrack, 0));
        Assert.True(runner.Run(lineTool, defaultSpeed).Success);
        Assert.Equal(2, BeatAt(defaultSpeed.Score, GuitarTrack, 0).TremoloPicking!.Marks);
        Assert.Equal(1, defaultSpeed.History.UndoSteps);

        store.Save(dialogTool, ToolValues.Defaults(dialogTool.Fields).With("speed", "1/8"));
        var lastSpeed = Open();
        lastSpeed.Selection.SelectNote(NoteAt(lastSpeed.Score, GuitarTrack, 0));
        Assert.True(runner.Run(lineTool, lastSpeed).Success);
        Assert.Equal(1, BeatAt(lastSpeed.Score, GuitarTrack, 0).TremoloPicking!.Marks);
    }

    [Fact]
    public void TremoloPicking_IsKeptByASave_AndUndoPutsTheFileBack()
    {
        var score = Song();

        string applied = AssertKeptByASaveAndUndoneByUndo(score, new TremoloCommand(Beats(GuitarTrack, 0, 2), Duration.Sixteenth), Styles);

        Assert.Equal("2-,-,2-,-", applied);
    }

    [Theory]
    [InlineData("roll-tapping")]
    [InlineData("slap-and-pop")]
    [InlineData("pick-stroke")]
    [InlineData("tremolo-picking-last")]
    public void OnADrumTrack_TheRightHandMarks_AreRefused_AndNothingIsUndone(string toolId)
    {
        var screen = Open();
        screen.ActiveTrack = DrumTrack;
        screen.Selection.SelectNote(NoteAt(screen.Score, DrumTrack, 0));

        var result = Run(screen, toolId);

        Assert.False(result.Success);
        Assert.Equal(0, screen.History.UndoSteps);
    }

    private const string MarkedSong = "\\title \"T\" . \\track \"G\" :4 (5.6 5.5) 7.6 8.6 9.6 |";

    private static EditorScreen MarkedScreen() => new(new EditorSong(TestSongs.FromAlphaTex(MarkedSong), "", SongPlace.New, [], []));

    private static void AddNoteMarks(Beat beat)
    {
        beat.Tap = true;
        beat.Slashed = true;
        beat.Slap = true;
        beat.Pop = true;
        beat.TremoloPicking = new TremoloPickingEffect { Marks = 2 };
        beat.Vibrato = VibratoType.Slight;
        beat.BrushType = BrushType.BrushDown;
        beat.PickStroke = PickStroke.Up;
        beat.Fade = FadeType.FadeIn;
        beat.Golpe = GolpeType.Thumb;
        beat.Rasgueado = Rasgueado.Ii;
        beat.WahPedal = WahPedal.Open;
        beat.BarreShape = BarreShape.Full;
        beat.BarreFret = 3;
        beat.DeadSlapped = true;
        beat.WhammyBarType = WhammyType.Dive;
        beat.WhammyBarPoints = [new BendPoint(0, 0), new BendPoint(60, -4)];
    }

    private static string NoteMarks(Beat beat)
    {
        (string Name, bool IsSet)[] marks =
        [
            ("tap", beat.Tap), ("slashed", beat.Slashed), ("slap", beat.Slap), ("pop", beat.Pop), ("tremolo", beat.TremoloPicking is not null),
            ("vibrato", beat.Vibrato != VibratoType.None), ("brush", beat.BrushType != BrushType.None), ("pick", beat.PickStroke != PickStroke.None),
            ("fade", beat.Fade != FadeType.None), ("golpe", beat.Golpe != GolpeType.None), ("rasgueado", beat.Rasgueado != Rasgueado.None),
            ("wah", beat.WahPedal != WahPedal.None), ("barre", beat.BarreShape != BarreShape.None), ("dead slap", beat.DeadSlapped),
            ("whammy", beat.WhammyBarType != WhammyType.None),
        ];
        return string.Join(",", marks.Where(mark => mark.IsSet).Select(mark => mark.Name));
    }

    private static string LostMarks(Score score) => Stage2Marks.Read(score).LostSentence(Stage2Marks.Read(TestSongs.RoundTrip(score)));

    [Theory]
    [InlineData("delete")]
    [InlineData("cut")]
    [InlineData("rest")]
    [InlineData("note by note")]
    public void ABeatThatLosesItsLastNote_LosesTheMarksOfItsNotes_AndUndoPutsTheFileBack(string how)
    {
        var screen = MarkedScreen();
        int index = how == "cut" ? 1 : 0;
        var beat = BeatAt(screen.Score, 0, index);
        var position = new BeatPosition(0, 0, 0, 0, index);
        AddNoteMarks(beat);
        beat.Text = "keep";
        var before = EditTestHelper.SavedContent(screen.Score);

        if (how == "delete")
        {
            Assert.True(screen.Apply(new DeleteSelectionCommand([new SelectedItem(position, null)])).Success);
        }
        else if (how == "cut")
        {
            screen.Selection.SelectNote(beat.Notes[0]);
            Assert.True(new EditorKeyActions(screen, new EditorToolbar(screen)).Do(EditorAction.Cut).Success);
        }
        else if (how == "rest")
        {
            Assert.True(screen.Apply(RestCommand.ToRest([position], Duration.Quarter)).Success);
        }
        else
        {
            var marks = NoteMarks(beat);
            Assert.True(screen.Apply(new RemoveNoteCommand(position, 1)).Success);
            Assert.Equal(marks, NoteMarks(BeatAt(screen.Score, 0, index)));
            Assert.True(screen.Apply(new RemoveNoteCommand(position, 2)).Success);
        }

        var rest = BeatAt(screen.Score, 0, index);
        Assert.Empty(rest.Notes);
        Assert.Equal("", NoteMarks(rest));
        Assert.Equal("keep", rest.Text);
        Assert.Equal("", LostMarks(screen.Score));
        Assert.True(screen.Apply(new SetFretCommand(position, 1, 9)).Success);
        Assert.Equal("", NoteMarks(BeatAt(screen.Score, 0, index)));
        while (screen.History.UndoSteps > 0)
        {
            Assert.True(screen.Undo().Success);
        }

        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void ATappedRestOfAnOpenedSong_Saves()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" :4 r 7.6 8.6 9.6 |");
        BeatAt(score, 0, 0).Tap = true;

        Assert.Equal("", LostMarks(score));
    }

    [Fact]
    public void ARestWithAMarkOfAnOpenedSong_KeepsIt_WhenAnotherBeatOfTheBarIsEdited()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" :4 r 7.6 8.6 9.6 |");
        BeatAt(score, 0, 0).WahPedal = WahPedal.Open;

        Assert.True(new SetFretCommand(new BeatPosition(0, 0, 0, 0, 1), 1, 9).Apply(score).Success);

        Assert.Equal(WahPedal.Open, BeatAt(score, 0, 0).WahPedal);
    }

    [Theory]
    [InlineData("fret")]
    [InlineData("length")]
    [InlineData("mark")]
    public void ARestTheEditDidNotChange_KeepsItsSlashAndTap_AlsoAfterUndo(string edit)
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" :4 7.6 r 8.6 9.6 |");
        var rest = BeatAt(score, 0, 1);
        rest.Tap = true;
        rest.Slashed = true;
        var first = new BeatPosition(0, 0, 0, 0, 0);
        IEditCommand command = edit switch
        {
            "fret" => new SetFretCommand(first, 1, 9),
            "length" => new SetLengthCommand([first], Duration.Eighth),
            _ => new PalmMuteCommand([new SelectedItem(first, null)]),
        };

        var result = command.Apply(score);
        Assert.True(result.Success, result.Message);
        Assert.True(rest.Tap && rest.Slashed);
        command.Undo(score);

        Assert.Same(rest, BeatAt(score, 0, 1));
        Assert.True(rest.Tap && rest.Slashed);
    }

    [Fact]
    public void AFretTypedOverANote_KeepsTheMarksOfTheBeat()
    {
        var screen = MarkedScreen();
        var beat = BeatAt(screen.Score, 0, 0);
        beat.Tap = true;
        beat.TremoloPicking = new TremoloPickingEffect { Marks = 2 };

        Assert.True(screen.Entry.EnterFret(1, 9).Success);

        Assert.Equal("tap,tremolo", NoteMarks(BeatAt(screen.Score, 0, 0)));
    }

    [Fact]
    public void Soloize_ThatEmptiesABeat_LeavesAPlainRest_AndUndoBringsNoteAndMarkBack()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" :1 5.1 |");
        var lower = new BeatPosition(0, 0, 0, 1, 0);
        Assert.True(new AddSecondVoiceCommand(lower with { Voice = 0 }, 1).Apply(score).Success);
        Assert.True(new SetFretCommand(lower, 1, 3).Apply(score).Success);
        var beat = score.Tracks[0].Staves[0].Bars[0].Voices[1].Beats[0];
        beat.TremoloPicking = new TremoloPickingEffect { Marks = 2 };
        var before = EditTestHelper.SavedContent(score);
        var command = new SoloizeCommand([new SelectedItem(lower with { Voice = 0 }, null), new SelectedItem(lower, null)], SoloizeKeep.Highest);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Empty(beat.Notes);
        Assert.Equal("", NoteMarks(beat));
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SplittingByPitch_LeavesPlainRestsInTheOtherTrack(bool isRun)
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" :4 0.6 12.1 r r |");
        BeatAt(score, 0, 0).Tap = true;
        BeatAt(score, 0, 1).TremoloPicking = new TremoloPickingEffect { Marks = 2 };

        if (isRun)
        {
            var split = new TrackOperationSettings { Kind = TrackOperationKind.SplitByPitch, Rule = "All", SplitNote = "E3" };
            TrackOperationRunner.Apply(score, [split], OperationTiming.BeforeSplit);
        }
        else
        {
            Assert.True(new SplitChordByPitchCommand(0, 52).Apply(score).Success);
        }

        var rests = score.Tracks.SelectMany(track => Enumerable.Range(0, 2).Select(index => BeatAt(score, (int)track.Index, index))).Where(beat => beat.Notes.Count == 0).ToList();
        Assert.Equal(2, rests.Count);
        Assert.All(rests, rest => Assert.Equal("", NoteMarks(rest)));
    }

    private static EditorScreen OpenChord()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" :4 (5.6 5.5) r r r |"), "", SongPlace.New, [], []));
        screen.Selection.SelectNotes(BeatAt(screen.Score, GuitarTrack, 0).Notes);
        return screen;
    }

    [Fact]
    public void NoTremoloPicking_IsNotTheLastSpeed_AndRepeatStillTakesTheMarkOff()
    {
        using var folder = new TempFolder("tremolo-off");
        var dialogTool = EditorTools.Registry.ForId("roll-tremolo-picking")!;
        var lineTool = EditorTools.Registry.ForId("tremolo-picking-last")!;
        string speed = "1/8";
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values.With("speed", speed));
        var screen = OpenChord();
        Assert.True(runner.Run(dialogTool, screen).Success);
        speed = "No tremolo picking";
        Assert.True(runner.Run(dialogTool, screen).Success);
        Assert.Null(BeatAt(screen.Score, GuitarTrack, 0).TremoloPicking);

        Assert.True(runner.Run(lineTool, screen).Success);
        Assert.Equal(1, BeatAt(screen.Score, GuitarTrack, 0).TremoloPicking!.Marks);

        Assert.True(runner.Run(dialogTool, screen).Success);
        var marked = OpenChord();
        Assert.True(runner.Run(lineTool, marked).Success);
        runner.Last.Record(dialogTool.Id, ToolValues.Defaults(dialogTool.Fields).With("speed", "No tremolo picking"));
        Assert.True(runner.RepeatLast(marked, EditorTools.Registry).Success);
        Assert.Null(BeatAt(marked.Score, GuitarTrack, 0).TremoloPicking);
    }

    [Fact]
    public void AnOlderSettingsFileWithNoTremoloPicking_GivesTheLineTheStandardSpeed()
    {
        using var folder = new TempFolder("tremolo-old-file");
        var store = new ToolSettingsStore(folder.Path);
        var dialogTool = EditorTools.Registry.ForId("roll-tremolo-picking")!;
        store.Save(dialogTool, ToolValues.Defaults(dialogTool.Fields).With("speed", "No tremolo picking"));
        var screen = OpenChord();

        var result = new ToolRunner(store, request => null).Run(EditorTools.Registry.ForId("tremolo-picking-last")!, screen);

        Assert.True(result.Success, result.Message);
        Assert.Equal(2, BeatAt(screen.Score, GuitarTrack, 0).TremoloPicking!.Marks);
    }

    [Fact]
    public void NoBrush_IsNotTheLastStroke_SoTheQuickStrumStillStrumsUp()
    {
        using var folder = new TempFolder("strum-off");
        var store = new ToolSettingsStore(folder.Path);
        var strum = EditorTools.Registry.ForId("strum")!;
        string direction = "Upstroke";
        var runner = new ToolRunner(store, request => request.Values.With("direction", direction));
        var screen = OpenChord();
        Assert.True(runner.Run(strum, screen).Success);
        direction = "No brush";
        Assert.True(runner.Run(strum, screen).Success);
        Assert.Equal(BrushType.None, BeatAt(screen.Score, GuitarTrack, 0).BrushType);

        var quick = runner.RunSaved(strum, screen);

        Assert.True(quick.Success, quick.Message);
        Assert.Equal(BrushType.BrushUp, BeatAt(screen.Score, GuitarTrack, 0).BrushType);

        store.Save(strum, ToolValues.Defaults(strum.Fields).With("direction", "No brush"));
        Assert.Equal("Downstroke", new ToolRunner(store, request => null).SavedValues(strum).Text("direction"));
    }
}
