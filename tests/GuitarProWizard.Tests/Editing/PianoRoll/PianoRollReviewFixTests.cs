using System.Diagnostics;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Export;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>The cases of the Opus review of the piano roll Core: each test reproduces one finding note by note.</summary>
public class PianoRollReviewFixTests
{
    private const int Quarter = 960;
    private const int BarTicks = 3840;
    private const int GridStep = 240;
    private const int MiddleString = 2;
    private const int HighString = 3;
    private const int LowString = 1;
    private const int SomePitch = 47;
    private const int ReleaseOffset = 60;
    private const int FullBend = 4;
    private const string Header = "\\title \"T\" . ";

    private static readonly RollKeyContext Context = new(0, 0, 0, false, GridStep, false);

    private static EditorScreen Screen(string bars) =>
        new(new EditorSong(TestSongs.FromAlphaTex(Header + (bars.StartsWith(':') ? bars : ":4 " + bars)), "", SongPlace.New, [], []));

    private static RollModel ModelOf(EditorScreen screen) => RollModel.Build(screen.Score, 0, 0);

    private static Voice VoiceOf(Score score, int bar) => score.Tracks[0].Staves[0].Bars[bar].Voices[0];

    private static void AssertDone(EditResult result) => Assert.True(result.Success, result.Message);

    private static RollNoteChange NewNote(long start, int ticks, int pitch) => new(start, ticks, ticks, pitch);

    private static RollChangeCommand Command(IReadOnlyList<SelectedItem> removals, IReadOnlyList<RollNoteChange> additions) =>
        new(0, 0, 0, removals, additions, "Test change");

    /// <summary>The bar's beats as "start+length:pitches" (r = rest, ~ = tied from the note before), notes by pitch.</summary>
    private static string Describe(Score score, int bar)
    {
        var parts = new List<string>();
        int cursor = 0;
        foreach (var beat in VoiceOf(score, bar).Beats)
        {
            int length = (int)beat.DisplayDuration;
            var notes = beat.Notes.OrderBy(note => note.RealValue).Select(note => (note.IsTieDestination ? "~" : "") + (int)note.RealValue);
            parts.Add($"{cursor}+{length}:{(beat.Notes.Count == 0 ? "r" : string.Join(",", notes))}");
            cursor += length;
        }

        return string.Join(" ", parts);
    }

    private static Beat BeatStartingAt(Score score, int bar, int start)
    {
        int cursor = 0;
        foreach (var beat in VoiceOf(score, bar).Beats)
        {
            if (cursor == start)
            {
                return beat;
            }

            cursor += (int)beat.DisplayDuration;
        }

        throw new InvalidOperationException($"No beat starts at {start} in bar {bar + 1}.");
    }

    private static Note NoteAt(Score score, int bar, int start, int pitch) =>
        BeatStartingAt(score, bar, start).Notes.Single(note => (int)note.RealValue == pitch);

    private static List<int> Offsets(Beat beat) =>
        [.. beat.Notes.OrderBy(note => note.RealValue).Select(note => NotePerformances.Get(note)?.OffsetTicks ?? 0)];

    private static SelectedItem ItemOfString(RollModel model, int bar, int stringNumber) =>
        model.NotesInBar(bar).Single(note => note.StringNumber == stringNumber).Item;

    // ----- 1. An edit never cuts a held tie of an untouched note -----

    private const string HeldTie = "(0.6 0.5) (-.6 3.4) r r | r r r r |";

    [Fact]
    public void Edit_InTheNextBar_LeavesAnUntouchedHeldTieAndItsBarAlone()
    {
        var screen = Screen(HeldTie);
        var score = screen.Score;
        string before = Describe(score, 0);
        var barBeats = VoiceOf(score, 0).Beats.ToList();
        Assert.Equal("0+960:40,45 960+960:~40,53 1920+960:r 2880+960:r", before);

        AssertDone(screen.Apply(Command([], [NewNote(BarTicks + Quarter, Quarter, SomePitch)])));

        Assert.Equal(before, Describe(score, 0));
        Assert.True(barBeats.SequenceEqual(VoiceOf(score, 0).Beats), "the unchanged bar kept its beat objects");
        Assert.True(NoteAt(score, 0, Quarter, 40).IsTieDestination);
    }

    [Fact]
    public void Edit_InTheSameBar_WritesTheUntouchedHeldNoteAsTiedPiecesInEachBeatItSpans()
    {
        var screen = Screen(HeldTie);
        var score = screen.Score;

        AssertDone(screen.Apply(Command([], [NewNote(3 * Quarter, Quarter, 76)])));

        Assert.Equal("0+960:40,45 960+960:~40,53 1920+960:r 2880+960:76", Describe(score, 0));
        var chain = NoteAt(score, 0, 0, 40);
        Assert.Same(NoteAt(score, 0, Quarter, 40), chain.TieDestination);
        Assert.Equal(2 * Quarter, ModelOf(screen).NotesInBar(0).Single(note => note.Pitch == 40).WrittenTicks);
    }

    [Fact]
    public void Edit_OverAHeldNote_StillCutsIt()
    {
        var screen = Screen(HeldTie);
        var score = screen.Score;

        AssertDone(screen.Apply(Command([], [NewNote(Quarter + Quarter / 2, Quarter / 2, 76)])));

        var held = ModelOf(screen).NotesInBar(0).Single(note => note.Pitch == 40);
        Assert.Equal(Quarter + Quarter / 2, held.WrittenTicks);
        Assert.Equal("0+960:40,45", Describe(score, 0).Split(' ')[0]);
    }

    [Fact]
    public void Edit_OfAHeldTie_UndoRestoresTheBytes()
    {
        EditTestHelper.AssertUndoRestoresBytes(Screen(HeldTie).Score, Command([], [NewNote(BarTicks + Quarter, Quarter, SomePitch)]));
        EditTestHelper.AssertUndoRestoresBytes(Screen(HeldTie).Score, Command([], [NewNote(3 * Quarter, Quarter, 76)]));
    }

    // ----- 2. A strummed chord stays one beat -----

    private const string StrummedChord = ":2 (0.6 0.5 0.4 0.3 0.2 0.1) r | :4 r r r r |";
    private static readonly int[] StrumOffsets = [0, 24, 48, 72, 96, 120];

    private static EditorScreen StrummedScreen()
    {
        var screen = Screen(StrummedChord);
        var notes = BeatStartingAt(screen.Score, 0, 0).Notes.OrderBy(note => note.RealValue).ToList();
        for (int index = 0; index < notes.Count; index++)
        {
            NotePerformances.Set(notes[index], new NotePerformance(OffsetTicks: StrumOffsets[index]));
        }

        return screen;
    }

    [Fact]
    public void KeyUp_OnOneNoteOfAStrummedChord_KeepsOneBeatAndEveryOffsetAndLength()
    {
        var screen = StrummedScreen();
        var model = ModelOf(screen);
        var item = ItemOfString(model, 0, 3);

        AssertDone(screen.Apply(RollKeyEdits.MoveInPitch(model, [item], Context, 1).Command!));

        var score = screen.Score;
        Assert.Equal("0+1920:40,45,51,55,59,64 1920+1920:r", Describe(score, 0));
        Assert.Equal(StrumOffsets, Offsets(BeatStartingAt(score, 0, 0)));
        Assert.All(BeatStartingAt(score, 0, 0).Notes, note => Assert.Null(NotePerformances.Get(note)?.LengthTicks));
    }

    [Fact]
    public void SetFret_OnOneNoteOfAStrummedChord_KeepsOneBeatAndEveryOffset()
    {
        var screen = StrummedScreen();
        var strings = RollStrings.ViewOf(screen.Score.Tracks[0].Staves[0])!;
        var model = ModelOf(screen);

        AssertDone(screen.Apply(RollStrings.SetFret(model, strings, [ItemOfString(model, 0, 3)], Context, 2).Command!));

        Assert.Equal("0+1920:40,45,52,55,59,64 1920+1920:r", Describe(screen.Score, 0));
        Assert.Equal(StrumOffsets, Offsets(BeatStartingAt(screen.Score, 0, 0)));
    }

    [Fact]
    public void ChangeString_OnOneNoteOfAStrummedChord_KeepsOneBeatAndEveryOffset()
    {
        var screen = Screen(":2 (0.6 0.5 0.3 0.2 0.1) r | :4 r r r r |");
        var notes = BeatStartingAt(screen.Score, 0, 0).Notes.OrderBy(note => note.RealValue).ToList();
        for (int index = 0; index < notes.Count; index++)
        {
            NotePerformances.Set(notes[index], new NotePerformance(OffsetTicks: StrumOffsets[index]));
        }

        var strings = RollStrings.ViewOf(screen.Score.Tracks[0].Staves[0])!;
        var model = ModelOf(screen);
        var highest = model.NotesInBar(0).Single(note => note.Pitch == 64);

        AssertDone(screen.Apply(RollStrings.MoveToString(model, strings, [highest.Item], Context, HighString).Command!));

        Assert.Equal("0+1920:40,45,55,59,64 1920+1920:r", Describe(screen.Score, 0));
        Assert.Equal(StrumOffsets[..5], Offsets(BeatStartingAt(screen.Score, 0, 0)));
        Assert.Equal(HighString, (int)NoteAt(screen.Score, 0, 0, 64).String);
    }

    [Fact]
    public void MovingAWholeStrummedChordOneBeat_KeepsOneBeatAndItsOffsets()
    {
        var screen = StrummedScreen();
        var model = ModelOf(screen);
        var all = RollKeyEdits.SelectAll(model);
        var context = Context with { GridStepTicks = Quarter };

        AssertDone(screen.Apply(RollKeyEdits.MoveInTime(model, all, context, 1, false).Command!));

        Assert.Equal("0+960:r 960+1920:40,45,50,55,59,64 2880+960:r", Describe(screen.Score, 0));
        Assert.Equal(StrumOffsets, Offsets(BeatStartingAt(screen.Score, 0, Quarter)));
    }

    [Fact]
    public void DraggingAWholeStrummedChordOneBeat_KeepsOneBeatAndItsOffsets()
    {
        var screen = StrummedScreen();
        var model = ModelOf(screen);
        var view = new RollViewport { Width = 900, Height = 400, BeatWidth = 96, RowHeight = 14, TopPitch = 66 };
        view.SetSong(model.Time);
        var gestures = new RollGestures(model, view) { Tool = RollTool.Pencil, GridStepTicks = Quarter, PencilTicks = Quarter };
        gestures.Selection = new HashSet<SelectedItem>(RollKeyEdits.SelectAll(model));
        double rowY = view.YOf(64) + (view.RowHeight / 2);
        double fromX = view.XOf(480) + 1;

        gestures.Press(fromX, rowY, RollButton.Left, RollModifiers.None, 1);
        gestures.Move(fromX + 48, rowY, RollModifiers.None);
        gestures.Move(fromX + Quarter / 10, rowY, RollModifiers.None);
        gestures.Release(fromX + Quarter / 10, rowY);

        var edit = Assert.IsType<RollEdit>(gestures.Finished);
        AssertDone(screen.Apply(edit.Command));
        Assert.Equal("0+960:r 960+1920:40,45,50,55,59,64 2880+960:r", Describe(screen.Score, 0));
        Assert.Equal(StrumOffsets, Offsets(BeatStartingAt(screen.Score, 0, Quarter)));
    }

    [Fact]
    public void KeyUp_OnAStrummedChord_UndoRestoresTheBytes()
    {
        var screen = StrummedScreen();
        var model = ModelOf(screen);

        EditTestHelper.AssertUndoRestoresBytes(screen.Score, RollKeyEdits.MoveInPitch(model, [ItemOfString(model, 0, 3)], Context, 1).Command!);
    }

    // ----- 3. The tied pieces of a rewritten chain are their own notes -----

    private const string BentChain = "r r r 5.1 | -.1 r r r | r r r r |";

    private static EditorScreen BentChainScreen()
    {
        var screen = Screen(BentChain);
        var first = NoteAt(screen.Score, 0, 3 * Quarter, 69);
        first.BendType = BendType.Bend;
        first.BendPoints = [new BendPoint(0, 0), new BendPoint(ReleaseOffset, FullBend)];
        first.Accentuated = AccentuationType.Normal;
        first.IsStaccato = true;
        var tied = NoteAt(screen.Score, 1, 0, 69);
        tied.BendType = BendType.Release;
        tied.BendPoints = [new BendPoint(0, FullBend), new BendPoint(ReleaseOffset, 0)];
        Assert.Equal([FullBend, 0], BendValues(tied));
        return screen;
    }

    private static List<int> BendValues(Note note) => [.. note.BendPoints?.Select(point => (int)point.Value) ?? []];

    [Fact]
    public void Edit_OfTheBarOfATiedBendRelease_KeepsTheReleaseAndDoesNotRepeatTheAttack()
    {
        var screen = BentChainScreen();
        var score = screen.Score;

        AssertDone(screen.Apply(Command([], [NewNote(BarTicks + 2 * Quarter, Quarter, SomePitch)])));

        var tied = NoteAt(score, 1, 0, 69);
        Assert.True(tied.IsTieDestination);
        Assert.Equal([FullBend, 0], BendValues(tied));
        Assert.Equal(AccentuationType.None, tied.Accentuated);
        Assert.False(tied.IsStaccato);
        var first = NoteAt(score, 0, 3 * Quarter, 69);
        Assert.Equal([0, FullBend], BendValues(first));
        Assert.Equal(AccentuationType.Normal, first.Accentuated);
    }

    [Fact]
    public void MovingAChain_KeepsTheAttackOnTheFirstPieceAndTheReleaseOnTheLast()
    {
        var screen = BentChainScreen();
        var score = screen.Score;
        var model = ModelOf(screen);
        var chain = Assert.Single(model.NotesInBar(0));

        AssertDone(screen.Apply(RollKeyEdits.MoveInTime(model, [chain.Item], Context, -1, false).Command!));

        var pieces = new List<Note>
        {
            BeatStartingAt(score, 0, 2640).Notes[0],
            BeatStartingAt(score, 0, 2880).Notes[0],
            BeatStartingAt(score, 1, 0).Notes[0],
        };
        Assert.Equal([0, FullBend], BendValues(pieces[0]));
        Assert.Equal(AccentuationType.Normal, pieces[0].Accentuated);
        Assert.Empty(BendValues(pieces[1]));
        Assert.Equal(AccentuationType.None, pieces[1].Accentuated);
        Assert.False(pieces[1].IsStaccato);
        Assert.Equal([FullBend, 0], BendValues(pieces[2]));
        Assert.Equal(AccentuationType.None, pieces[2].Accentuated);
    }

    [Fact]
    public void RewritingABentChain_UndoRestoresTheBytes()
    {
        var screen = BentChainScreen();
        EditTestHelper.AssertUndoRestoresBytes(screen.Score, Command([], [NewNote(BarTicks + 2 * Quarter, Quarter, SomePitch)]));
    }

    // ----- 4. Beat-level things -----

    [Fact]
    public void Join_KeepsTheTextAndChordNameOfTheBeatThatNoLongerStarts()
    {
        var screen = Screen("3.6 3.6 r r | r r r r |");
        var score = screen.Score;
        var staff = score.Tracks[0].Staves[0];
        var second = BeatStartingAt(score, 0, Quarter);
        second.Text = "rit.";
        second.ChordId = "g";
        staff.AddChord("g", new Chord { Name = "G", ShowDiagram = false });
        var model = ModelOf(screen);

        var join = RollOperations.Join(score, model, model.NotesInBar(0).Select(note => note.Item).ToList());
        AssertDone(screen.Apply(join.Command!));

        Assert.Equal("0+960:43 960+960:~43 1920+1920:r", Describe(score, 0));
        var kept = BeatStartingAt(score, 0, Quarter);
        Assert.Equal("rit.", kept.Text);
        Assert.Equal("g", kept.ChordId);
        Assert.Null(BeatStartingAt(score, 0, 0).Text);
    }

    [Fact]
    public void Move_TakesTheBeatEffectsOfTheNoteAlongAndLeavesTheOldTickPlain()
    {
        var screen = Screen("3.6 r r r | r r r r |");
        var score = screen.Score;
        var old = BeatStartingAt(score, 0, 0);
        old.Slap = true;
        old.BrushType = BrushType.BrushUp;
        old.PickStroke = PickStroke.Down;
        old.Vibrato = VibratoType.Slight;
        old.Fade = FadeType.FadeIn;
        var model = ModelOf(screen);

        AssertDone(screen.Apply(RollKeyEdits.MoveInTime(model, [model.NotesInBar(0).Single().Item], Context with { GridStepTicks = Quarter }, 1, false).Command!));

        var moved = BeatStartingAt(score, 0, Quarter);
        Assert.Equal((true, BrushType.BrushUp, PickStroke.Down, VibratoType.Slight, FadeType.FadeIn), (moved.Slap, moved.BrushType, moved.PickStroke, moved.Vibrato, moved.Fade));
        var left = BeatStartingAt(score, 0, 0);
        Assert.Equal((false, BrushType.None, PickStroke.None, VibratoType.None, FadeType.None), (left.Slap, left.BrushType, left.PickStroke, left.Vibrato, left.Fade));
    }

    [Fact]
    public void Join_UndoRestoresTheBytes()
    {
        var screen = Screen("3.6 3.6 r r | r r r r |");
        BeatStartingAt(screen.Score, 0, Quarter).Text = "rit.";
        var model = ModelOf(screen);

        EditTestHelper.AssertUndoRestoresBytes(screen.Score, RollOperations.Join(screen.Score, model, model.NotesInBar(0).Select(note => note.Item).ToList()).Command!);
    }

    // ----- 5. Untie only the selected notes -----

    private const string HeldChord = ":1 (0.6 0.5 0.4) | (-.6 -.5 -.4) |";

    [Fact]
    public void Untie_OfOneNoteOfAHeldChord_LeavesTheOtherNotesTied()
    {
        var screen = Screen(HeldChord);
        var score = screen.Score;
        var model = ModelOf(screen);
        var middle = model.NotesInBar(0).Single(note => note.StringNumber == MiddleString);
        Assert.True(middle.IsTiedChain);

        var untie = RollTies.Untie(score, model, [middle.Item]);
        AssertDone(screen.Apply(untie.Command!));

        var second = VoiceOf(score, 1).Beats[0].Notes.ToDictionary(note => (int)note.String);
        Assert.False(second[MiddleString].IsTieDestination);
        Assert.True(second[LowString].IsTieDestination);
        Assert.True(second[HighString].IsTieDestination);
    }

    [Fact]
    public void Untie_OfOneNoteOfAHeldChord_UndoRestoresTheBytes()
    {
        var screen = Screen(HeldChord);
        var model = ModelOf(screen);
        var middle = model.NotesInBar(0).Single(note => note.StringNumber == MiddleString);

        EditTestHelper.AssertUndoRestoresBytes(screen.Score, RollTies.Untie(screen.Score, model, [middle.Item]).Command!);
    }

    [Fact]
    public void UntieCommand_ByBeat_StillReleasesEveryTiedNoteOfTheBeat()
    {
        var screen = Screen(HeldChord);

        AssertDone(screen.Apply(new UntieCommand([new BeatPosition(0, 0, 1, 0, 0)])));

        Assert.All(VoiceOf(screen.Score, 1).Beats[0].Notes, note => Assert.False(note.IsTieDestination));
    }

    // ----- 6. Split at the grid -----

    [Fact]
    public void Split_PutsTheSlideInOnTheFirstPieceAndTheSlideOutAndHammerOnTheLastAndBendsEveryPiece()
    {
        var screen = Screen(":1 5.6 | 7.6 |");
        var score = screen.Score;
        var whole = VoiceOf(score, 0).Beats[0].Notes[0];
        whole.BendType = BendType.Bend;
        whole.BendPoints = [new BendPoint(0, 0), new BendPoint(ReleaseOffset, FullBend)];
        whole.SlideInType = SlideInType.IntoFromBelow;
        whole.SlideOutType = SlideOutType.Shift;
        var model = ModelOf(screen);

        var split = RollOperations.SplitAtGrid(score, model, [model.NotesInBar(0).Single().Item], Quarter);
        AssertDone(screen.Apply(split.Command!));

        var pieces = VoiceOf(score, 0).Beats.Select(beat => beat.Notes[0]).ToList();
        Assert.Equal(4, pieces.Count);
        Assert.Equal([true, true, true, true], pieces.Select(note => note.HasBend));
        Assert.Equal([SlideInType.IntoFromBelow, SlideInType.None, SlideInType.None, SlideInType.None], pieces.Select(note => note.SlideInType));
        Assert.Equal([SlideOutType.None, SlideOutType.None, SlideOutType.None, SlideOutType.Shift], pieces.Select(note => note.SlideOutType));
    }

    // ----- An edit elsewhere keeps every written part of an untouched note (R1-C10-002) -----

    private const int UntouchedString = 5; // "x.2" in alphaTex
    private const string TiedInOneBar = "5.2 -.2 r 3.6 | r r r r |";

    private static List<Note> PartsOfUntouched(Score score) =>
        [.. score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).SelectMany(beat => beat.Notes).Where(note => (int)note.String == UntouchedString)];

    /// <summary>One text per written part of the untouched note: its place, value, tie, marks and beat effects.</summary>
    private static List<string> WrittenParts(Score score) => [.. PartsOfUntouched(score).Select(note =>
    {
        var beat = note.Beat;
        string bend = string.Join("/", note.BendPoints?.Select(point => $"{(int)point.Offset},{(int)point.Value}") ?? []);
        return $"{beat.Voice.Bar.Index}:{beat.DisplayStart}+{beat.DisplayDuration} {beat.Duration} dots={beat.Dots} tied={note.IsTieDestination} fret={note.Fret} "
            + $"bend={note.BendType}:{bend} vibrato={note.Vibrato} in={note.SlideInType} out={note.SlideOutType} hammer={note.IsHammerPullOrigin} accent={note.Accentuated} "
            + $"beatVibrato={beat.Vibrato} fade={beat.Fade}";
    })];

    private static void SetBend(Note note, BendType type, int from, int to)
    {
        note.BendType = type;
        note.BendPoints = [new BendPoint(0, from), new BendPoint(ReleaseOffset, to)];
    }

    /// <summary>The song with the marks set on the parts of the untouched note, saved and opened again so it is finished as a file is.</summary>
    private static EditorScreen MarkedScreen(string bars, Action<List<Note>> mark)
    {
        var score = Screen(bars).Score;
        mark(PartsOfUntouched(score));
        return new EditorScreen(new EditorSong(TestSongs.RoundTrip(score), "", SongPlace.New, [], []));
    }

    private static void MoveOtherNote(EditorScreen screen, int bar, int semitones)
    {
        var model = ModelOf(screen);
        AssertDone(screen.Apply(RollKeyEdits.MoveInPitch(model, [ItemOfString(model, bar, LowString)], Context, semitones).Command!));
    }

    /// <summary>
    /// Moves the other note of the bar up and then down again: both edits write the bar anew, so the untouched note must keep its written parts after the first
    /// and the song must sound byte for byte as before after the second. One Undo of the first edit gives the saved song back.
    /// </summary>
    private static void AssertUntouchedByAnEditElsewhere(EditorScreen screen, int editedBar)
    {
        var score = screen.Score;
        var parts = WrittenParts(score);
        byte[] midi = MidiWriter.ToBytes(score);
        var model = ModelOf(screen);
        EditTestHelper.AssertUndoRestoresBytes(score, RollKeyEdits.MoveInPitch(model, [ItemOfString(model, editedBar, LowString)], Context, 1).Command!);

        MoveOtherNote(screen, editedBar, 1);
        Assert.Equal(parts, WrittenParts(score));
        MoveOtherNote(screen, editedBar, -1);

        Assert.Equal(parts, WrittenParts(score));
        Assert.Equal(midi, MidiWriter.ToBytes(score));
    }

    [Fact]
    public void EditElsewhere_KeepsABendAndItsRelease()
    {
        var screen = MarkedScreen(TiedInOneBar, parts =>
        {
            SetBend(parts[0], BendType.Bend, 0, FullBend);
            SetBend(parts[1], BendType.Release, FullBend, 0);
        });
        Assert.Contains("bend=Release", WrittenParts(screen.Score)[1]);

        AssertUntouchedByAnEditElsewhere(screen, 0);
    }

    [Fact]
    public void EditElsewhere_KeepsABendAndItsHold()
    {
        var screen = MarkedScreen(TiedInOneBar, parts =>
        {
            SetBend(parts[0], BendType.Bend, 0, FullBend);
            SetBend(parts[1], BendType.Hold, FullBend, FullBend);
        });
        Assert.Contains("bend=Hold", WrittenParts(screen.Score)[1]);

        AssertUntouchedByAnEditElsewhere(screen, 0);
    }

    [Fact]
    public void EditElsewhere_KeepsVibratoAndBeatEffectsOfTheTiedPartOnly()
    {
        var screen = MarkedScreen(TiedInOneBar, parts =>
        {
            parts[1].Vibrato = VibratoType.Slight;
            parts[1].Beat.Vibrato = VibratoType.Wide;
            parts[1].Beat.Fade = FadeType.FadeOut;
        });
        Assert.Contains("vibrato=Slight", WrittenParts(screen.Score)[1]);

        AssertUntouchedByAnEditElsewhere(screen, 0);
    }

    [Fact]
    public void EditElsewhere_KeepsASlideOutOnTheFirstPartOfATiedNote()
    {
        var screen = MarkedScreen(":2 5.2 :4 -.2 3.6 | r r r r |", parts => parts[0].SlideOutType = SlideOutType.OutDown);
        Assert.Contains("out=OutDown", WrittenParts(screen.Score)[0]);

        AssertUntouchedByAnEditElsewhere(screen, 0);
    }

    [Fact]
    public void EditElsewhere_KeepsASlideOutOnTheMiddleOfThreePartsOverABarLine()
    {
        var screen = MarkedScreen("r r r 5.2 | :2 -.2 :4 -.2 3.6 |", parts => parts[1].SlideOutType = SlideOutType.OutDown);
        Assert.Contains("out=OutDown", WrittenParts(screen.Score)[1]);

        AssertUntouchedByAnEditElsewhere(screen, 1);
    }

    [Fact]
    public void EditElsewhere_KeepsASlideInOnTheSecondPart()
    {
        var screen = MarkedScreen(TiedInOneBar, parts => parts[1].SlideInType = SlideInType.IntoFromBelow);
        Assert.Contains("in=IntoFromBelow", WrittenParts(screen.Score)[1]);

        AssertUntouchedByAnEditElsewhere(screen, 0);
    }

    [Theory]
    [InlineData("5.2{dd} :16 -.2 :4 3.6 r | r r r r |")]
    [InlineData("5.2{dd} :16 r :4 3.6 r | r r r r |")]
    public void EditElsewhere_KeepsADoubleDottedValue(string bars)
    {
        var screen = MarkedScreen(bars, _ => { });
        Assert.Contains("dots=2", WrittenParts(screen.Score)[0]);

        AssertUntouchedByAnEditElsewhere(screen, 0);
    }

    [Fact]
    public void ABeatThatStartsInsideAPart_CutsOnlyThatPart_AndItsMarksStayOnItsFirstPiece()
    {
        var screen = MarkedScreen(":2 (5.2 3.6) :4 -.2 r | r r r r |", parts => parts[0].SlideOutType = SlideOutType.OutDown);
        var score = screen.Score;
        var model = ModelOf(screen);
        var low = model.NotesInBar(0).Single(note => note.StringNumber == LowString);

        AssertDone(screen.Apply(RollOperations.SplitAtGrid(score, model, [low.Item], Quarter).Command!));

        var parts = PartsOfUntouched(score);
        Assert.Equal([0, Quarter, 2 * Quarter], parts.Select(note => (int)note.Beat.DisplayStart));
        Assert.Equal([false, true, true], parts.Select(note => note.IsTieDestination));
        Assert.Equal([SlideOutType.OutDown, SlideOutType.None, SlideOutType.None], parts.Select(note => note.SlideOutType));
    }

    // ----- 7. Long songs -----

    private const int LongSongBars = 1000;
    // Wide: only against a move that has become far slower, never against a busy PC.
    private const int MostMilliseconds = 30_000;

    [Fact]
    public void SelectAllAndMoveOneGridStep_InAThousandBarSong_IsQuick()
    {
        // Another program can slow a single try, a slow move is slow every time: the fastest of three counts.
        const int tries = 3;
        long fastest = Enumerable.Range(0, tries).Min(_ => MillisecondsToMoveAThousandBars());

        Assert.True(fastest < MostMilliseconds, $"the fastest move took {fastest} ms");
    }

    private static long MillisecondsToMoveAThousandBars()
    {
        string bars = string.Concat(Enumerable.Repeat(":4 r 2.6 3.6 5.6 | ", LongSongBars));
        var screen = Screen(bars);
        var model = ModelOf(screen);
        var all = RollKeyEdits.SelectAll(model);
        var edit = RollKeyEdits.MoveInTime(model, all, Context, -1, false);
        var watch = Stopwatch.StartNew();

        var result = screen.Apply(edit.Command!);

        watch.Stop();
        AssertDone(result);
        Assert.StartsWith("0+720:r 720+960:42", Describe(screen.Score, 0));
        return watch.ElapsedMilliseconds;
    }

    // ----- Every roll operation keeps a Chord to strum chord one beat with its offsets -----

    private static readonly int[] MediumStrum = [0, 24, 48, 72, 96, 120];
    private static readonly int[] ChordPitches = [40, 45, 50, 55, 59, 64];
    private const string Chord = "(0.6 0.5 0.4 0.3 0.2 0.1)";

    /// <summary>A song whose chord beats were made a Medium downstroke strum (offsets 0 to 120) by the Chord to strum command, for the beats named by index.</summary>
    private static EditorScreen StrummedSong(string bars, params int[] strummedBeats)
    {
        var screen = Screen(bars);
        foreach (int beat in strummedBeats)
        {
            var item = new SelectedItem(new BeatPosition(0, 0, 0, 0, beat), 1);
            var settings = new StrumSettings(StrumDirection.Down, StrumSettings.MediumTicks, LetRingChoice.Leave, "", "6 5 4 3 2 1");
            AssertDone(screen.Apply(new StrumCommand([item], settings)));
        }

        Assert.Equal(MediumStrum, Offsets(BeatStartingAt(screen.Score, 0, strummedBeats[0] * Quarter)));
        return screen;
    }

    private static void AssertStrummedChordAt(Score score, int start, int length)
    {
        var beat = BeatStartingAt(score, 0, start);
        Assert.Equal(length, (int)beat.DisplayDuration);
        Assert.Equal(ChordPitches, beat.Notes.OrderBy(note => note.RealValue).Select(note => (int)note.RealValue));
        Assert.Equal(MediumStrum, Offsets(beat));
    }

    private static List<SelectedItem> AllItems(RollModel model) => [.. RollKeyEdits.SelectAll(model)];

    [Fact]
    public void Join_OfAStrummedChordWithTheSameChordAfterIt_KeepsOneBeatAndItsOffsets()
    {
        var screen = StrummedSong($"{Chord} {Chord} r r | r r r r |", 0);
        var model = ModelOf(screen);

        var join = RollOperations.Join(screen.Score, model, AllItems(model));
        AssertDone(screen.Apply(join.Command!));

        AssertStrummedChordAt(screen.Score, 0, 2 * Quarter);
    }

    [Fact]
    public void Join_OfAStrummedChord_UndoRestoresTheBytes()
    {
        var screen = StrummedSong($"{Chord} {Chord} r r | r r r r |", 0);
        var model = ModelOf(screen);

        EditTestHelper.AssertUndoRestoresBytes(screen.Score, RollOperations.Join(screen.Score, model, AllItems(model)).Command!);
    }

    [Fact]
    public void SetLength_OfAStrummedChord_KeepsOneBeatAndItsOffsets()
    {
        var screen = StrummedSong($"{Chord} r r r | r r r r |", 0);
        var model = ModelOf(screen);

        AssertDone(screen.Apply(RollOperations.SetLength(screen.Score, model, AllItems(model), Quarter / 2).Command!));

        AssertStrummedChordAt(screen.Score, 0, Quarter / 2);
    }

    [Fact]
    public void SetLength_OfAStrummedChord_UndoRestoresTheBytes()
    {
        var screen = StrummedSong($"{Chord} r r r | r r r r |", 0);
        var model = ModelOf(screen);

        EditTestHelper.AssertUndoRestoresBytes(screen.Score, RollOperations.SetLength(screen.Score, model, AllItems(model), Quarter / 2).Command!);
    }

    [Fact]
    public void Legato_OfAStrummedChord_KeepsOneBeatAndItsOffsets()
    {
        var screen = StrummedSong($"{Chord} r 0.6 r | r r r r |", 0);
        var model = ModelOf(screen);
        var chord = model.NotesInBar(0).Where(note => note.Start < Quarter).Select(note => note.Item).ToList();

        AssertDone(screen.Apply(RollOperations.Legato(screen.Score, model, chord).Command!));

        AssertStrummedChordAt(screen.Score, 0, 2 * Quarter);
    }

    [Fact]
    public void ShortenOverlaps_OfAStrummedChord_KeepsOneBeatAndItsOffsets()
    {
        var screen = StrummedSong($"{Chord} {Chord} r r | r r r r |", 0);
        foreach (var note in BeatStartingAt(screen.Score, 0, 0).Notes)
        {
            var values = NotePerformances.Get(note) ?? new NotePerformance();
            NotePerformances.Set(note, values with { LengthTicks = Quarter + Quarter / 2 });
        }

        var model = ModelOf(screen);
        var first = model.NotesInBar(0).Where(note => note.Start < Quarter).Select(note => note.Item).ToList();

        AssertDone(screen.Apply(RollOperations.ShortenOverlaps(screen.Score, model, first).Command!));

        AssertStrummedChordAt(screen.Score, 0, Quarter);
    }

    [Fact]
    public void DuplicateAfter_OfAStrummedChord_KeepsBothChordsOneBeatWithTheirOffsets()
    {
        var screen = StrummedSong($"r {Chord} r r | r r r r |", 1);
        var model = ModelOf(screen);

        AssertDone(screen.Apply(RollOperations.DuplicateAfter(screen.Score, model, AllItems(model), GridStep).Command!));

        // The distance is that of the written chord (one beat): a note only heard later does not move the copy on (R5-U07-001).
        AssertStrummedChordAt(screen.Score, Quarter, Quarter);
        AssertStrummedChordAt(screen.Score, 2 * Quarter, Quarter);
    }

    [Fact]
    public void CopyAndPaste_OfAStrummedChord_KeepsTheChordOneBeatWithItsOffsets()
    {
        var screen = StrummedSong($"{Chord} r r r | r r r r |", 0);
        var model = ModelOf(screen);

        var clipboard = RollOperations.Copy(screen.Score, model, AllItems(model));
        AssertDone(screen.Apply(RollOperations.PasteAt(model, clipboard, 2 * Quarter).Command!));

        AssertStrummedChordAt(screen.Score, 0, Quarter);
        AssertStrummedChordAt(screen.Score, 2 * Quarter, Quarter);
    }

    [Fact]
    public void SetPitchAndTranspose_OnAStrummedChord_KeepOneBeatAndItsOffsets()
    {
        var screen = StrummedSong($"{Chord} r r r | r r r r |", 0);
        var model = ModelOf(screen);
        var third = model.NotesInBar(0).Single(note => note.Pitch == 50).Item;

        AssertDone(screen.Apply(RollOperations.SetPitch(screen.Score, model, [third], 51).Command!));

        var beat = BeatStartingAt(screen.Score, 0, 0);
        Assert.Equal([40, 45, 51, 55, 59, 64], beat.Notes.OrderBy(note => note.RealValue).Select(note => (int)note.RealValue));
        Assert.Equal(MediumStrum, Offsets(beat));

        model = ModelOf(screen);
        AssertDone(screen.Apply(RollOperations.Transpose(screen.Score, model, AllItems(model), 2).Command!));

        beat = BeatStartingAt(screen.Score, 0, 0);
        Assert.Equal([42, 47, 53, 57, 61, 66], beat.Notes.OrderBy(note => note.RealValue).Select(note => (int)note.RealValue));
        Assert.Equal(MediumStrum, Offsets(beat));
        Assert.Equal(Quarter, (int)beat.DisplayDuration);
    }

    [Fact]
    public void BuildChordOnAStrummedNote_PutsTheWholeChordInOneBeat()
    {
        var screen = Screen("3.5 r r r | r r r r |");
        NotePerformances.Set(BeatStartingAt(screen.Score, 0, 0).Notes[0], new NotePerformance(OffsetTicks: 48));
        var model = ModelOf(screen);

        var build = RollChordStamp.BuildChordOn(screen.Score, model, AllItems(model), RollChordStamp.DefaultType);
        AssertDone(screen.Apply(build.Command!));

        var beat = BeatStartingAt(screen.Score, 0, 0);
        Assert.True(beat.Notes.Count > 1, Describe(screen.Score, 0));
        Assert.Equal(Quarter, (int)beat.DisplayDuration);
        Assert.All(Offsets(beat), offset => Assert.Equal(48, offset));
        Assert.Equal(beat.Notes.Count, ModelOf(screen).NotesInBar(0).Count);
    }

    [Fact]
    public void InsertAndDelete_OfNeighbours_LeaveAStrummedChordOneBeatWithItsOffsets()
    {
        var screen = StrummedSong($"{Chord} r 3.6 3.5 | r r r r |", 0);
        var model = ModelOf(screen);

        AssertDone(screen.Apply(RollKeyEdits.Insert(model, Context, Quarter, 76, Quarter).Command!));
        AssertStrummedChordAt(screen.Score, 0, Quarter);

        model = ModelOf(screen);
        var last = model.NotesInBar(0).Single(note => note.Start == 3 * Quarter).Item;
        AssertDone(screen.Apply(RollKeyEdits.Delete(model, [last], Context).Command!));
        AssertStrummedChordAt(screen.Score, 0, Quarter);
    }

    // ----- Re-review: held notes, spans, marks off the grid, split pieces, tied beat effects, sync -----

    [Fact]
    public void KeyUp_OnTheOtherNoteOfTheBeatOfAHeldTie_KeepsTheTie()
    {
        var screen = Screen(HeldTie);
        var model = ModelOf(screen);
        var other = ItemOfString(model, 0, HighString);
        Assert.Equal(53, model.Find(other)!.Pitch);

        AssertDone(screen.Apply(RollKeyEdits.MoveInPitch(model, [other], Context, 1).Command!));

        Assert.Equal("0+960:40,45 960+960:~40,54 1920+960:r 2880+960:r", Describe(screen.Score, 0));
        Assert.Equal(2 * Quarter, ModelOf(screen).NotesInBar(0).Single(note => note.Pitch == 40).WrittenTicks);
    }

    [Fact]
    public void ChangeString_OnTheOtherNoteOfTheBeatOfAHeldTie_KeepsTheTie()
    {
        var screen = Screen(HeldTie);
        var strings = RollStrings.ViewOf(screen.Score.Tracks[0].Staves[0])!;
        var model = ModelOf(screen);

        AssertDone(screen.Apply(RollStrings.ChangeString(model, strings, [ItemOfString(model, 0, HighString)], Context, -1).Command!));

        Assert.Equal("0+960:40,45 960+960:~40,53 1920+960:r 2880+960:r", Describe(screen.Score, 0));
    }

    [Fact]
    public void Insert_OnTheBeatOfAHeldTie_KeepsTheTieAndLeavesItsStringFree()
    {
        var screen = Screen(HeldTie);
        var model = ModelOf(screen);

        AssertDone(screen.Apply(RollKeyEdits.Insert(model, Context, Quarter, 47, Quarter).Command!));

        var beat = BeatStartingAt(screen.Score, 0, Quarter);
        Assert.True(NoteAt(screen.Score, 0, Quarter, 40).IsTieDestination);
        Assert.Equal(1, (int)NoteAt(screen.Score, 0, Quarter, 40).String);
        Assert.Equal(3, beat.Notes.Count);
        Assert.Equal(3, beat.Notes.Select(note => (int)note.String).Distinct().Count());
    }

    [Fact]
    public void KeyUp_OnTheOtherNoteOfAHeldTie_UndoRestoresTheBytes()
    {
        var screen = Screen(HeldTie);
        var model = ModelOf(screen);

        EditTestHelper.AssertUndoRestoresBytes(screen.Score, RollKeyEdits.MoveInPitch(model, [ItemOfString(model, 0, HighString)], Context, 1).Command!);
    }

    [Fact]
    public void Delete_OfTheOtherNoteOfTheSecondBeat_EndsTheFirstBeatAtItsShortestNoteAndCarriesTheHeldOne()
    {
        var screen = Screen(HeldTie);
        var model = ModelOf(screen);

        AssertDone(screen.Apply(RollKeyEdits.Delete(model, [ItemOfString(model, 0, HighString)], Context).Command!));

        Assert.Equal("0+960:40,45 960+960:~40 1920+1920:r", Describe(screen.Score, 0));
        Assert.Null(NotePerformances.Get(NoteAt(screen.Score, 0, 0, 45))?.LengthTicks);
    }

    [Fact]
    public void Delete_OfTheOtherNoteOfTheSecondBeat_UndoRestoresTheBytes()
    {
        var screen = Screen(HeldTie);
        var model = ModelOf(screen);

        EditTestHelper.AssertUndoRestoresBytes(screen.Score, RollKeyEdits.Delete(model, [ItemOfString(model, 0, HighString)], Context).Command!);
    }

    [Fact]
    public void Edit_InABarWithMarksOffTheGrid_Succeeds()
    {
        // Rests, not notes: a bar with untouched notes shorter than a 64th is refused (R1-C10-016).
        var screen = Screen(":128 r r :2 r :4 r :8 r :16 r :32 r :64 r | r r r r |");
        var score = screen.Score;
        Assert.Equal(30, (int)VoiceOf(score, 0).Beats[1].DisplayDuration);
        VoiceOf(score, 0).Beats[1].Lyrics = ["la"];

        var result = screen.Apply(Command([], [NewNote(2 * Quarter, Quarter, SomePitch)]));

        AssertDone(result);
        Assert.Equal(BarTicks, (int)VoiceOf(score, 0).Beats.Sum(beat => beat.DisplayDuration));
    }

    [Fact]
    public void Split_OfAChainThatEndsInASlideOut_PutsTheSlideOutOnlyOnTheLastPiece()
    {
        var screen = Screen(":2 5.6 -.6 | :1 7.6 |");
        var score = screen.Score;
        var last = VoiceOf(score, 0).Beats[1].Notes[0];
        last.SlideOutType = SlideOutType.Shift;
        var model = ModelOf(screen);

        var split = RollOperations.SplitAtGrid(score, model, [model.NotesInBar(0).Single().Item], 1200);
        AssertDone(screen.Apply(split.Command!));

        var slides = VoiceOf(score, 0).Beats.SelectMany(beat => beat.Notes).Where(note => note.SlideOutType != SlideOutType.None).ToList();
        var final = Assert.Single(slides);
        Assert.Same(VoiceOf(score, 0).Beats[^1].Notes[0], final);
    }

    [Fact]
    public void SetLength_OfANoteWithTremoloPicking_KeepsTheTremoloAndVibratoOnTheTiedPieceButNotTheAttack()
    {
        var screen = Screen("3.6 r r r | r r r r |");
        var score = screen.Score;
        var beat = BeatStartingAt(score, 0, 0);
        beat.TremoloSpeed = Duration.Eighth;
        beat.Vibrato = VibratoType.Slight;
        beat.Slap = true;
        var model = ModelOf(screen);

        AssertDone(screen.Apply(RollOperations.SetLength(score, model, [model.NotesInBar(0).Single().Item], 1200).Command!));

        var first = BeatStartingAt(score, 0, 0);
        var tied = BeatStartingAt(score, 0, Quarter);
        Assert.True(tied.Notes[0].IsTieDestination);
        Assert.Equal((Duration.Eighth, VibratoType.Slight, true), (first.TremoloSpeed, first.Vibrato, first.Slap));
        Assert.Equal(Quarter, (int)tied.DisplayStart);
        // The mark is a fixed speed, so the shorter piece has the same one.
        Assert.Equal(1, tied.TremoloPicking?.Marks);
        Assert.Equal((VibratoType.Slight, false), (tied.Vibrato, tied.Slap));
    }

    [Fact]
    public void Sync_ModelAccessWithNoChange_IsCheap()
    {
        string bars = string.Concat(Enumerable.Repeat(":4 r 2.6 3.6 5.6 | ", LongSongBars));
        var screen = Screen(bars);
        using var sync = new RollSync(screen);
        var model = sync.Model;

        // Cheap because nothing is built again: every read gives the same model. The clock would depend on how busy the PC is.
        for (int access = 0; access < 20000; access++)
        {
            Assert.Same(model, sync.Model);
        }
    }
}
