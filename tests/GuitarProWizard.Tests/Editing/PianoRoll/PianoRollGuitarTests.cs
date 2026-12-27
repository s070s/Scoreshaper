using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Music;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using SkiaSharp;
using Note = AlphaTab.Model.Note;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

public class PianoRollGuitarTests
{
    private const int Quarter = 960;
    private const int Eighth = 480;
    private const int LowestString = 1;
    private const int SecondString = 2;
    private const int OpenLowE = 40;
    private const int OpenLowA = 45;
    private const int PitchOfB2 = 47;
    private const int NoStringCanPlay = 20;
    private const int BarTicks = 3840;
    private const string Header = "\\title \"T\" . ";
    private const string DropDTuning = "\\tuning E4 B3 G3 D3 A2 D2 ";
    private const string FiveStringBass = "\\track \"Bass\" \\instrument 33 \\tuning G2 D2 A1 E1 B0 ";

    private static readonly RollKeyContext Context = new(0, 0, 0, false, 240, false);

    private static EditorScreen Screen(string alphaTex) =>
        new(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], []));

    private static EditorScreen Guitar(string bars, string settings = "") => Screen(Header + settings + (bars.StartsWith(':') ? bars : ":4 " + bars));

    private static RollModel ModelOf(EditorScreen screen) => RollModel.Build(screen.Score, 0, 0);

    private static RollStringView ViewOf(EditorScreen screen, int? fretLimit = null) => RollStrings.ViewOf(screen.Score.Tracks[0].Staves[0], fretLimit)!;

    private static SelectedItem Item(int bar, int beat, int stringNumber = LowestString) => new(new BeatPosition(0, 0, bar, 0, beat), stringNumber);

    private static Note NoteOf(Score score, int bar, int beat, int stringNumber) =>
        score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[beat].Notes.Single(note => (int)note.String == stringNumber);

    private static void AssertDone(EditResult result) => Assert.True(result.Success, result.Message);

    // ----- Playable range (FR-Q06, Q08, Q35, BR-GC8, GC24) -----

    [Fact]
    public void StandardTuning_PlayableRangeIsLowestOpenStringToTopFretOfTheHighest()
    {
        var strings = ViewOf(Guitar("0.6 r r r |"));

        Assert.Equal(6, strings.StringCount);
        Assert.Equal(OpenLowE, strings.Low);
        Assert.Equal(64 + 24, strings.High);
        Assert.True(strings.IsPlayable(OpenLowE));
        Assert.False(strings.IsPlayable(OpenLowE - 1));
        Assert.False(strings.IsPlayable(64 + 25));
    }

    [Fact]
    public void CapoAndDropD_RangeIsSoundingPitchAndFretCountLessTheCapo()
    {
        var capo = ViewOf(Guitar("0.6 r r r |", "\\capo 2 "));
        var dropD = ViewOf(Guitar("0.6 r r r |", DropDTuning));
        var both = ViewOf(Guitar("0.6 r r r |", DropDTuning + "\\capo 2 "));

        Assert.Equal(2, capo.Capo);
        Assert.Equal(OpenLowE + 2, capo.Low);
        Assert.Equal(64 + 2 + 22, capo.High);
        Assert.Equal(38, dropD.Low);
        Assert.Equal(38 + 2, both.Low);
        Assert.Equal(22, both.HighestFret);
    }

    [Fact]
    public void FretLimit_CutsTheTopOfTheRangeButNeverGoesAboveTheSongsOwnLimit()
    {
        var screen = Guitar("0.6 r r r |");

        Assert.Equal(64 + 12, ViewOf(screen, 12).High);
        Assert.Equal(64 + 24, ViewOf(screen, 30).High);
    }

    [Fact]
    public void FiveStringBass_RangeReachesTheLowB()
    {
        var screen = Screen(Header + FiveStringBass + ":4 0.5 r r r |");
        var strings = RollStrings.ViewOf(screen.Score.Tracks[0].Staves[0])!;

        Assert.Equal(5, strings.StringCount);
        Assert.Equal(23, strings.Low);
        Assert.Equal(43 + 24, strings.High);
        Assert.True(strings.IsPlayable(23));
        Assert.False(strings.IsPlayable(22));
    }

    [Fact]
    public void ViewOf_ATrackWithoutStringsGivesNothing()
    {
        var screen = Screen(Header + "\\track \"Keys\" \\instrument 0 :4 c4 r r r |");

        Assert.Null(RollStrings.ViewOf(screen.Score.Tracks[0].Staves[0]));
    }

    [Fact]
    public void WhyUnplayable_NamesTheNoteAndSaysWhichEndItIsOn()
    {
        var strings = ViewOf(Guitar("0.6 r r r |"));

        Assert.Equal("", RollStrings.WhyUnplayable(strings, OpenLowE, "E2"));
        string low = RollStrings.WhyUnplayable(strings, NoStringCanPlay, NoteNames.ToName(NoStringCanPlay));
        Assert.Contains(NoteNames.ToName(NoStringCanPlay), low);
        Assert.Contains("lower than the lowest string", low);
        Assert.Contains("higher than fret 24", RollStrings.WhyUnplayable(strings, 100, "E7"));
    }

    // ----- Harmonics: move, paste (SS-QB5-C11-B01) -----

    private const string PitchChangedNotice = "1 harmonic became a plain note, because its pitch changed.";
    private const string OtherPlaceNotice = "1 harmonic became a plain note, because it does not ring from the same fret here.";

    private static EditorScreen WithHarmonic(int fret, HarmonicType kind, double value, string bars = " r r r | r r r r |")
    {
        var screen = Guitar($"{fret}.6{bars}");
        var note = NoteOf(screen.Score, 0, 0, LowestString);
        note.HarmonicType = kind;
        note.HarmonicValue = value;
        return screen;
    }

    private static RollNote FirstNote(Score score, int track = 0) => RollModel.Build(score, track, 0).NotesInBar(0)[0];

    private static string Harmonic(Note note) => $"{note.String}/{note.Fret}/{note.HarmonicType}/{note.HarmonicValue}";

    [Theory]
    [InlineData(12, HarmonicType.Natural, 12)]
    [InlineData(7, HarmonicType.Natural, 7)]
    [InlineData(5, HarmonicType.Natural, 5)]
    [InlineData(5, HarmonicType.Pinch, 12)]
    public void Move_AHarmonicToAnotherPitchIsAPlainNoteThereAndSaysSo(int fret, HarmonicType kind, double value)
    {
        foreach (int semitones in new[] { 1, -1, 12, -12 })
        {
            var screen = WithHarmonic(fret, kind, value);
            var note = FirstNote(screen.Score);
            var edit = RollKeyEdits.MoveInPitch(ModelOf(screen), [note.Item], Context, semitones);
            var command = Assert.IsType<RollChangeCommand>(edit.Command);
            EditTestHelper.AssertUndoRestoresBytes(screen.Score, command);

            AssertDone(screen.Apply(command));

            var moved = FirstNote(screen.Score);
            Assert.Equal(note.Pitch + semitones, moved.Pitch);
            Assert.False(moved.IsHarmonic);
            Assert.Equal(PitchChangedNotice, command.Notice);
        }
    }

    [Fact]
    public void Move_AHarmonicInTimeStaysAHarmonicWithoutANotice()
    {
        var screen = WithHarmonic(7, HarmonicType.Natural, 7);
        var edit = RollKeyEdits.MoveInTime(ModelOf(screen), [FirstNote(screen.Score).Item], Context, 1, byBeat: true);
        var command = Assert.IsType<RollChangeCommand>(edit.Command);

        AssertDone(screen.Apply(command));

        Assert.Equal("1/7/Natural/7", Harmonic(NoteOf(screen.Score, 0, 1, LowestString)));
        Assert.Equal("", command.Notice);
    }

    [Theory]
    [InlineData(12, HarmonicType.Natural, 12, false)]
    [InlineData(7, HarmonicType.Natural, 7, false)]
    [InlineData(5, HarmonicType.Natural, 5, true)]
    [InlineData(5, HarmonicType.Artificial, 12, false)]
    [InlineData(5, HarmonicType.Pinch, 12, true)]
    [InlineData(5, HarmonicType.Tap, 12, false)]
    public void Paste_AHarmonicKeepsStringFretAndMarkOnTheSameTuning(int fret, HarmonicType kind, double value, bool isCut)
    {
        var screen = WithHarmonic(fret, kind, value);
        var note = FirstNote(screen.Score);
        var copied = RollOperations.Copy(screen.Score, ModelOf(screen), [note.Item]);
        if (isCut)
        {
            AssertDone(screen.Apply(RollKeyEdits.Delete(ModelOf(screen), [note.Item], Context).Command!));
        }

        var command = RollOperations.PasteAt(ModelOf(screen), copied, BarTicks).Command!;
        EditTestHelper.AssertUndoRestoresBytes(screen.Score, command);

        AssertDone(screen.Apply(command));

        Assert.Equal($"1/{fret}/{kind}/{value}", Harmonic(NoteOf(screen.Score, 1, 0, LowestString)));
        Assert.Equal("", command.Notice);
    }

    private static EditorScreen TwoGuitars(string secondTuning)
    {
        var screen = Screen(Header + "\\track \"A\" :4 7.6 r r r | \\track \"B\" " + secondTuning + ":4 r r r r |");
        var note = NoteOf(screen.Score, 0, 0, LowestString);
        note.HarmonicType = HarmonicType.Natural;
        note.HarmonicValue = 7;
        return screen;
    }

    [Theory]
    [InlineData("", "Natural", "")]
    [InlineData(DropDTuning, "None", "Track 2: " + OtherPlaceNotice)]
    public void CopyToTracks_AHarmonicStaysOnTheSameTuningAndSaysWhenItCannot(string secondTuning, string kind, string notice)
    {
        var screen = TwoGuitars(secondTuning);
        var note = FirstNote(screen.Score);
        var command = RollOperations.CopyToTracks(screen.Score, ModelOf(screen), [note.Item], [1]).Command!;
        EditTestHelper.AssertUndoRestoresBytes(screen.Score, command);

        var result = screen.Apply(command);

        AssertDone(result);
        Assert.Equal(notice, result.Message);
        var copy = FirstNote(screen.Score, 1);
        Assert.Equal(note.Pitch, copy.Pitch);
        Assert.Equal(kind, screen.Score.Tracks[1].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0].HarmonicType.ToString());
    }

    [Fact]
    public void Paste_AHarmonicOnAnotherTuningKeepsThePitchAndSaysItBecameAPlainNote()
    {
        var screen = TwoGuitars(DropDTuning);
        var note = FirstNote(screen.Score);
        var copied = RollOperations.Copy(screen.Score, ModelOf(screen), [note.Item]);
        var command = RollOperations.PasteAt(RollModel.Build(screen.Score, 1, 0), copied, 0).Command!;

        AssertDone(screen.Apply(command));

        var pasted = FirstNote(screen.Score, 1);
        Assert.Equal(note.Pitch, pasted.Pitch);
        Assert.False(pasted.IsHarmonic);
        Assert.Equal(OtherPlaceNotice, command.Notice);
    }

    // ----- Labels (FR-Q01) -----

    [Fact]
    public void StringNumbers_AreShownAsGuitarProCountsThem()
    {
        var screen = Guitar("2.4 r r r |");
        var note = ModelOf(screen).NotesInBar(0)[0];
        var strings = ViewOf(screen);

        Assert.Equal("4", RollStrings.StringText(note.StringNumber!.Value, strings));
        Assert.Equal("3", RollStrings.StringText(note.StringNumber!.Value, null));
    }

    // ----- Change string (FR-Q03, Q06, Q07, BR-GC3, GC4) -----

    [Fact]
    public void ChangeString_KeepsThePitchMovesTheStringAndIsOneExactUndoStep()
    {
        var screen = Guitar("5.6 r r r |");
        var edit = RollStrings.ChangeString(ModelOf(screen), ViewOf(screen), [Item(0, 0)], Context, 1);
        Assert.NotNull(edit.Command);
        var before = EditTestHelper.SavedContent(screen.Score);

        AssertDone(screen.Apply(edit.Command!));

        var note = NoteOf(screen.Score, 0, 0, SecondString);
        Assert.Equal(OpenLowA, (int)note.RealValue);
        Assert.Equal(0, (int)note.Fret);
        AssertDone(screen.Undo());
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void ChangeString_RedoRepeatsApplyAndTheSavedGpFileKeepsStringAndFret()
    {
        var redoScreen = Guitar("5.6 r r r |");
        var redoEdit = RollStrings.ChangeString(ModelOf(redoScreen), ViewOf(redoScreen), [Item(0, 0)], Context, 1);
        EditTestHelper.AssertRedoRepeatsApply(redoScreen.Score, redoEdit.Command!);

        var saveScreen = Guitar("5.6 r r r |");
        var saveEdit = RollStrings.ChangeString(ModelOf(saveScreen), ViewOf(saveScreen), [Item(0, 0)], Context, 1);
        EditTestHelper.AssertSavedAs(saveScreen.Score, saveEdit.Command!, Header + ":4 0.5 r r r |");
        var midiScreen = Guitar("5.6 r r r |");
        EditTestHelper.AssertSavesAsMidi(midiScreen.Score, RollStrings.ChangeString(ModelOf(midiScreen), ViewOf(midiScreen), [Item(0, 0)], Context, 1).Command!);
    }

    [Fact]
    public void ChangeString_ANoteNoOtherStringCanPlayIsRefusedWithItsName()
    {
        var screen = Guitar("0.6 r r r |");

        var edit = RollStrings.ChangeString(ModelOf(screen), ViewOf(screen), [Item(0, 0)], Context, 1);

        Assert.Null(edit.Command);
        Assert.Contains(NoteNames.ToName(OpenLowE), edit.Message);
    }

    [Fact]
    public void ChangeString_ToTheStringAnotherNoteOfTheChordUsesIsRefused()
    {
        var screen = Guitar("(0.6 0.5) r r r |");
        var before = EditTestHelper.SavedContent(screen.Score);

        var edit = RollStrings.ChangeString(ModelOf(screen), ViewOf(screen), [Item(0, 0, SecondString)], Context, -1);

        Assert.Null(edit.Command);
        Assert.Contains("already has a note", edit.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void ChangeString_AHarmonicIsRefusedBecauseItSoundsFromItsString()
    {
        var screen = Guitar("12.6{nh} r r r |");

        var edit = RollStrings.ChangeString(ModelOf(screen), ViewOf(screen), [Item(0, 0)], Context, 1);

        Assert.Null(edit.Command);
        Assert.Contains("harmonic", edit.Message);
    }

    [Fact]
    public void MoveToString_AStringThatCannotPlayThePitchIsRefused()
    {
        var screen = Guitar("0.6 r r r |");

        var edit = RollStrings.MoveToString(ModelOf(screen), ViewOf(screen), [Item(0, 0)], Context, 3);

        Assert.Null(edit.Command);
        Assert.Contains("cannot play", edit.Message);
    }

    [Fact]
    public void AChordWithMoreNotesThanStringsIsRefusedAndTheExtraNoteIsNamed()
    {
        var screen = Guitar("(0.1 0.2 0.3 0.4 0.5 0.6) r r r |");
        var before = EditTestHelper.SavedContent(screen.Score);
        var extra = new RollNoteChange(0, Quarter, Quarter, 52);

        var result = screen.Apply(new RollChangeCommand(0, 0, 0, [], [extra], "Add note"));

        Assert.False(result.Success);
        Assert.Contains(NoteNames.ToName(52), result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void ANewNoteNoStringCanPlayIsRefusedAndNamed()
    {
        var screen = Guitar("0.6 r r r |");

        var result = screen.Apply(new RollChangeCommand(0, 0, 0, [], [new RollNoteChange(Quarter, Quarter, Quarter, NoStringCanPlay)], "Add note"));

        Assert.False(result.Success);
        Assert.Contains(NoteNames.ToName(NoStringCanPlay), result.Message);
    }

    // ----- Type a fret (FR-Q04) -----

    [Fact]
    public void SetFret_KeepsTheStringAndChangesThePitchInOneUndoStep()
    {
        var screen = Guitar("0.6 r r r |");
        var edit = RollStrings.SetFret(ModelOf(screen), ViewOf(screen), [Item(0, 0)], Context, 3);
        var before = EditTestHelper.SavedContent(screen.Score);

        AssertDone(screen.Apply(edit.Command!));

        var note = NoteOf(screen.Score, 0, 0, LowestString);
        Assert.Equal(3, (int)note.Fret);
        Assert.Equal(OpenLowE + 3, (int)note.RealValue);
        AssertDone(screen.Undo());
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void SetFret_BeyondTheFretLimitUsesTheLimitAndSaysSo_AndTheSameFretIsRefused()
    {
        var screen = Guitar("0.6 r r r |");
        var strings = ViewOf(screen, 12);

        var beyond = RollStrings.SetFret(ModelOf(screen), strings, [Item(0, 0)], Context, 20);
        var same = RollStrings.SetFret(ModelOf(screen), strings, [Item(0, 0)], Context, 0);

        Assert.NotNull(beyond.Command);
        Assert.Contains("fret 12 was used", beyond.Message);
        AssertDone(screen.Apply(beyond.Command!));
        Assert.Equal(12, (int)NoteOf(screen.Score, 0, 0, LowestString).Fret);
        Assert.Null(same.Command);
    }

    // ----- Techniques (FR-Q09 to Q14, Q33, BR-GB46) -----

    [Fact]
    public void Move_AHammerOnAndASlideStayWhenTheNoteAfterIsStillOnTheirString()
    {
        foreach (string mark in new[] { "{h}", "{ss}" })
        {
            var screen = Guitar($"5.6{mark} 7.6 r r |");
            var command = new RollChangeCommand(0, 0, 0, [Item(0, 0)], [new RollNoteChange(Eighth, Eighth, Eighth, OpenLowA, Item(0, 0))], "Move");

            AssertDone(screen.Apply(command));

            var note = ModelOf(screen).NotesInBar(0).First(found => found.Pitch == OpenLowA);
            Assert.Equal("", command.Notice);
            Assert.True(mark == "{h}" ? note.IsHammerPullOrigin : note.SlideOut == SlideOutType.Shift, mark);
        }
    }

    [Fact]
    public void Move_ToAnotherStringDropsTheHammerOnWithAOneLineNote_AndUndoBringsItBack()
    {
        var screen = Guitar("5.6{h} 7.6 r r |");
        var before = EditTestHelper.SavedContent(screen.Score);
        var edit = RollStrings.MoveToString(ModelOf(screen), ViewOf(screen), [Item(0, 0)], Context, SecondString);

        AssertDone(screen.Apply(edit.Command!));

        Assert.StartsWith("Dropped 1 slide or hammer-on that lost its next note.", ((RollChangeCommand)edit.Command!).Notice);
        Assert.DoesNotContain('\n', ((RollChangeCommand)edit.Command!).Notice);
        Assert.False(ModelOf(screen).NotesInBar(0).First(note => note.Start == 0).IsHammerPullOrigin);
        AssertDone(screen.Undo());
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        Assert.True(ModelOf(screen).NotesInBar(0).First(note => note.Start == 0).IsHammerPullOrigin);
    }

    [Fact]
    public void Move_TheNoteAfterAwayDropsTheSlideThatLedToIt()
    {
        var screen = Guitar("5.6{ss} 7.6 r r |");
        var edit = RollStrings.MoveToString(ModelOf(screen), ViewOf(screen), [Item(0, 1)], Context, SecondString);

        AssertDone(screen.Apply(edit.Command!));

        Assert.Contains("1 slide", ((RollChangeCommand)edit.Command!).Notice);
        Assert.Equal(SlideOutType.None, ModelOf(screen).NotesInBar(0).First(note => note.Start == 0).SlideOut);
    }

    [Fact]
    public void Copy_KeepsPalmMuteAndLetRing()
    {
        var screen = Guitar("5.6{pm} 7.6{lr} r r |");
        var model = ModelOf(screen);
        var copies = new[] { Item(0, 0), Item(0, 1) }
            .Select(item => model.Find(item)!)
            .Select(note => new RollNoteChange(note.Start + (2 * Quarter), note.WrittenTicks, note.SoundTicks, note.Pitch, note.Item))
            .ToList();

        AssertDone(screen.Apply(new RollChangeCommand(0, 0, 0, [], copies, "Copy")));

        var notes = ModelOf(screen).NotesInBar(0);
        Assert.True(notes.Single(note => note.Start == 2 * Quarter).IsPalmMute);
        Assert.True(notes.Single(note => note.Start == 3 * Quarter).IsLetRing);
    }

    [Fact]
    public void LetRing_IsDrawnToWhereItStopsAndPalmMuteAsWritten()
    {
        var screen = Guitar("0.6{lr} r r r | 0.6{pm} 3.6 r r |");

        var notes = ModelOf(screen);

        var ringing = notes.NotesInBar(0).Single();
        Assert.Equal(Quarter, ringing.SoundTicks);
        Assert.Equal(BarTicks, ringing.RingTicks);
        var muted = notes.NotesInBar(1)[0];
        Assert.True(muted.IsPalmMute);
        Assert.Equal(0, muted.RingTicks);
    }

    [Fact]
    public void LetRing_StopsWhereTheNextNoteOnItsStringStarts()
    {
        var screen = Guitar("0.6{lr} r r r | r 3.6 r r |");

        Assert.Equal(BarTicks + Quarter, ModelOf(screen).NotesInBar(0).Single().RingTicks);
    }

    [Theory]
    [InlineData(RollTechnique.PalmMute)]
    [InlineData(RollTechnique.LetRing)]
    [InlineData(RollTechnique.DeadNote)]
    [InlineData(RollTechnique.HammerOnPullOff)]
    public void TechniqueCommand_SetsAndRemovesWithOneExactUndoStepAndSavesAsGpAndMidi(RollTechnique technique)
    {
        var on = Guitar("5.6 7.6 r r |");
        EditTestHelper.AssertUndoRestoresBytes(on.Score, new RollTechniqueCommand([Item(0, 0)], technique, true));
        EditTestHelper.AssertRedoRepeatsApply(Guitar("5.6 7.6 r r |").Score, new RollTechniqueCommand([Item(0, 0)], technique, true));
        EditTestHelper.AssertSavesAsMidi(Guitar("5.6 7.6 r r |").Score, new RollTechniqueCommand([Item(0, 0)], technique, true));

        var screen = Guitar("5.6 7.6 r r |");
        AssertDone(screen.Apply(new RollTechniqueCommand([Item(0, 0)], technique, true)));
        var note = ModelOf(screen).NotesInBar(0)[0];
        Assert.True(technique switch
        {
            RollTechnique.PalmMute => note.IsPalmMute,
            RollTechnique.LetRing => note.IsLetRing,
            RollTechnique.DeadNote => note.IsDead,
            _ => note.IsHammerPullOrigin,
        });
        AssertDone(screen.Apply(new RollTechniqueCommand([Item(0, 0)], technique, false)));
        var removed = ModelOf(screen).NotesInBar(0)[0];
        Assert.False(removed.IsPalmMute || removed.IsLetRing || removed.IsDead || removed.IsHammerPullOrigin);
    }

    [Fact]
    public void HammerOn_WithoutANoteAfterOnItsStringIsRefused()
    {
        var screen = Guitar("5.6 r r r |");

        var result = screen.Apply(new RollTechniqueCommand([Item(0, 0)], RollTechnique.HammerOnPullOff, true));

        Assert.False(result.Success);
        Assert.Contains("with no next note on the same string to hammer on or pull off to", result.Message, StringComparison.Ordinal);
        Assert.Contains("Write the note it goes to after it on the same string.", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Dead_SurvivesAMoveInTimeAndStaysDead()
    {
        var screen = Guitar("5.6{x} r r r |");
        var from = Item(0, 0);

        AssertDone(screen.Apply(new RollChangeCommand(0, 0, 0, [from], [new RollNoteChange(Quarter, Quarter, Quarter, OpenLowA, from)], "Move")));

        Assert.True(ModelOf(screen).NotesInBar(0).Single().IsDead);
    }

    // ----- Ties (FR-Q29, Q30) -----

    [Fact]
    public void Tie_JoinsTheNoteToTheSamePitchRightAfterIt_AndUntieBreaksTheChain()
    {
        var screen = Guitar("5.6 5.6 r r |");
        var tie = RollTies.TieToNext(screen.Score, ModelOf(screen), [Item(0, 0)]);
        AssertDone(screen.Apply(tie.Command!));

        var tied = ModelOf(screen).NotesInBar(0).Single();
        Assert.True(tied.IsTiedChain);
        Assert.Equal(2 * Quarter, tied.WrittenTicks);

        var untie = RollTies.Untie(screen.Score, ModelOf(screen), [tied.Item]);
        AssertDone(screen.Apply(untie.Command!));
        Assert.Equal(2, ModelOf(screen).NotesInBar(0).Count);
        Assert.All(ModelOf(screen).NotesInBar(0), note => Assert.False(note.IsTiedChain));
    }

    [Fact]
    public void Untie_OfTheSelectedSecondNoteOfATie_FindsTheChainThroughItsFirstNote()
    {
        var screen = Guitar("5.6 5.6 r r |");
        AssertDone(screen.Apply(RollTies.TieToNext(screen.Score, ModelOf(screen), [Item(0, 0)]).Command!));

        var untie = RollTies.Untie(screen.Score, ModelOf(screen), [Item(0, 1)]);

        AssertDone(screen.Apply(untie.Command!));
        Assert.All(ModelOf(screen).NotesInBar(0), note => Assert.False(note.IsTiedChain));
    }

    [Fact]
    public void Tie_WithNoSamePitchRightAfterIsRefused_AndUntieOfAPlainNoteToo()
    {
        var screen = Guitar("5.6 7.6 r r |");

        Assert.Null(RollTies.TieToNext(screen.Score, ModelOf(screen), [Item(0, 0)]).Command);
        Assert.Contains("not tied", RollTies.Untie(screen.Score, ModelOf(screen), [Item(0, 0)]).Message);
    }

    // ----- Painting (FR-Q01, Q05, Q06, Q07) -----

    private static (EditorScreen Screen, RollModel Model, RollViewport View) Open(string bars, string settings = "")
    {
        var screen = Guitar(bars, settings);
        var model = ModelOf(screen);
        var view = new RollViewport { Width = 848, Height = 424 };
        view.FitTo([.. Enumerable.Range(0, model.Time.BarCount).SelectMany(model.NotesInBar)], model.Time);
        return (screen, model, view);
    }

    private static SKBitmap Render(EditorScreen screen, RollModel model, RollViewport view) =>
        RollPainter.Render(new RollPaintInput(model, view, RollColours.Light, new HashSet<SelectedItem>(), 0, RollRulerMarks.None, false, null, null, null, null,
            RollStrings.ViewOf(screen.Score.Tracks[0].Staves[0])));

    private static int DarkPixels(SKBitmap bitmap, int left, int top, int width, int height)
    {
        int count = 0;
        for (int x = left; x < left + width; x++)
        {
            for (int y = top; y < top + height; y++)
            {
                var pixel = bitmap.GetPixel(x, y);
                count += pixel.Red < 60 && pixel.Green < 60 && pixel.Blue < 60 ? 1 : 0;
            }
        }

        return count;
    }

    [Fact]
    public void Paint_ANoteShowsItsFretLabelWhenRowsAreTallEnoughAndNotWhenTheyAreSmall()
    {
        var (screen, model, view) = Open("12.6 r r r |");
        var note = model.NotesInBar(0)[0];
        int left = (int)view.XOf(note.Start) + 2;

        view.RowHeight = 20;
        int top = (int)view.YOf(note.Pitch) + 3;
        using var tall = Render(screen, model, view);
        Assert.True(DarkPixels(tall, left, top, 24, 14) > 3, "Expected the fret label inside the note.");

        view.RowHeight = 8;
        top = (int)view.YOf(note.Pitch) + 1;
        using var small = Render(screen, model, view);
        Assert.Equal(0, DarkPixels(small, left, top, 24, 6));
    }

    [Fact]
    public void Paint_RowsBelowTheLowestStringAreShadedAndPlayableRowsAreNot()
    {
        var (screen, model, view) = Open("0.6 r r r |");
        view.RowHeight = 14;
        view.CenterOn(0, OpenLowE);
        using var bitmap = Render(screen, model, view);
        int x = (int)view.Width - 6;

        var belowLowest = bitmap.GetPixel(x, (int)(view.YOf(36) + (view.RowHeight / 2)));
        var playable = bitmap.GetPixel(x, (int)(view.YOf(41) + (view.RowHeight / 2)));

        Assert.Equal(RollColours.Light.Sheet, playable);
        Assert.NotEqual(RollColours.Light.Sheet, belowLowest);
        Assert.True(belowLowest.Red < playable.Red - 20, $"Shaded row was {belowLowest}.");
    }

    [Fact]
    public void Paint_TheKeyColumnMarksTheOpenStringsWithADot()
    {
        var (screen, model, view) = Open("0.6 r r r |");
        view.RowHeight = 14;
        view.CenterOn(0, OpenLowE);
        using var bitmap = Render(screen, model, view);

        var onOpenString = bitmap.GetPixel(8, (int)(view.YOf(OpenLowE) + (view.RowHeight / 2)));
        var onOtherRow = bitmap.GetPixel(8, (int)(view.YOf(41) + (view.RowHeight / 2)));

        Assert.NotEqual(onOtherRow, onOpenString);
    }

    [Fact]
    public void Paint_ALetRingNoteIsDrawnOnPastItsWrittenEnd()
    {
        var (screen, model, view) = Open("0.6{lr} r r r | 0.5 r r r |");
        view.RowHeight = 20;
        var note = model.NotesInBar(0)[0];
        using var bitmap = Render(screen, model, view);

        int middle = (int)(view.YOf(note.Pitch) + (view.RowHeight / 2));
        var inTail = bitmap.GetPixel((int)view.XOf(note.Start + (2 * Quarter)), middle);
        var afterTail = bitmap.GetPixel((int)view.XOf(note.Start + note.RingTicks) + 8, middle);

        Assert.NotEqual(RollColours.Light.Sheet, inTail);
        Assert.Equal(RollColours.Light.Sheet, afterTail);
    }

    [Fact]
    public void MoveToTrack_AHarmonicOnAnotherTuningSaysItBecameAPlainNote()
    {
        var screen = TwoGuitars(DropDTuning);
        var note = FirstNote(screen.Score);
        var command = RollOperations.MoveToTrack(screen.Score, ModelOf(screen), [note.Item], 1).Command!;
        EditTestHelper.AssertUndoRestoresBytes(screen.Score, command);

        var result = screen.Apply(command);

        AssertDone(result);
        Assert.Equal("Track 2: " + OtherPlaceNotice, result.Message);
    }

    // ----- Marks on a tied chain -----

    private const string ChainOfTwo = "5.6 -.6 r r |";
    private const string ChainOfThree = "5.6 -.6 -.6 r |";

    private static List<Note> Chain(Score score, int length) => [.. Enumerable.Range(0, length).Select(beat => NoteOf(score, 0, beat, LowestString))];

    private static void Mark(Note note, RollTechnique technique)
    {
        note.IsPalmMute = technique == RollTechnique.PalmMute;
        note.IsLetRing = technique == RollTechnique.LetRing;
        note.IsDead = technique == RollTechnique.DeadNote;
    }

    private static bool IsMarked(Note note, RollTechnique technique) => technique switch
    {
        RollTechnique.PalmMute => note.IsPalmMute,
        RollTechnique.LetRing => note.IsLetRing,
        _ => note.IsDead,
    };

    [Theory]
    [InlineData(RollTechnique.PalmMute, 2, 0)]
    [InlineData(RollTechnique.PalmMute, 2, 1)]
    [InlineData(RollTechnique.LetRing, 3, 0)]
    [InlineData(RollTechnique.LetRing, 3, 1)]
    [InlineData(RollTechnique.DeadNote, 2, 1)]
    // An x on the first part alone is no state a song can be in: its held parts take the x.
    [InlineData(RollTechnique.DeadNote, 3, 1)]
    public void Technique_OnATiedNoteIsSetAndTakenOffOnEveryPart(RollTechnique technique, int length, int pressedPart)
    {
        var screen = Guitar(length == 2 ? ChainOfTwo : ChainOfThree);
        Mark(Chain(screen.Score, length)[pressedPart], technique); // only one part has the mark
        var pressed = Item(0, pressedPart);
        var on = new RollTechniqueCommand([pressed], technique, isOn: true);
        EditTestHelper.AssertUndoRestoresBytes(screen.Score, on);

        AssertDone(screen.Apply(on));
        Assert.All(Chain(screen.Score, length), note => Assert.True(IsMarked(note, technique)));

        var off = new RollTechniqueCommand([pressed], technique, isOn: false);
        EditTestHelper.AssertUndoRestoresBytes(screen.Score, off);
        AssertDone(screen.Apply(off));
        Assert.All(Chain(screen.Score, length), note => Assert.False(IsMarked(note, technique)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void PalmMuteKey_OnATiedNoteTogglesTheWholeChain(int selectedPart)
    {
        var screen = Guitar(ChainOfTwo);
        Chain(screen.Score, 2)[0].IsPalmMute = true;
        screen.Selection.Combine(screen.Score, [Item(0, selectedPart)], SelectionCombine.Add);

        AssertDone(RollGuitarTools.PalmMute(screen, ToolValues.Defaults([])));
        Assert.All(Chain(screen.Score, 2), note => Assert.True(note.IsPalmMute));

        AssertDone(RollGuitarTools.PalmMute(screen, ToolValues.Defaults([])));
        Assert.All(Chain(screen.Score, 2), note => Assert.False(note.IsPalmMute));
    }

    [Fact]
    public void PalmMuteTakenOff_TheTiedNoteSoundsItsFullLength()
    {
        var screen = Guitar(ChainOfTwo);
        var plain = MidiNoteLengths(screen.Score);
        AssertDone(screen.Apply(new RollTechniqueCommand([Item(0, 0)], RollTechnique.PalmMute, isOn: true)));
        Assert.NotEqual(plain, MidiNoteLengths(screen.Score));

        AssertDone(screen.Apply(new RollTechniqueCommand([Item(0, 0)], RollTechnique.PalmMute, isOn: false)));

        Assert.Equal(plain, MidiNoteLengths(screen.Score));
    }

    private static List<long> MidiNoteLengths(Score score) =>
        [.. MidiFile.Read(new MemoryStream(GuitarProWizard.Core.Export.MidiWriter.ToBytes(score))).GetNotes().OrderBy(note => note.Time).Select(note => note.Length)];

    // ----- Bends on cut notes -----

    private static Note Bent(params (int Offset, int Value)[] points)
    {
        var note = new Note { BendType = BendType.Custom };
        note.BendPoints = points.Select(point => new BendPoint(point.Offset, point.Value)).ToList();
        return note;
    }

    private static string BendOf(Note note) => string.Join(" ", (note.BendPoints ?? []).Select(point => $"{point.Offset}:{point.Value}"));

    [Theory]
    [InlineData(960, 960, "0:4 60:4")] // the later half of a held full bend
    [InlineData(0, 960, "0:0 30:4 60:4")]
    public void CutBend_GivesEachPartOfAHeldBendItsHeight(int from, int ticks, string expected)
    {
        var note = Bent((0, 0), (15, 4), (60, 4));

        RollCurves.CutBend(note, ticks, 1920, from);

        Assert.Equal(expected, BendOf(note));
    }

    [Theory]
    [InlineData(0, 480, "0:0 60:2")]
    [InlineData(480, 1440, "0:2 20:4 60:0")]
    [InlineData(1440, 480, "0:2 60:0")]
    public void CutBend_CutsABendWithReleaseBeforeAndAfterItsTop(int from, int ticks, string expected)
    {
        var note = Bent((0, 0), (30, 4), (60, 0));

        RollCurves.CutBend(note, ticks, 1920, from);

        Assert.Equal(expected, BendOf(note));
    }

    [Fact]
    public void Split_AHeldBendIsBentFromTheStartOnEveryLaterPiece()
    {
        var screen = Guitar(":1 5.6 |");
        var whole = NoteOf(screen.Score, 0, 0, LowestString);
        whole.BendType = BendType.Bend;
        whole.BendPoints = [new BendPoint(0, 0), new BendPoint(15, 4), new BendPoint(60, 4)];
        var model = ModelOf(screen);
        var command = RollOperations.SplitAtGrid(screen.Score, model, [model.NotesInBar(0)[0].Item], Quarter).Command!;
        EditTestHelper.AssertUndoRestoresBytes(screen.Score, command);

        AssertDone(screen.Apply(command));

        var pieces = Enumerable.Range(0, 4).Select(beat => NoteOf(screen.Score, 0, beat, LowestString)).ToList();
        Assert.Equal("0:0 60:4", BendOf(pieces[0]));
        Assert.All(pieces.Skip(1), piece => Assert.Equal("0:4 60:4", BendOf(piece)));
    }

    // ----- Tie to next in uneven groups (R5-F01-005) -----

    [Fact]
    public void TieToNext_TiesEveryNeighbourPairOfA7In4AndA9In8Group()
    {
        string seven = string.Concat(Enumerable.Repeat("0.6{tu 7} ", 7));
        string nine = string.Concat(Enumerable.Repeat("0.6{tu 9} ", 9));
        var screen = Guitar($":16 {seven}{nine}:4 r |");
        var notes = RollKeyEdits.EditedNotes(ModelOf(screen)).OrderBy(note => note.Start).ToList();
        Assert.Equal(16, notes.Count);

        var refused = Enumerable.Range(0, notes.Count - 1)
            .Where(index => RollTies.TieToNext(screen.Score, ModelOf(screen), [notes[index].Item]).Command is null);

        Assert.Empty(refused);
    }

    [Fact]
    public void TieToNext_DoesNotReachANoteA64thLater()
    {
        var screen = Guitar(":16 0.6 r.64 0.6.16 r.64 r.8 r.4 r.4 |");

        var edit = RollTies.TieToNext(screen.Score, ModelOf(screen), [Item(0, 0)]);

        Assert.Null(edit.Command);
    }

    // ----- Tie to next with both notes selected (R6-G15-001) -----

    [Theory]
    [InlineData("5.6 5.6 r r |", 2)]
    [InlineData("5.6 5.6 5.6 r |", 2)]
    [InlineData("5.6 5.6 5.6 r |", 3)]
    public void TieToNext_WithTheNotesToTieSelected_TiesOnlyThose(string bars, int selected)
    {
        var screen = Guitar(bars);
        var notes = ModelOf(screen).NotesInBar(0).OrderBy(note => note.Start).ToList();
        int count = notes.Count;

        var tie = RollTies.TieToNext(screen.Score, ModelOf(screen), notes.Take(selected).Select(note => note.Item).ToList());

        AssertDone(screen.Apply(tie.Command!));
        var after = ModelOf(screen).NotesInBar(0).OrderBy(note => note.Start).ToList();
        Assert.Equal(selected * Quarter, after[0].WrittenTicks);
        Assert.Equal(count - selected + 1, after.Count);
    }

    [Fact]
    public void TieToNext_WithSelectedNotesThatAreNoNeighbours_IsRefused()
    {
        var screen = Guitar("5.6 5.6 5.6 r |");
        var notes = ModelOf(screen).NotesInBar(0).OrderBy(note => note.Start).ToList();

        var tie = RollTies.TieToNext(screen.Score, ModelOf(screen), [notes[0].Item, notes[2].Item]);

        Assert.Null(tie.Command);
        Assert.Contains("no note of the same pitch right after it", tie.Message);
    }

    // ----- Why a drawn note cannot be played (SS-QB9-C10-C07) -----

    private const string FullChord = ":4 (0.1 0.2 0.3 0.4 0.5 0.6) r r r |";

    private static EditResult Draw(EditorScreen screen, int pitch) =>
        screen.Apply(new RollChangeCommand(0, 0, 0, [], [new RollNoteChange(0, Quarter, Quarter, pitch)], "Add note"));

    private static string Advice => SkipRules.FixFor(SkipReason.NoPlayablePlace);

    [Fact]
    public void DrawingBelowTheLowestString_NamesTheNoteTheBarAndTheString()
    {
        var result = Draw(Guitar("r r r r |"), 36);

        Assert.False(result.Success);
        Assert.Equal($"The note C2 in bar 1 is lower than the lowest string of this track (E2). {Advice}", result.Message);
    }

    [Fact]
    public void DrawingAboveTheTopFret_NamesTheHighestString()
    {
        var result = Draw(Guitar("r r r r |"), 100);

        Assert.False(result.Success);
        Assert.Equal($"The note E7 in bar 1 is higher than fret 24 of the highest string (E6). {Advice}", result.Message);
    }

    [Fact]
    public void ASeventhNoteOfAChord_StillSaysThereIsNoFreeString()
    {
        var result = Draw(Screen(Header + FullChord), 57);

        Assert.False(result.Success);
        Assert.Equal($"The note A3 in bar 1 cannot be played on a free string of this track. {Advice}", result.Message);
    }

    [Fact]
    public void APianoPartOnStrings_GetsNoGuitarAdvice()
    {
        var result = Draw(Screen(Header + "\\track \"Piano\" \\instrument 0 \\tuning E4 B3 G3 D3 A2 E2 :4 r r r r |"), 36);

        Assert.False(result.Success);
        Assert.Equal(StrungKeyboard, result.Message);
    }

    [Fact]
    public void ASynthPartOnStrings_GetsNoGuitarAdvice()
    {
        var result = Draw(Screen(Header + "\\track \"Lead\" \\instrument 80 \\tuning E4 B3 G3 D3 A2 E2 :4 r r r r |"), 36);

        Assert.False(result.Success);
        Assert.Equal(StrungKeyboard, result.Message);
    }

    private const string StrungKeyboard = "The note C2 in bar 1 does not fit: this Guitar Pro track is stored on guitar strings. "
        + "Add a track with the same sound and paste its bars there; that track takes every note. For a keyboard, Double staff is the shorter way.";

    // ----- A note above the top fret that the song has -----

    private const int AboveTheTopFret = 91;
    private const int ThirdFretOnA = 48;

    private static (string Problem, int ReadCount) PlanWithChange(Func<PlacedNote, PlacedNote> change)
    {
        var score = TestSongs.FromAlphaTex(Header + ":4 27.1 3.5 r r |");
        var read = VoiceLayout.Read(score, 0, 0, 0, 0, 0).Notes.ToList();
        var planner = new LayoutPlanner(score.Tracks[0].Staves[0], [new BarSpan(0, 0, BarTicks, score.MasterBars[0])]);
        return (planner.Plan(read.Select(change).ToList(), null, read), read.Count(note => note.Pitch == AboveTheTopFret));
    }

    [Fact]
    public void ANoteAboveTheTopFretThatStays_DoesNotStopAnotherNoteOfItsBarFromMoving()
    {
        var (problem, highNotes) = PlanWithChange(note => note.Pitch == ThirdFretOnA ? note with { Start = 2 * Quarter } : note);

        Assert.Equal(1, highNotes);
        Assert.Equal("", problem);
    }

    [Fact]
    public void ANoteAboveTheTopFretThatIsMovedToAnotherPitch_IsRefused()
    {
        var (problem, _) = PlanWithChange(note => note.Pitch == AboveTheTopFret ? note with { Pitch = AboveTheTopFret + 1 } : note);

        Assert.Contains("cannot be played on string 1", problem, StringComparison.Ordinal);
    }

    // ----- Muted notes (x) have no pitch (R12-N14-001) -----

    // A power chord and then x on the three lowest open strings (bar 41 of the reported song).
    private const string MutedRiff = "(7.4 7.5 5.6) (0.4{x} 0.5{x} 0.6{x}) r r |";
    private const string DeadSentence = "Dead notes have no pitch, so nothing was changed.";

    private static string Places(Score score, int beat) => string.Join(
        " ",
        score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[beat].Notes.OrderBy(note => note.String).Select(note => $"{note.String}/{note.Fret}{(note.IsDead ? "x" : "")}"));

    private static void AssertRiffMovedAndUndone(EditorScreen screen, RollChangeCommand command, string chord)
    {
        var saved = EditTestHelper.SavedContent(screen.Score);

        AssertDone(screen.Apply(command));

        Assert.Equal(chord, Places(screen.Score, 0));
        Assert.Equal("1/0x 2/0x 3/0x", Places(screen.Score, 1));
        screen.Undo();
        Assert.Equal(saved, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void MutedNotes_StayWhereTheyAre_WhenAKeyMovesTheRiffDown()
    {
        var screen = Guitar(MutedRiff);
        var model = ModelOf(screen);

        var edit = RollKeyEdits.MoveInPitch(model, RollKeyEdits.SelectAll(model), Context, -1);

        AssertRiffMovedAndUndone(screen, edit.Command!, "1/4 2/6 3/6");
    }

    [Fact]
    public void MutedNotes_StayWhereTheyAre_WithScaleLock()
    {
        var screen = Guitar(MutedRiff);
        var model = ModelOf(screen);

        var edit = RollKeyEdits.MoveInScale(screen.Score, model, RollKeyEdits.SelectAll(model), -1, RollScale.MajorOn(0));

        AssertRiffMovedAndUndone(screen, edit.Command!, "1/3 2/5 3/5");
    }

    [Fact]
    public void MutedNotes_StayWhereTheyAre_WhenTheRiffIsDraggedDown()
    {
        var rig = new RollTupletSupport.Rig(Guitar(MutedRiff), Quarter, default);
        rig.Gestures.Tool = RollTool.Select;
        rig.Gestures.Selection = RollKeyEdits.SelectAll(rig.Model).ToHashSet();

        var action = rig.Drag(rig.X(0) + 8, rig.Y(57), rig.X(0) + 8, rig.Y(56));

        AssertRiffMovedAndUndone(rig.Screen, Assert.IsType<RollEdit>(action).Command, "1/4 2/6 3/6");
    }

    [Fact]
    public void ACopyStraightDown_MakesNoSecondMutedNote()
    {
        var rig = new RollTupletSupport.Rig(Guitar("(0.1 0.6{x}) r r r |"), Quarter, default);
        rig.Gestures.Tool = RollTool.Select;
        rig.Gestures.Selection = RollKeyEdits.SelectAll(rig.Model).ToHashSet();
        double x = rig.X(0) + 8;

        rig.Gestures.Press(x, rig.Y(64), RollButton.Left, RollModifiers.Shift, 1);
        rig.Gestures.Move(x, rig.Y(63), RollModifiers.Shift);
        rig.Gestures.Release(x, rig.Y(63));
        rig.Apply(rig.Gestures.Finished);

        Assert.Equal("1/0x 5/4 6/0", Places(rig.Screen.Score, 0));
    }

    [Fact]
    public void UpOnMutedNotesAlone_SaysThatTheyHaveNoPitch()
    {
        var screen = Guitar("0.6{x} r r r |");
        var model = ModelOf(screen);

        var edit = RollKeyEdits.MoveInPitch(model, RollKeyEdits.SelectAll(model), Context, 1);

        Assert.Null(edit.Command);
        Assert.Equal(DeadSentence, edit.Message);
    }

    // The sounding notes of a selection change and the muted one (x) keeps its string and fret.
    private static string AllPlaces(Score score) => string.Join(
        " ",
        ScoreFacts.AllNotes(score).Select(note => $"{note.Beat.Voice.Bar.Index + 1}:{note.Beat.DisplayStart:0}:{note.String}/{note.Fret}{(note.IsDead ? "x" : "")}"));

    private static void AssertOperationAndUndone(EditorScreen screen, RollOperationResult result, string places)
    {
        var saved = EditTestHelper.SavedContent(screen.Score);
        Assert.True(result.Command is not null, result.Refusal);

        AssertDone(screen.Apply(result.Command!));

        Assert.Equal(places, AllPlaces(screen.Score));
        screen.Undo();
        Assert.Equal(saved, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void SetPitch_LeavesTheMutedNoteOfTheSelection()
    {
        var screen = Guitar("5.6 0.6{x} r r |");
        var model = ModelOf(screen);

        var result = RollOperations.SetPitch(screen.Score, model, [.. RollKeyEdits.SelectAll(model)], PitchOfB2);

        AssertOperationAndUndone(screen, result, "1:0:2/2 1:960:1/0x");
    }

    [Fact]
    public void Transpose_LeavesTheMutedNoteOfTheSelection()
    {
        var screen = Guitar("5.6 0.6{x} r r |");
        var model = ModelOf(screen);

        var result = RollOperations.Transpose(screen.Score, model, [.. RollKeyEdits.SelectAll(model)], 2);

        AssertOperationAndUndone(screen, result, "1:0:1/7 1:960:1/0x");
    }

    [Fact]
    public void FlipUpsideDown_LeavesTheMutedNoteOfTheSelection()
    {
        var screen = Guitar("5.6 7.6 0.6{x} r |");
        var model = ModelOf(screen);

        var result = RollOperations.FlipUpsideDown(screen.Score, model, [.. RollKeyEdits.SelectAll(model)]);

        AssertOperationAndUndone(screen, result, "1:0:1/7 1:960:1/5 1:1920:1/0x");
    }

    [Fact]
    public void StretchBox_MovesTheMutedNoteInTimeOnly()
    {
        var screen = Guitar("5.6 7.6 0.6{x} r | r.1 |");
        var model = ModelOf(screen);
        var selection = RollKeyEdits.SelectAll(model).ToList();
        var box = RollNoteBox.Of([.. RollKeyEdits.EditedNotes(model)])!;
        // Twice as long, and the highest pitch 7 semitones up.
        var target = box with { EndTick = box.StartTick + (2 * (box.EndTick - box.StartTick)), HighPitch = box.HighPitch + 7 };

        var result = RollOperations.StretchBox(screen.Score, model, selection, target);

        AssertOperationAndUndone(screen, result, "1:0:1/10 1:1920:1/14 2:0:1/0x");
    }

    [Fact]
    public void SnapToScale_LeavesTheMutedNoteOfTheSelection()
    {
        // A#2 is outside C major, and so would be the F#2 the muted string is written with.
        var screen = Guitar("6.6 2.6{x} r r |");
        var model = ModelOf(screen);
        var saved = EditTestHelper.SavedContent(screen.Score);

        var result = RollOperations.SnapToScale(screen.Score, model, [.. RollKeyEdits.SelectAll(model)], RollScaleView.Of(RollScale.MajorOn(0)));

        Assert.True(result.Command is not null, result.Refusal);
        AssertDone(screen.Apply(result.Command!));
        Assert.Matches("^1:0:1/(5|7) 1:960:1/2x$", AllPlaces(screen.Score));
        screen.Undo();
        Assert.Equal(saved, EditTestHelper.SavedContent(screen.Score));
    }
    // ----- SS-QB10-C10-C01: nothing to hammer on to on the same fret -----

    private const string SameFretRefusal = "The next note on the string is on the same fret, so there is nothing to hammer on or pull off to.";

    private static List<Note> AllNotesOf(EditorScreen screen) => [.. ScoreFacts.AllNotes(screen.Score)];

    [Fact]
    public void HammerOn_OnARun_LeavesOutTheNoteBeforeTheSameFretAndNamesIt()
    {
        var screen = Guitar("5.3 7.3 7.3 8.3 |");
        screen.Selection.SelectNotes(AllNotesOf(screen));

        var result = RollGuitarTools.HammerPullOff(screen, ToolValues.Defaults([]));

        AssertDone(result);
        Assert.Equal([true, false, true, false], AllNotesOf(screen).Select(note => note.IsHammerPullOrigin));
        Assert.Contains("on the same fret", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void HammerOn_ToTheSameFretOnly_IsRefused()
    {
        var screen = Guitar("7.3 7.3 r r |");
        screen.Selection.SelectNote(AllNotesOf(screen)[0]);

        var result = RollGuitarTools.HammerPullOff(screen, ToolValues.Defaults([]));

        Assert.False(result.Success);
        Assert.Equal(SameFretRefusal, result.Message);
        Assert.DoesNotContain(AllNotesOf(screen), note => note.IsHammerPullOrigin);
    }

    [Fact]
    public void HammerOn_OnAChordWithOneEqualString_MarksTheOtherString()
    {
        var screen = Guitar("(7.3 5.2) (7.3 7.2) r r |");
        var chord = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];
        screen.Selection.SelectNotes(chord.Notes);

        var result = RollGuitarTools.HammerPullOff(screen, ToolValues.Defaults([]));

        AssertDone(result);
        var marked = Assert.Single(chord.Notes, note => note.IsHammerPullOrigin);
        Assert.Equal(5, marked.Fret);
        Assert.Contains("on the same fret", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void HammerOn_FromAFileOnEqualFrets_CanBeTakenOff()
    {
        var screen = Guitar("7.3{h} 7.3 r r |");
        screen.Selection.SelectNote(AllNotesOf(screen)[0]);

        AssertDone(RollGuitarTools.HammerPullOff(screen, ToolValues.Defaults([])));

        Assert.DoesNotContain(AllNotesOf(screen), note => note.IsHammerPullOrigin);
    }
    // ----- The string marks on black keys (SS-QB9-C11-C02) -----

    private const int OpenMarkX = 8;

    private static double Luminance(SKColor colour)
    {
        static double Linear(byte part)
        {
            double share = part / 255.0;
            return share <= 0.03928 ? share / 12.92 : Math.Pow((share + 0.055) / 1.055, 2.4);
        }

        return (0.2126 * Linear(colour.Red)) + (0.7152 * Linear(colour.Green)) + (0.0722 * Linear(colour.Blue));
    }

    private static SKBitmap RenderKeys(EditorScreen screen, RollViewport view, RollColours colours) =>
        RollPainter.Render(new RollPaintInput(ModelOf(screen), view, colours, new HashSet<SelectedItem>(), 0, RollRulerMarks.None, false, null, null, null, null,
            RollStrings.ViewOf(screen.Score.Tracks[0].Staves[0])));

    private static RollViewport KeyView(EditorScreen screen)
    {
        var view = new RollViewport { Width = 848, Height = 424 };
        view.SetSong(ModelOf(screen).Time);
        view.RowHeight = 14;
        view.TopPitch = 66;
        return view;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnOpenStringOnABlackKey_IsMarkedInTheLightKeyColour_InBothLooks(bool isDark)
    {
        // The dark look turns the two key colours round.
        var colours = isDark
            ? RollColours.Light with { KeyWhite = new SKColor(43, 43, 43), KeyBlack = new SKColor(217, 217, 217), Marker = new SKColor(76, 194, 255) }
            : RollColours.Light with { KeyBlack = new SKColor(46, 46, 46) };
        var screen = Guitar("1.6 r r r |", "\\tuning Eb4 Bb3 Gb3 Db3 Ab2 Eb2 ");
        var view = KeyView(screen);

        using var bitmap = RenderKeys(screen, view, colours);

        // Eb4, pitch 63: the highest string.
        int middleY = (int)(view.YOf(63) + (view.RowHeight / 2));
        Assert.Equal(colours.KeyWhite, bitmap.GetPixel(OpenMarkX, middleY));
        double light = Math.Max(Luminance(colours.KeyWhite), Luminance(colours.KeyBlack));
        double dark = Math.Min(Luminance(colours.KeyWhite), Luminance(colours.KeyBlack));
        Assert.True((light + 0.05) / (dark + 0.05) >= 4.5);
    }

    [Fact]
    public void TheCapoText_LiesOnABoxInTheLightKeyColour()
    {
        var colours = RollColours.Light with { KeyBlack = new SKColor(46, 46, 46) };
        var screen = Guitar("1.6 r r r |");
        screen.Score.Tracks[0].Staves[0].Capo = 3;
        var view = KeyView(screen);
        int textY = (int)RollViewport.RulerHeight + 8;
        Assert.True(PianoKeyboard.IsBlackPitch(view.PitchAt(textY)));

        using var bitmap = RenderKeys(screen, view, colours);

        // Left of the first letter, inside the box.
        Assert.Equal(colours.KeyWhite, bitmap.GetPixel(2, textY));
    }

}
