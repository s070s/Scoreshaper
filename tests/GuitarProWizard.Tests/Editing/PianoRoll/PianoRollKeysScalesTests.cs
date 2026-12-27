using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>Key guessing, the top three keys, scale degrees, the out-of-scale list with Snap to scale, and fold to scale (FR-I04 to FR-I06, FR-I08 to FR-I10).</summary>
public class PianoRollKeysScalesTests
{
    private const int Quarter = 960;
    private const int BarTicks = 3840;
    private const int MiddleC = 60;
    private const int RowsInCMajor = 75;
    private const int AStringNumber = 2;

    private const string Header = "\\title \"T\" . ";

    // A, C, E, A on one bar, twice: the notes of A minor (and of C major, which has the same seven notes but hardly plays its first note).
    private const string AMinorMelody = Header + ":4 0.5 3.5 2.4 2.3 | 0.5 3.5 2.4 2.3 |";

    // Bar 1 is A minor, bar 2 is G major (G, B, D, G).
    private const string TwoKeys = Header + ":4 0.5 3.5 2.4 2.3 | 0.3 0.2 0.4 0.3 |";

    // F# A# C# F#: F# major, written once with a key signature of 6 sharps and once with 6 flats.
    private const string FSharpNotes = ":4 2.6 1.5 4.5 4.4 | 2.6 1.5 4.5 4.4 |";

    private const string Empty = Header + ":4 r r r r | r r r r |";

    // C (48), C# (49, outside C major), D (50), and a rest.
    private const string CWithOneSharp = Header + ":4 3.5 4.5 0.4 r | r r r r |";

    // C# (49) and F# (54), both outside C major.
    private const string TwoOutside = Header + ":4 4.5 4.4 r r | r r r r |";

    // An F (53) in C major, then an F in G major.
    private const string FInTwoKeys = Header + ":4 8.5 r r r | \\ks G 8.5 r r r |";

    private static readonly RollScale CMajor = RollScale.MajorOn(0);

    private static EditorScreen Screen(string alphaTex) =>
        new(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], []));

    private static RollModel ModelOf(EditorScreen screen) => RollModel.Build(screen.Score, 0, 0);

    private static string Pitches(EditorScreen screen) =>
        string.Join(" ", Enumerable.Range(0, ModelOf(screen).Time.BarCount).SelectMany(ModelOf(screen).NotesInBar).Where(note => !note.IsFaint).OrderBy(note => note.Start).Select(note => note.Pitch));

    private static RollViewport ViewOf(RollModel model)
    {
        var view = new RollViewport { Width = 900, Height = 400 };
        view.SetSong(model.Time);
        view.BeatWidth = 96;
        view.RowHeight = 14;
        view.TopPitch = 70;
        return view;
    }

    private static void AssertDone(EditResult result) => Assert.True(result.Success, result.Message);

    // ----- Key guessing and the three likeliest keys (FR-I04, FR-I05) -----

    [Fact]
    public void TopKeys_NotesOfAMinor_ListThreeKeysWithAMinorFirstAndSurenessFallingOff()
    {
        var score = TestSongs.FromAlphaTex(AMinorMelody);

        var keys = RollKeyGuesser.TopKeys(score, 0, 0, int.MaxValue);

        Assert.Equal(RollKeyGuesser.MostGuesses, keys.Count);
        Assert.Equal("A minor", keys[0].Name);
        Assert.True(keys[0].IsMinor);
        Assert.Equal(9, keys[0].Root);
        Assert.Contains(keys, key => key.Name == "C major");
        Assert.True(keys[0].Sureness > keys[1].Sureness);
        Assert.True(keys[1].Sureness >= keys[2].Sureness);
        Assert.InRange(keys[0].Sureness, 0, 1);
        Assert.Equal("100%", keys[0].SurenessText);
        Assert.Equal("A minor (100%)", keys[0].Label);
    }

    [Fact]
    public void TopKeys_ASelectedRangeOfBars_LooksOnlyAtThoseBars()
    {
        var score = TestSongs.FromAlphaTex(TwoKeys);

        Assert.Equal("A minor", RollKeyGuesser.TopKeys(score, 0, 0, 0)[0].Name);
        Assert.Equal("G major", RollKeyGuesser.TopKeys(score, 0, 1, 1)[0].Name);
    }

    [Fact]
    public void TopKeys_NoPitchedNotes_ListNothingAndBestIsNull()
    {
        var score = TestSongs.FromAlphaTex(Empty);

        Assert.Empty(RollKeyGuesser.TopKeys(score, 0, 0, int.MaxValue));
        Assert.Null(RollKeyGuesser.Best(score, 0));
    }

    [Fact]
    public void Best_IsTheFirstOfTheTopKeys_ForTheFirstGuess()
    {
        var score = TestSongs.FromAlphaTex(AMinorMelody);

        var best = RollKeyGuesser.Best(score, 0);

        Assert.Equal(RollKeyGuesser.TopKeys(score, 0, 0, int.MaxValue)[0], best);
        Assert.Equal(RollScale.NaturalMinorOn(9), best!.Scale);
    }

    // ----- Same key, two spellings merged (FR-I06) -----

    [Theory]
    [InlineData("\\ks F# ", "F# major")]
    [InlineData("\\ks Gb ", "Gb major")]
    public void TopKeys_FSharpAndGbMajor_AreOneKeyNamedInTheSongsSpelling(string signature, string expectedName)
    {
        var score = TestSongs.FromAlphaTex(Header + signature + FSharpNotes);

        var keys = RollKeyGuesser.TopKeys(score, 0, 0, int.MaxValue);

        Assert.Equal(expectedName, keys[0].Name);
        Assert.Equal(6, keys[0].Root);
        Assert.Equal(keys.Count, keys.Select(key => (key.Root, key.IsMinor)).Distinct().Count());
        Assert.Single(keys, key => key.Root == 6 && !key.IsMinor);
    }

    [Fact]
    public void TopKeys_TheSameNotesInEitherSpelling_GiveTheSameKeysAndSureness()
    {
        var sharps = RollKeyGuesser.TopKeys(TestSongs.FromAlphaTex(Header + "\\ks F# " + FSharpNotes), 0, 0, int.MaxValue);
        var flats = RollKeyGuesser.TopKeys(TestSongs.FromAlphaTex(Header + "\\ks Gb " + FSharpNotes), 0, 0, int.MaxValue);

        Assert.Equal(sharps.Select(key => (key.Root, key.IsMinor, key.Sureness)), flats.Select(key => (key.Root, key.IsMinor, key.Sureness)));
    }

    // ----- Scale degree numbers (FR-I08) -----

    [Fact]
    public void DegreeOf_CountsTheScaleNotesFromTheRootAndIsNullOutsideTheScale()
    {
        Assert.Equal(1, CMajor.DegreeOf(MiddleC));
        Assert.Equal(2, CMajor.DegreeOf(62));
        Assert.Equal(7, CMajor.DegreeOf(71));
        Assert.Equal(1, CMajor.DegreeOf(72));
        Assert.Null(CMajor.DegreeOf(61));

        var aMinor = RollScale.NaturalMinorOn(9);
        Assert.Equal(1, aMinor.DegreeOf(57));
        Assert.Equal(3, aMinor.DegreeOf(60));
        Assert.Equal(5, aMinor.DegreeOf(64));
    }

    [Fact]
    public void Paint_WithDegreesOn_DrawsNumbersInTheKeyColumnAndOtherwiseTheSameRoll()
    {
        var model = ModelOf(Screen(AMinorMelody));
        var view = ViewOf(model);

        using var plain = RollPainter.Render(Input(model, view, showDegrees: false, RollScaleView.Of(CMajor)));
        using var numbered = RollPainter.Render(Input(model, view, showDegrees: true, RollScaleView.Of(CMajor)));
        using var withoutScale = RollPainter.Render(Input(model, view, showDegrees: false, null));
        using var degreesWithoutScale = RollPainter.Render(Input(model, view, showDegrees: true, null));

        Assert.NotEqual(plain.Bytes, numbered.Bytes);
        Assert.Equal(withoutScale.Bytes, degreesWithoutScale.Bytes);
    }

    private static RollPaintInput Input(RollModel model, RollViewport view, bool showDegrees, RollScaleView? scaleView) =>
        new(model, view, RollColours.Light, new HashSet<SelectedItem>(), Quarter / 2, RollRulerMarks.None, ScaleView: scaleView, ShowDegrees: showDegrees);

    // ----- Out-of-scale notes list and Snap to scale (FR-I09) -----

    [Fact]
    public void OutOfScale_ListsTheNotesOutsideTheScaleWithTheNoteTheyWouldGetOrNothingWithoutAScale()
    {
        var model = ModelOf(Screen(CWithOneSharp));

        var outside = RollOutOfScale.Find(model, RollScaleView.Of(CMajor));

        var only = Assert.Single(outside);
        Assert.Equal(49, only.Note.Pitch);
        Assert.Equal(50, only.SnapPitch);
        Assert.Contains(" to ", only.Label);
        Assert.Empty(RollOutOfScale.Find(model, RollScaleView.Off));
        Assert.Empty(RollOutOfScale.Find(model, null));
    }

    [Fact]
    public void OutOfScale_WithTheSongsKey_UsesTheScaleOfEachBar()
    {
        var screen = Screen(FInTwoKeys);

        var outside = RollOutOfScale.Find(ModelOf(screen), RollScaleView.Following(screen.Score));

        var only = Assert.Single(outside);
        Assert.True(only.Note.Start >= BarTicks);
        Assert.Equal(53, only.Note.Pitch);
        Assert.Equal(54, only.SnapPitch);
    }

    [Fact]
    public void SnapToScale_MovesEveryNoteOutsideIntoTheScaleKeepsTheStringAndUndoRestoresTheExactSong()
    {
        var screen = Screen(CWithOneSharp);
        var model = ModelOf(screen);
        var items = RollOutOfScale.Find(model, RollScaleView.Of(CMajor)).Select(outside => outside.Note.Item).ToList();
        var before = EditTestHelper.SavedContent(screen.Score);

        var made = RollOperations.SnapToScale(screen.Score, model, items, RollScaleView.Of(CMajor));

        Assert.NotNull(made.Command);
        AssertDone(screen.Apply(made.Command!));
        Assert.Equal("48 50 50", Pitches(screen));
        var snapped = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[1].Notes.Single();
        Assert.Equal(AStringNumber, (int)snapped.String);
        Assert.Equal(5, (int)snapped.Fret);
        Assert.Empty(RollOutOfScale.Find(ModelOf(screen), RollScaleView.Of(CMajor)));

        AssertDone(screen.Undo());
        Assert.Equal("48 49 50", Pitches(screen));
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        AssertDone(screen.Redo());
        Assert.Equal("48 50 50", Pitches(screen));
    }

    // Guitar: a chord with two notes outside C major, three out-of-scale notes on one string, a tied pair, and the highest frets.
    private const string MessyGuitar = Header + ":4 (4.5 4.4).4 4.5 5.5 4.5 | 4.5 {t} -.5 1.3 1.3 | 23.1 21.1 18.1 24.1 |";

    [Fact]
    public void SnapToScale_AllListedNotesOfAGuitarTrackWithTheSongsKey_MoveInOneUndoStepAndTheListEmpties()
    {
        var screen = Screen(MessyGuitar);
        var model = ModelOf(screen);
        var scaleView = RollScaleView.Following(screen.Score);
        var items = RollOutOfScale.Find(model, scaleView).Select(outside => outside.Note.Item).ToList();
        Assert.True(items.Count >= 8);
        var before = EditTestHelper.SavedContent(screen.Score);

        var made = RollOperations.SnapToScale(screen.Score, model, items, scaleView);

        Assert.False(made.IsRefused, made.Refusal);
        AssertDone(screen.Apply(made.Command!));
        Assert.Empty(RollOutOfScale.Find(ModelOf(screen), scaleView));

        AssertDone(screen.Undo());
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void SnapToScale_WithACapoTheNewFretMustFitTheFewerFrets_AndTheNoteGoesToAnotherString()
    {
        // Capo 2 leaves frets 0-22. B (83, fret 22 of string 2) is outside E-flat major and snaps up to C (84), which is fret 23 there: too high, so string 1 plays it.
        var screen = Screen(Header + "\\capo 2 \\ks Eb :4 22.2 r r r | r r r r |");

        var made = SnapAll(screen);

        Assert.False(made.IsRefused, made.Refusal);
        AssertDone(screen.Apply(made.Command!));
        Assert.Equal("84", Pitches(screen));
        Assert.Empty(RollOutOfScale.Find(ModelOf(screen), RollScaleView.Following(screen.Score)));
    }

    [Fact]
    public void SnapToScale_NearestScaleNoteBeyondTheNeck_GoesToTheNearestScaleNoteTheGuitarCanPlay()
    {
        // E (88, fret 24 of string 1) is outside D-flat major; the nearest scale note is F (89, fret 25: no such fret), so it goes down to E-flat (87).
        var screen = Screen(Header + "\\ks Db :4 24.1 r r r | r r r r |");

        var made = SnapAll(screen);

        Assert.False(made.IsRefused, made.Refusal);
        AssertDone(screen.Apply(made.Command!));
        Assert.Equal("87", Pitches(screen));
        Assert.Empty(RollOutOfScale.Find(ModelOf(screen), RollScaleView.Following(screen.Score)));
    }

    private static RollOperationResult SnapAll(EditorScreen screen)
    {
        var model = ModelOf(screen);
        var scaleView = RollScaleView.Following(screen.Score);
        var items = RollOutOfScale.Find(model, scaleView).Select(outside => outside.Note.Item).ToList();
        return RollOperations.SnapToScale(screen.Score, model, items, scaleView);
    }

    [Fact]
    public void SnapToScale_OneNoteOfTheList_LeavesTheOtherNotesOutsideAsTheyWere()
    {
        var screen = Screen(TwoOutside);
        var model = ModelOf(screen);
        var outside = RollOutOfScale.Find(model, RollScaleView.Of(CMajor));
        Assert.Equal(2, outside.Count);

        var made = RollOperations.SnapToScale(screen.Score, model, [outside[0].Note.Item], RollScaleView.Of(CMajor));
        AssertDone(screen.Apply(made.Command!));

        Assert.Equal("50 54", Pitches(screen));
    }

    [Fact]
    public void SnapToScale_NothingOutsideOrNoSuchNote_IsRefusedWithASentenceAndNoCommand()
    {
        var screen = Screen(CWithOneSharp);
        var model = ModelOf(screen);
        var inScale = model.NotesIn(0, 1, 0, 127).Single();

        var made = RollOperations.SnapToScale(screen.Score, model, [inScale.Item], RollScaleView.Of(CMajor));

        Assert.True(made.IsRefused);
        Assert.Contains("outside the scale", made.Refusal);
        Assert.True(RollOperations.SnapToScale(screen.Score, model, [], RollScaleView.Of(CMajor)).IsRefused);
        Assert.True(RollOperations.SnapToScale(screen.Score, model, [inScale.Item], RollScaleView.Off).IsRefused);
    }

    [Fact]
    public void DeleteOutOfScale_RemovesEveryNoteOutsideAsOneUndoStepAndUndoRestoresTheExactSong()
    {
        var screen = Screen(CWithOneSharp);
        var model = ModelOf(screen);
        var items = RollOutOfScale.Find(model, RollScaleView.Of(CMajor)).Select(outside => outside.Note.Item).ToList();
        var before = EditTestHelper.SavedContent(screen.Score);

        var made = RollOperations.DeleteOutOfScale(screen.Score, model, items, RollScaleView.Of(CMajor));

        Assert.NotNull(made.Command);
        AssertDone(screen.Apply(made.Command!));
        Assert.Equal("48 50", Pitches(screen));
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.Empty(RollOutOfScale.Find(ModelOf(screen), RollScaleView.Of(CMajor)));

        AssertDone(screen.Undo());
        Assert.Equal("48 49 50", Pitches(screen));
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void DeleteOutOfScale_OneNoteOfTheListOrNoneOutside_DeletesOnlyThatNoteOrIsRefused()
    {
        var screen = Screen(TwoOutside);
        var model = ModelOf(screen);
        var outside = RollOutOfScale.Find(model, RollScaleView.Of(CMajor));

        var made = RollOperations.DeleteOutOfScale(screen.Score, model, [outside[1].Note.Item], RollScaleView.Of(CMajor));
        AssertDone(screen.Apply(made.Command!));

        Assert.Equal("49", Pitches(screen));
        var inScale = Screen(CWithOneSharp);
        var inScaleModel = ModelOf(inScale);
        var refused = RollOperations.DeleteOutOfScale(inScale.Score, inScaleModel, [inScaleModel.NotesIn(0, 1, 0, 127).Single().Item], RollScaleView.Of(CMajor));
        Assert.True(refused.IsRefused);
        Assert.True(RollOperations.DeleteOutOfScale(inScale.Score, inScaleModel, [], RollScaleView.Off).IsRefused);
    }

    // ----- Fold to scale (FR-I10) -----

    [Fact]
    public void FoldedViewport_BoxSelectTakesTheNotesOnTheRowsUnderTheBox_NotHiddenNotesBetweenThem()
    {
        var screen = Screen(Header + ":4 3.5 4.5 0.4 2.4 | r r r r |");
        var model = ModelOf(screen);
        var view = ViewOf(model);
        view.FoldTo(RollFold.Of(CMajor));
        var gestures = new RollGestures(model, view) { Tool = RollTool.Select, GridStepTicks = Quarter / 2 };
        double fromX = view.XOf(BarTicks + Quarter);
        double fromY = view.YOf(48) + view.RowHeight - 1;
        double toX = view.XOf(0) + 1;
        double toY = view.YOf(52) + 1;

        gestures.Press(fromX, fromY, RollButton.Left, RollModifiers.None, 1);
        gestures.Move((fromX + toX) / 2, (fromY + toY) / 2, RollModifiers.None);
        gestures.Move(toX, toY, RollModifiers.None);
        gestures.Release(toX, toY);

        var select = Assert.IsType<RollSelect>(gestures.Finished);
        var picked = select.Items.Select(model.Find).Select(note => note!.Pitch).Order().ToList();
        Assert.Equal([48, 50, 52], picked);
    }

    [Fact]
    public void Fold_MapsEveryScaleRowToASlotAndBack_AndHidesTheOthers()
    {
        var fold = RollFold.Of(CMajor);

        Assert.Equal(RowsInCMajor, fold.Count);
        for (int pitch = 0; pitch <= RollViewport.MaxPitch; pitch++)
        {
            if (!CMajor.Contains(pitch))
            {
                Assert.Null(fold.SlotOf(pitch));
                continue;
            }

            int slot = fold.SlotOf(pitch)!.Value;
            Assert.Equal(pitch, fold.PitchAtSlot(slot));
        }

        Assert.Equal(0, fold.SlotOf(0));
        Assert.Equal(RowsInCMajor - 1, fold.SlotOf(127));
        Assert.Null(fold.PitchAtSlot(-1));
        Assert.Null(fold.PitchAtSlot(RowsInCMajor));
    }

    [Fact]
    public void Fold_AHiddenPitchGoesToTheNearestShownRowThatIsAboveWhenAsNear()
    {
        var fold = RollFold.Of(CMajor);

        Assert.Equal(fold.SlotOf(62), fold.SlotNear(61));
        Assert.Equal(fold.SlotOf(67), fold.SlotNear(66));
        Assert.Equal(fold.SlotOf(60), fold.SlotNear(60));
        Assert.Equal(0, fold.SlotNear(-5));
        Assert.Equal(RowsInCMajor - 1, fold.SlotNear(500));
    }

    [Fact]
    public void FoldedViewport_RowsAreOnlyScaleNotes_AndPositionsMapBothWays()
    {
        var model = ModelOf(Screen(CWithOneSharp));
        var view = ViewOf(model);

        view.FoldTo(RollFold.Of(CMajor));

        Assert.Equal(RowsInCMajor - 1, view.HighestValue);
        Assert.Equal(-1, view.ValueOf(61));
        Assert.Equal(-1, view.PitchOfValue(RowsInCMajor));
        // C and D are next to each other when the rows between are folded away; E and F too.
        Assert.Equal(view.RowHeight, view.YOf(MiddleC) - view.YOf(62));
        Assert.Equal(view.RowHeight, view.YOf(64) - view.YOf(65));
        foreach (int pitch in new[] { 59, 60, 62, 64, 65, 67 })
        {
            Assert.Equal(pitch, view.PitchAt(view.YOf(pitch) + (view.RowHeight / 2)));
        }

        var (low, high) = view.VisiblePitchRange;
        Assert.True(CMajor.Contains(low) && CMajor.Contains(high));
        Assert.True(low < high);
    }

    [Fact]
    public void FoldedViewport_KeepsTheMiddleRowWhenFoldedAndUnfolded()
    {
        var view = ViewOf(ModelOf(Screen(CWithOneSharp)));
        double middleY = RollViewport.RulerHeight + (view.GridHeight / 2);
        int middleBefore = view.PitchAt(middleY);

        view.FoldTo(RollFold.Of(CMajor));
        int middleFolded = view.PitchAt(middleY);
        view.FoldTo(null);
        int middleAfter = view.PitchAt(middleY);

        Assert.InRange(Math.Abs(middleFolded - middleBefore), 0, 1);
        Assert.InRange(Math.Abs(middleAfter - middleFolded), 0, 1);
        Assert.Equal(61, view.ValueOf(61));
        Assert.Equal(RollViewport.MaxPitch, view.HighestValue);
    }

    [Fact]
    public void FoldedViewport_HitTestFindsTheNoteOnItsFoldedRow_AndAHiddenNoteHasNoRow()
    {
        var model = ModelOf(Screen(CWithOneSharp));
        var view = ViewOf(model);
        view.FoldTo(RollFold.Of(CMajor));

        var onD = RollHitTest.At(model, view, view.XOf(2 * Quarter) + 20, view.YOf(50) + (view.RowHeight / 2));

        Assert.Equal(50, onD.Pitch);
        Assert.NotNull(onD.Note);
        Assert.Equal(50, onD.Note!.Pitch);
        Assert.Equal(-1, view.ValueOf(49));
    }

    [Fact]
    public void FoldedPainting_DrawsADifferentPictureThanTheUnfoldedRoll()
    {
        var model = ModelOf(Screen(CWithOneSharp));
        var view = ViewOf(model);
        using var unfolded = RollPainter.Render(Input(model, view, showDegrees: true, RollScaleView.Of(CMajor)));

        view.FoldTo(RollFold.Of(CMajor));
        using var folded = RollPainter.Render(Input(model, view, showDegrees: true, RollScaleView.Of(CMajor)));

        Assert.NotEqual(unfolded.Bytes, folded.Bytes);
        Assert.Equal(unfolded.Width, folded.Width);
    }

    // ----- Saved settings -----

    [Fact]
    public void KeyAndScaleSettings_StartOffAreSavedAndReadBack()
    {
        var fresh = new WizardSettings().Editor;
        Assert.False(fresh.RollKeyGuessed);
        Assert.False(fresh.RollScaleFromGuess);
        Assert.False(fresh.RollShowDegrees);
        Assert.False(fresh.RollFoldToScale);

        using var temp = new TempFolder("rollkeys");
        var settings = new WizardSettings();
        settings.Editor.RollKeyGuessed = true;
        settings.Editor.RollScaleFromGuess = true;
        settings.Editor.RollShowDegrees = true;
        settings.Editor.RollFoldToScale = true;
        new SettingsStore(temp.Path).SaveLast(settings);

        var editor = new SettingsStore(temp.Path).LoadLast().Editor;

        Assert.True(editor.RollKeyGuessed);
        Assert.True(editor.RollScaleFromGuess);
        Assert.True(editor.RollShowDegrees);
        Assert.True(editor.RollFoldToScale);
    }

    [Theory]
    [InlineData(":4 r r r r | \\ks G r r r r |", true)]
    [InlineData("\\ks G :4 r r r r | r r r r |", false)]
    public void TheSongKeyScaleChangesKey_OnlyWhenALaterBarHasOtherNotes(string bars, bool changes)
    {
        var score = TestSongs.FromAlphaTex(Header + bars);

        Assert.Equal(changes, RollScaleView.Following(score).ChangesKey);
        Assert.False(RollScaleView.Of(RollScale.MajorOn(0)).ChangesKey);
        Assert.False(RollScaleView.Off.ChangesKey);
    }

    [Fact]
    public void ARelativeMinorKeyChange_LightsTheSameRows_SoItIsNoKeyChange()
    {
        var view = new RollScaleView(RollScaleMode.FollowSong, null, [RollScale.MajorOn(0), RollScale.NaturalMinorOn(9)]);

        Assert.False(view.ChangesKey);
    }

    // ----- The first guess of a new song (SS-QB-C13-B19) -----

    [Theory]
    [InlineData(":4 r r r r |")]
    [InlineData(":4 0.6 r r r |")]
    [InlineData(":8 0.6 0.6 0.6 0.6 0.6 0.6 0.6 0.6 |")]
    [InlineData(":4 0.6 3.6 0.5 2.5 |")]
    public void FirstGuess_OfASongThatBeganEmpty_WaitsForFiveDifferentNotes(string bar) =>
        Assert.Null(RollKeyGuesser.FirstGuess(TestSongs.FromAlphaTex(Header + bar), 0, beganEmpty: true));

    [Fact]
    public void FirstGuess_OfASongThatBeganEmpty_ComesWithAMelody()
    {
        var score = TestSongs.FromAlphaTex(Header + ":8 0.5 2.5 3.5 0.4 2.4 r r r |");

        Assert.Equal(RollKeyGuesser.Best(score, 0), RollKeyGuesser.FirstGuess(score, 0, beganEmpty: true));
        Assert.NotNull(RollKeyGuesser.FirstGuess(score, 0, beganEmpty: true));
    }

    [Fact]
    public void FirstGuess_OfASongOpenedWithAThreeNoteRiff_IsMadeAtOnce()
    {
        var score = TestSongs.FromAlphaTex(Header + ":4 0.6 3.6 0.5 r |");

        Assert.Equal(RollKeyGuesser.Best(score, 0), RollKeyGuesser.FirstGuess(score, 0, beganEmpty: false));
    }

    [Fact]
    public void TopKeys_ARiffThatStaysOnA_LightsAKeyWithItsBFlat_AndNeverAMinor()
    {
        var score = TestSongs.FromAlphaTex(Header + ":8 0.5 0.5 0.5 0.5 0.5 1.5 2.4 3.4 |");

        var keys = RollKeyGuesser.TopKeys(score, 0, 0, int.MaxValue);

        Assert.True(keys[0].Scale.Contains(10), keys[0].Name);
        Assert.NotEqual("A minor", keys[0].Name);
        Assert.Equal(keys.Select(key => key.Sureness).OrderDescending(), keys.Select(key => key.Sureness));
    }

    [Fact]
    public void TopKeys_ALineOnAWithSomeCAndOnePassingBFlat_LightsAMinor()
    {
        // 80 sixteenths of A, 19 of C and 1 of B flat.
        var notes = Enumerable.Repeat("0.5", 80).Concat(Enumerable.Repeat("3.5", 19)).Append("1.5");
        var score = TestSongs.FromAlphaTex(Header + ":16 " + string.Join(" ", notes.Chunk(16).Select(bar => string.Join(" ", bar))) + " |");

        var keys = RollKeyGuesser.TopKeys(score, 0, 0, int.MaxValue);

        Assert.Equal("A minor", keys[0].Name);
    }

    [Theory]
    [InlineData("3.6 2.5 0.4 3.5", "E minor")]
    [InlineData("4.6 2.5 4.5 1.4", "E major")]
    public void TopKeys_ATrackOfOnlyE_TakesTheKeyOfTheWholeSong(string otherNotes, string expectedName)
    {
        var score = TestSongs.FromAlphaTex(Header + "\\track \"A\" :1 0.6 | \\track \"B\" :4 " + otherNotes + " |");

        var keys = RollKeyGuesser.TopKeys(score, 0, 0, int.MaxValue);

        Assert.Equal(expectedName, keys[0].Name);
    }
    // ----- SS-QB10-C13-C01: two lines of the Off scale list never read alike -----

    private static List<string> ListLines(string alphaTex)
    {
        var screen = Screen(alphaTex);
        var model = ModelOf(screen);
        return [.. RollOutOfScale.Find(model, RollScaleView.Of(CMajor)).Select(outside => RollOutOfScale.LineText(screen.Score, model.Time, outside))];
    }

    [Fact]
    public void OutOfScaleLines_AddThePlaceInsideTheBeatOnlyWhenTheBeatHasMore()
    {
        var lines = ListLines(Header + ":8 4.5 4.5 :4 4.5 :8 r :16 4.5 4.5 :4 r |");

        Assert.Equal(5, lines.Count);
        Assert.StartsWith("1.1 (1 of 2)   ", lines[0]);
        Assert.StartsWith("1.1 (2 of 2)   ", lines[1]);
        Assert.StartsWith("1.2   ", lines[2]);
        Assert.StartsWith("1.3 (2 of 3)   ", lines[3]);
        Assert.StartsWith("1.3 (3 of 3)   ", lines[4]);
    }

    [Fact]
    public void OutOfScaleLines_AddTheStringForEqualPitchesOfOneChord()
    {
        var lines = ListLines(Header + ":4 (4.5 9.6) r r r |");

        Assert.Equal(["1.1, string 5", "1.1, string 6"], lines.Select(line => line.Split("   ")[0]).Order());
    }

    [Fact]
    public void TheList_TakesItsLinesFromTheCore()
    {
        Assert.Contains("RollOutOfScale.LineText(", AppSource.File("ViewModels", "PianoRollViewModel.KeysAndScales.cs"));
    }
}
