using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Tests.Tracks;
using SkiaSharp;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>
/// Small faults of what the roll shows and keeps selected: the handles of a one-pitch box, the velocity lane under Fold, the colour of a dead note,
/// the double-click sentences, notes Fold hides after a change, bars that repeat the bar before, and whole ties after a tool.
/// </summary>
[Collection(AlphaTabCollection.Name)]
public class PianoRollViewFixTests
{
    private const int Quarter = 960;
    private const int Bar = 4 * Quarter;
    private const double CloseColour = 60;
    private const string Header = "\\title \"T\" . ";

    private static readonly RollScale CMajor = RollScale.MajorOn(0);

    private static EditorScreen Open(string alphaTex) => new(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], []));

    private static List<RollNote> Notes(RollModel model) => [.. Enumerable.Range(0, model.Time.BarCount).SelectMany(model.NotesInBar)];

    private static RollViewport ViewOf(RollModel model)
    {
        var view = new RollViewport { Width = 848, Height = 424, LaneHeight = RollLane.DefaultHeight };
        view.FitTo(Notes(model), model.Time);
        return view;
    }

    // ----- The handles of the selection box -----

    [Fact]
    public void ABoxOnOnePitch_HasOnlyTheHandlesAtItsSides()
    {
        var screen = Open(Header + ":8 3.6 3.6 3.6 r r r r r |");
        var model = RollModel.Build(screen.Score, 0, 0);
        var box = RollNoteBox.Of(Notes(model))!;
        var area = RollSelectionExtras.AreaOf(ViewOf(model), box);

        Assert.Equal([RollBoxHandle.Left, RollBoxHandle.Right], RollSelectionExtras.HandlesOf(box));
        Assert.Null(RollSelectionExtras.HandleAt(area, box, area.MiddleX, area.Top));
        Assert.Equal(8, RollSelectionExtras.HandlesOf(box with { HighPitch = box.LowPitch + 1 }).Count);
    }

    // ----- The velocity lane under Fold -----

    [Theory]
    [InlineData(true, 2)]
    [InlineData(false, 3)]
    public void TheVelocityLane_ChangesOnlyTheNotesThatAreShown(bool isFolded, int shown)
    {
        var screen = Open(Header + ":4 3.5 4.4 0.3 r |");
        var model = RollModel.Build(screen.Score, 0, 0);
        var view = ViewOf(model);
        view.FoldTo(isFolded ? RollFold.Of(CMajor) : null);
        var stems = RollLane.Stems(model, view);
        Assert.Equal(shown, stems.Count);
        var before = Notes(model).Select(note => note.Velocity).ToArray();
        var gestures = new RollLaneGestures(model, view);
        double fromX = stems[^1].X + 10;
        double toX = stems[0].X - 10;
        double y = RollLane.YOf(view, 30);

        gestures.Press(fromX, y, RollButton.Left, RollModifiers.None);
        gestures.Move((fromX + toX) / 2, y, RollModifiers.None);
        gestures.Move(toX, y, RollModifiers.None);
        gestures.Release(toX, y);
        model.RebuildBars(screen.Score, gestures.Finished!.Command.Apply(screen.Score).ChangedBars);

        int[] expected = isFolded ? [30, before[1], 30] : [30, 30, 30];
        Assert.Equal(expected, Notes(model).Select(note => note.Velocity));
    }

    // ----- Dead notes take the colour of the others -----

    private static double ClosestInCross(RollPaintInput input, RollNote note, SKColor wanted)
    {
        using var bitmap = RollPainter.Render(input);
        var box = RollNotePainter.BoxOf(input.View, note);
        return Enumerable.Range((int)box.Left, (int)box.Height).SelectMany(x => Enumerable.Range((int)box.Top, (int)box.Height).Select(y => bitmap.GetPixel(x, y)))
            .Min(pixel => Math.Sqrt(Math.Pow(pixel.Red - wanted.Red, 2) + Math.Pow(pixel.Green - wanted.Green, 2) + Math.Pow(pixel.Blue - wanted.Blue, 2)));
    }

    [Theory]
    [InlineData("none")]
    [InlineData("track")]
    [InlineData("string")]
    [InlineData("voice")]
    public void ADeadNote_IsDrawnInTheColourChosenForTheNotes(string choice)
    {
        bool isVoice = choice == "voice";
        var screen = Open(Header + (isVoice ? "\\track \"G\" :4 0.4 r r r | r.1 | \\voice :4 x.5 r r r | r.1 |" : ":4 x.5 r r r |"));
        var model = RollModel.Build(screen.Score, 0, 0, isVoice ? 1 : 0);
        var note = Notes(model).Single(found => found.IsDead);
        var colours = RollColours.Light;
        var magenta = new SKColor(200, 0, 200);
        var input = new RollPaintInput(model, ViewOf(model), colours, new HashSet<SelectedItem>(), 0, RollRulerMarks.None)
        {
            TrackColour = choice == "track" ? magenta : null,
            ColourMode = choice == "string" ? RollNoteColourMode.String : RollNoteColourMode.Velocity,
            ColourVoices = isVoice,
        };
        var wanted = choice switch
        {
            "track" => magenta,
            "string" => RollTrackColours.Of(note.StringNumber!.Value - 1, colours),
            "voice" => VoiceColours.Of(1, VoiceColours.IsDarkSheet(colours.Sheet))!.Value,
            _ => colours.Note,
        };

        Assert.Equal((isVoice ? 1 : 0, false), (note.Voice, note.IsFaint));
        Assert.True(ClosestInCross(input, note, wanted) < CloseColour);
    }

    // ----- Double-click on a key or a bar without notes of the voice -----

    [Fact]
    public void ADoubleClickThatSelectsNothing_SaysWhetherAnotherVoiceHasTheNotes()
    {
        var screen = Open(Header + "\\track \"G\" :4 3.6 r r r | r r r r | r r r r | \\voice :4 5.5 r r r | 5.5 r r r | r r r r |");
        var model = RollModel.Build(screen.Score, 0, 0);

        Assert.Equal("The notes of D3 are in another voice: choose that voice to select them.", RollSelectionExtras.NothingOfPitch(model, 50, "D3"));
        Assert.Equal("No note of C4 in this track.", RollSelectionExtras.NothingOfPitch(model, 60, "C4"));
        Assert.Equal("The notes of bar 2 are in another voice: choose that voice to select them.", RollSelectionExtras.NothingInBar(model, 1));
        Assert.Equal("No note starts in bar 3.", RollSelectionExtras.NothingInBar(model, 2));
    }

    // ----- Notes that Fold hides after a change -----

    private static string SentenceAfterMoving(string alphaTex, int semitones, bool isLocked, bool isFolded = true)
    {
        var screen = Open(alphaTex);
        var model = RollModel.Build(screen.Score, 0, 0);
        var view = ViewOf(model);
        view.FoldTo(isFolded ? RollFold.Of(CMajor) : null);
        var items = Notes(model).Select(note => note.Item).ToList();
        var context = new RollKeyContext(0, 0, 0, false, Quarter, default);
        var edit = isLocked
            ? RollKeyEdits.MoveInScale(screen.Score, model, items, 1, CMajor)
            : RollKeyEdits.MoveInPitch(model, items, context, semitones);
        Assert.True(screen.Apply(edit.Command!).Success);

        var after = RollModel.Build(screen.Score, 0, 0);
        return RollSelectionExtras.HiddenByFoldSentence(after, view, edit.Command!.Placed, pitch => $"pitch {pitch}");
    }

    [Theory]
    [InlineData(":4 3.5 r r r |", 1, false, true, "The note is now pitch 49, hidden by Fold.")]
    [InlineData(":4 (3.5 2.4 0.3) r r r |", 2, false, true, "The note is now pitch 54, hidden by Fold.")]
    [InlineData(":4 (3.5 2.4 0.3) r r r |", 1, false, true, "2 of the notes are now hidden by Fold.")]
    [InlineData(":4 3.5 r r r |", 1, true, true, "")]
    [InlineData(":4 3.5 r r r |", 1, false, false, "")]
    public void AChangeThatPutsNotesOffTheShownRows_IsSaid(string song, int semitones, bool isLocked, bool isFolded, string sentence)
    {
        Assert.Equal(sentence, SentenceAfterMoving(Header + song, semitones, isLocked, isFolded));
    }

    [Fact]
    public void TheRoll_AddsTheHiddenSentenceAfterTheEditsOwn()
    {
        Assert.Contains("RollSelectionExtras.HiddenByFoldSentence(Model!, View, command.Placed, pitch => PitchName(pitch, tick))",
            AppSource.File("ViewModels", "PianoRollViewModel.Guitar.cs"), StringComparison.Ordinal);
    }

    // ----- Bars that repeat the bar before -----

    private static Score WithSigns(string alphaTex, params (int Bar, SimileMark Mark)[] signs)
    {
        var score = TestSongs.FromAlphaTex(alphaTex);
        foreach (var (index, mark) in signs)
        {
            var bar = score.Tracks[0].Staves[0].Bars[index];
            bar.Voices[0].Beats[0].IsEmpty = true;
            bar.SimileMark = mark;
            BarRules.Finish([bar]);
        }

        return score;
    }

    private static IEnumerable<(long, int, bool)> Shown(RollModel model) => Notes(model).Select(note => (note.Start, note.Pitch, note.IsFaint));

    [Fact]
    public void ARepeatedBar_ShowsTheNotesItPlaysFaintly_AndFollowsAChange()
    {
        var score = WithSigns(Header + ":1 3.6 | r | r |", (1, SimileMark.Simple), (2, SimileMark.Simple));
        var model = RollModel.Build(score, 0, 0);

        Assert.Equal([(0L, 43, false), (Bar, 43, true), (2L * Bar, 43, true)], Shown(model));
        Assert.Single(RollOperationSupport.EditedNotes(model));
        Assert.Null(model.Find(Notes(model)[1].Item with { Position = Notes(model)[1].Item.Position with { Bar = 1 } }));

        score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0].Fret = 5;
        model.RebuildBars(score, [0]);

        Assert.Equal([45, 45, 45], Notes(model).Select(note => note.Pitch));
        Assert.Equal(SimileMark.Simple, score.Tracks[0].Staves[0].Bars[2].SimileMark);
    }

    [Fact]
    public void TheSignForTwoBars_ShowsBoth_AndFollowsAChangeOfTheFirst()
    {
        var score = WithSigns(Header + ":1 3.6 | 5.6 | r | r |", (2, SimileMark.FirstOfDouble), (3, SimileMark.SecondOfDouble));
        var model = RollModel.Build(score, 0, 0);
        Assert.Equal([43, 45, 43, 45], Notes(model).Select(note => note.Pitch));

        score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0].Fret = 8;
        model.RebuildBars(score, [0]);

        Assert.Equal([48, 45, 48, 45], Notes(model).Select(note => note.Pitch));
    }

    [Fact]
    public void ASignInTheFirstBar_StaysEmpty()
    {
        var score = WithSigns(Header + ":1 r | 3.6 |", (0, SimileMark.Simple));

        Assert.Equal([((long)Bar, 43, false)], Shown(RollModel.Build(score, 0, 0)));
    }

    // ----- A held note stays selected as a whole after a roll tool -----

    private const string HeldOverTheBar = Header + "\\track \"A\" :4 r r 5.6 5.6 | -.6 -.6 r r | r r r r | \\track \"B\" :1 r | r | r |";

    private static Beat BeatAt(EditorScreen screen, int bar, int beat) => screen.Score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[beat];

    [Theory]
    [InlineData("set-pitch", "pitch", "G3")]
    [InlineData("join-notes", "", "")]
    [InlineData("duplicate-after", "", "")]
    [InlineData("move-to-track", "track", "2")]
    public void AfterARollTool_EveryPieceOfAHeldNoteIsSelected(string toolId, string key, string value)
    {
        var screen = Open(HeldOverTheBar);
        var notes = toolId == "join-notes" ? new[] { BeatAt(screen, 0, 2).Notes[0], BeatAt(screen, 0, 3).Notes[0] } : [BeatAt(screen, 0, 3).Notes[0]];
        screen.Selection.SelectNotes(notes);
        var tool = EditorTools.Registry.ForId(toolId)!;
        var values = ToolValues.Defaults(tool.Fields);

        var result = tool.Run(screen, key.Length == 0 ? values : values.With(key, value));

        Assert.True(result.Success, result.Message);
        var model = RollModel.Build(screen.Score, screen.Selection.Items[0].Position.Track, 0);
        var chosen = RollOperationSupport.SelectedNotes(screen.Score, model, screen.Selection.Items);
        var held = Assert.Single(chosen, note => note.IsTiedChain);
        Assert.Contains(screen.Selection.Items, item => item.Position.Bar > held.Position.Bar);

        // Transpose moves the held note as a whole: every selected piece goes up.
        var items = screen.Selection.Items.ToList();
        var expected = PitchesOf(screen, items).Select(pitch => pitch + 1).ToList();
        Assert.True(screen.Apply(new TransposeNotesCommand(items, 1)).Success);

        Assert.Equal(expected, PitchesOf(screen, items));
    }

    private static List<int> PitchesOf(EditorScreen screen, IEnumerable<SelectedItem> items) =>
        [.. items.Select(item => (int)Selection.NoteByKey(Selection.Find(screen.Score, item.Position)!, item.NoteKey!.Value)!.RealValue)];

    [Fact]
    public void SelectUnderneath_TakesEveryPieceOfTheHeldNote()
    {
        var screen = Open(HeldOverTheBar);
        NotePerformances.Set(BeatAt(screen, 0, 2).Notes[0], new NotePerformance(LengthTicks: 2 * Quarter));
        screen.Selection.SelectNotes([BeatAt(screen, 0, 2).Notes[0]]);
        var tool = EditorTools.Registry.ForId("select-underneath")!;

        Assert.True(tool.Run(screen, ToolValues.Defaults(tool.Fields)).Success);

        Assert.Equal([0, 1, 1], screen.Selection.Items.Select(item => item.Position.Bar).Order());
    }
}
