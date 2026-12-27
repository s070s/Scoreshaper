using AlphaTab.Model;
using GuitarProWizard.Core.Audio;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Tests.Editing;
using GuitarProWizard.Tests.Playback;

namespace GuitarProWizard.Tests.Audio;

/// <summary>SS-AU-REVIEW-B: the check bar's words, the amber marks, opening and saving a song with notes to check, and the bar rule.</summary>
public sealed class AudioReviewBarTests : IDisposable
{
    private const string Song = "\\title \"T\" . :4 0.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 |";
    private const int MarkCount = 2;
    private const int D3 = 50;
    private const int E3 = 52;

    private readonly TempFolder temp = new("audio-review-bar");

    public void Dispose() => temp.Dispose();

    private static NoteMark Mark(Score score, int bar, int beatIndex, int heardAs)
    {
        var beat = score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[beatIndex];
        var note = beat.Notes[0];
        return new NoteMark(0, bar, (int)beat.PlaybackStart, (int)note.RealValue, (int)note.String, Sure: false, heardAs, AfterBend: false);
    }

    private static AudioCheck TwoMarks(Score score) => new(Checked: false, [Mark(score, 0, 2, 60), Mark(score, 1, 1, 62)]);

    private static EditorScreen DrawnScreen(Score score, AudioCheck? check)
    {
        var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], [], check));
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        return screen;
    }

    /// <summary>A song file with the check entry, opened as the editor opens it.</summary>
    private EditorSong OpenedFile(AudioCheck check)
    {
        string path = Path.Combine(temp.Path, "riff.gp");
        AudioCheckFile.Write(path, GuitarProWriter.ToBytes(TestSongs.FromAlphaTex(Song)), check);
        return EditorSongs.Open(path, "", "").Song!;
    }

    [Fact]
    public void BarText_SaysTheCountAndWhoseChoiceItIs()
    {
        Assert.Equal("12 notes to check.", AudioReviewText.CountLine(12));
        Assert.Equal("1 note to check.", AudioReviewText.CountLine(1));
        Assert.Equal("", AudioReviewText.CountLine(0));
        Assert.Contains("ScoreShaper's choice", AudioReviewText.BarExplanation, StringComparison.Ordinal);
        Assert.Contains("stays out of runs", AudioReviewText.BarExplanation, StringComparison.Ordinal);
        Assert.Equal("12 to check", AudioReviewText.FilesLabel(12));
        Assert.Equal("", AudioReviewText.FilesLabel(0));
    }

    [Fact]
    public void BarLine_IsTheCountThenWhatItMeans_AndAllCheckedOnceNoneIsLeft()
    {
        Assert.Equal($"12 notes to check. {AudioReviewText.BarExplanation}", AudioReviewText.BarLine(12, isDemo: false));
        Assert.Equal(AudioReviewText.AllCheckedLine, AudioReviewText.BarLine(0, isDemo: false));
    }

    [Fact]
    public void BarLine_InTheDemoSaysThatSavingTheChecksNeedsTheFullVersion()
    {
        Assert.Equal(
            "12 notes to check. Made from audio: strings, frets and playing marks are ScoreShaper's choice, and chords and tempo come from the models. Saving your checks needs the full version.",
            AudioReviewText.BarLine(12, isDemo: true));
        Assert.Equal("All notes are checked. Saving them needs the full version.", AudioReviewText.BarLine(0, isDemo: true));
    }

    [Fact]
    public void CheckBar_TellsTheWordsWhichEditionRuns()
    {
        string source = File.ReadAllText(RepositoryFile.Path("src", "GuitarProWizard.App", "ViewModels", "EditorViewModel.Review.cs"));

        Assert.Contains("AudioReviewText.BarLine(screen?.Review?.Left ?? 0, ProductInfo.IsDemo)", source, StringComparison.Ordinal);
    }

    [Fact]
    public void SideText_SaysWhatTheChecksHeard()
    {
        var other = new NoteMark(0, 0, 0, D3, 3, Sure: false, E3, AfterBend: false);
        var bend = other with { HeardAsPitch = D3, AfterBend = true };
        var alone = other with { HeardAsPitch = D3 };
        var drum = other with { String = 0 };

        Assert.StartsWith("Heard as D3, but another check heard E3.", AudioReviewText.HeardLine(other), StringComparison.Ordinal);
        Assert.StartsWith("Heard as D3 after a bend or slide", AudioReviewText.HeardLine(bend), StringComparison.Ordinal);
        Assert.StartsWith("Heard as D3, but not all checks heard it at this moment.", AudioReviewText.HeardLine(alone), StringComparison.Ordinal);
        Assert.StartsWith("Heard as one drum sound, but another check heard a different one.", AudioReviewText.HeardLine(drum), StringComparison.Ordinal);
    }

    [Fact]
    public void SideText_NamesAPianoNoteByItsNoteName_AndTheBarSaysChordsAndTempoComeFromTheModels()
    {
        var piano = new NoteMark(0, 0, 0, D3, 0, Sure: false, E3, AfterBend: false);

        Assert.StartsWith("Heard as D3, but another check heard E3.", AudioReviewText.HeardLine(piano, isPianoNote: true), StringComparison.Ordinal);
        Assert.StartsWith("Heard as one drum sound", AudioReviewText.HeardLine(piano), StringComparison.Ordinal);
        Assert.Contains("chords and tempo come from the models", AudioReviewText.BarExplanation, StringComparison.Ordinal);
        Assert.DoesNotContain('_', AudioReviewText.BarExplanation);
    }

    // A bass with G1 in voice 1 and F1 in voice 2 at one place, both on the lowest string.
    private const string TwoNotesOnOneString = "\\title \"T\" . \\track \"B\" \\tuning G2 D2 A1 E1 :4 3.4 r r r | r.1 | \\voice 1.4.4 r r r | r.1 |";

    private static Note FirstNote(Score score, int voice) => UnsureSongs.NoteAt(score, 0, 0, voice: voice);

    [Theory]
    [InlineData(1, 0)]
    [InlineData(0, 1)]
    public void Delete_TakesTheMarkedOneOfTwoNotesOnOneString_AndUndoBringsItBack(int markedVoice, int otherVoice)
    {
        var score = TestSongs.FromAlphaTex(TwoNotesOnOneString);
        var marked = FirstNote(score, markedVoice);
        var other = FirstNote(score, otherVoice);
        Assert.Equal((int)marked.String, (int)other.String);
        var screen = UnsureSongs.Open(score, marked);
        var before = EditTestHelper.SavedContent(score);
        var mark = screen.Review!.UnsureNotes[0];
        Assert.Same(marked, AudioReview.FindNote(score, mark));
        var markedBeat = marked.Beat;

        var result = screen.Review.Delete(mark);
        Assert.True(result.Success, result.Message);
        screen.Finish(result);

        Assert.Empty(markedBeat.Notes);
        Assert.Same(other, FirstNote(score, otherVoice));
        screen.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        Assert.Equal([mark], screen.Review.UnsureNotes);
    }

    [Fact]
    public void Overlay_OutlinesTheMarkedOneOfTwoNotesOnOneString()
    {
        var score = TestSongs.FromAlphaTex(TwoNotesOnOneString);
        var marked = FirstNote(score, 1);
        var screen = DrawnScreen(score, new AudioCheck(Checked: false, [UnsureSongs.MarkOf(marked)]));

        var shapes = EditorOverlay.Build(screen, unsure: screen.Review!.UnsureNotes);

        var box = Assert.Single(shapes, shape => shape.Kind == OverlayKind.UnsureTabNote);
        var spot = screen.Placed.SelectMany(placed => placed.Line.Notes.Where(note => note.Kind == StaffKind.Tab && ReferenceEquals(note.Note, marked)).Select(note => (placed, note))).Single();
        Assert.Equal(spot.placed.Y + (spot.note.Box.Y * screen.DrawScale), box.Y, 0);
        Assert.Equal(spot.placed.X + (spot.note.Box.X * screen.DrawScale), box.X, 0);
    }

    [Fact]
    public void FindNote_StillFindsAMarkedNoteWhoseFretWasChanged()
    {
        var score = TestSongs.FromAlphaTex(TwoNotesOnOneString);
        var marked = FirstNote(score, 0);
        var mark = UnsureSongs.MarkOf(marked);

        marked.Fret = 5;

        Assert.Same(marked, AudioReview.FindNote(score, mark));
    }

    [Fact]
    public void Overlay_MarksEachUnsureNoteOnTheStaffAndInTheTab_AndDropsItOnceChecked()
    {
        var score = TestSongs.FromAlphaTex(Song);
        var check = TwoMarks(score);
        var screen = DrawnScreen(score, check);
        var review = screen.Review!;

        var shapes = EditorOverlay.Build(screen, unsure: review.UnsureNotes);

        Assert.Equal(MarkCount, shapes.Count(shape => shape.Kind == OverlayKind.UnsureStaffNote));
        Assert.Equal(MarkCount, shapes.Count(shape => shape.Kind == OverlayKind.UnsureTabNote));
        var tabSpots = screen.Placed.SelectMany(placed => placed.Line.Notes.Where(spot => spot.Kind == StaffKind.Tab).Select(spot => (placed, spot)));
        var marked = tabSpots.Where(item => item.spot.Note.Beat.Voice.Bar.Index == 1 && item.spot.Note.Beat.Index == 1).Single();
        Assert.Contains(shapes, shape => shape.Kind == OverlayKind.UnsureTabNote
            && Math.Abs(shape.X - (marked.placed.X + (marked.spot.Box.X * screen.DrawScale))) < 1 && Math.Abs(shape.Y - (marked.placed.Y + (marked.spot.Box.Y * screen.DrawScale))) < 1);

        screen.Finish(review.Keep(review.UnsureNotes[0]));

        shapes = EditorOverlay.Build(screen, unsure: review.UnsureNotes);
        Assert.Equal(1, shapes.Count(shape => shape.Kind == OverlayKind.UnsureTabNote));
        Assert.DoesNotContain(EditorOverlay.Build(screen), shape => shape.Kind is OverlayKind.UnsureStaffNote or OverlayKind.UnsureTabNote);
    }

    [Fact]
    public void GoToMark_PutsTheCursorOnTheNote()
    {
        var score = TestSongs.FromAlphaTex(Song);
        var screen = DrawnScreen(score, TwoMarks(score));

        screen.GoToMark(screen.Review!.UnsureNotes[1]);

        Assert.Equal((0, 1, 1), (screen.Cursor.Track, screen.Cursor.Bar, screen.Cursor.Beat));
        Assert.Equal(5, screen.Cursor.CurrentBeat!.Notes[0].Fret);
    }

    [Fact]
    public void NextToCheck_IsF8()
    {
        Assert.Equal(EditorAction.NextToCheck, EditorKeys.Find("F8", false, false)?.Action);
        Assert.Equal("F8", EditorKeys.ShortcutOf(EditorAction.NextToCheck));
    }

    [Fact]
    public void OpeningAFileWithAnUncheckedEntry_StartsTheReview_ACheckedOneDoesNot()
    {
        var score = TestSongs.FromAlphaTex(Song);

        var unchecked_ = new EditorScreen(OpenedFile(TwoMarks(score)));
        Assert.Equal(MarkCount, unchecked_.Review!.Left);

        string checkedPath = Path.Combine(temp.Path, "done.gp");
        AudioCheckFile.Write(checkedPath, GuitarProWriter.ToBytes(score), new AudioCheck(Checked: true, []));
        var checkedSong = EditorSongs.Open(checkedPath, "", "").Song!;
        Assert.Null(new EditorScreen(checkedSong).Review);
    }

    [Fact]
    public void SaveFromTheEditor_KeepsTheEntry_AndAcceptAllLetsRunsTakeTheSong()
    {
        var song = OpenedFile(TwoMarks(TestSongs.FromAlphaTex(Song)));
        var screen = new EditorScreen(song);
        string path = Path.Combine(temp.Path, "saved.gp");

        // The editor's save passes the review's check, as EditorViewModel does.
        Assert.Equal("", new SongSaver().Save(screen.Score, path, new SaveOptions(AudioCheck: screen.Review!.Check)));
        Assert.Equal($"{AudioCheckFile.NeedsCheckingStart}{MarkCount} notes", AudioCheckFile.SkipReason(path));
        Assert.Equal(MarkCount, AudioCheckFile.CountToCheck(path));

        screen.Finish(screen.Review.AcceptAll());
        Assert.Equal("", new SongSaver().Save(screen.Score, path, new SaveOptions(AudioCheck: screen.Review.Check)));
        Assert.Equal("", AudioCheckFile.SkipReason(path));
        Assert.Equal(0, AudioCheckFile.CountToCheck(path));
    }

    [Fact]
    public void InsertBarAndDeleteBar_WorkWhileNotesAreToCheck_AndTheMarksFollow()
    {
        var score = TestSongs.FromAlphaTex(Song);
        var screen = DrawnScreen(score, TwoMarks(score));
        var toolbar = new EditorToolbar(screen);
        var menu = new EditorMenu(screen, toolbar, new EditorKeyActions(screen, toolbar));
        var beat = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];
        menu.Select(new Hit(0, StaffKind.Tab, beat, null, 3, null), 0);
        var before = screen.Review!.UnsureNotes;

        var inserted = menu.Items(MenuTarget.Bar).Single(item => item.Label == "Insert bar before").Run!();

        Assert.True(inserted.Success, inserted.Message);
        Assert.Equal(before.Select(mark => mark with { Bar = mark.Bar + 1 }), screen.Review.UnsureNotes);
        Assert.All(screen.Review.UnsureNotes, mark => Assert.NotNull(AudioReview.FindNote(score, mark)));
        screen.Undo();
        Assert.Equal(before, screen.Review.UnsureNotes);

        // Bar 1 goes with its unsure note; the one of bar 2 moves up and stays on its note.
        menu.Select(new Hit(0, StaffKind.Tab, score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0], null, 3, null), 0);
        var deleted = menu.Items(MenuTarget.Bar).Single(item => item.Label == "Delete bar").Run!();

        Assert.True(deleted.Success, deleted.Message);
        Assert.Equal([before[1] with { Bar = 0 }], screen.Review.UnsureNotes);
        screen.Undo();
        Assert.Equal(before, screen.Review.UnsureNotes);
    }

    [Fact]
    public void DeletingABar_DoesNotGiveItsMarkToTheSameNoteOfTheNextBar()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 5.6 5.6 5.6 5.6 | 5.6 5.6 5.6 5.6 |");
        var screen = DrawnScreen(score, new AudioCheck(Checked: false, [Mark(score, 0, 0, 60)]));

        var result = screen.Apply(new DeleteBarsCommand(0, 0));

        Assert.True(result.Success, result.Message);
        Assert.Empty(screen.Review!.UnsureNotes);
    }

    [Fact]
    public void RollInsertBars_WorksWhileNotesAreToCheck()
    {
        var score = TestSongs.FromAlphaTex(Song);
        var screen = DrawnScreen(score, TwoMarks(score));
        var values = ToolValues.Defaults(RollBarTools.InsertFields);

        var result = RollBarTools.InsertBars(screen, values);

        Assert.True(result.Success, result.Message);
        Assert.Equal([1, 2], screen.Review!.UnsureNotes.Select(mark => mark.Bar));
    }

    [Fact]
    public void CheckBar_GoesAfterASaveOfTheFinishedList_AndComesBackWithTheNotes()
    {
        var score = TestSongs.FromAlphaTex(Song);
        var screen = DrawnScreen(score, TwoMarks(score));
        var review = screen.Review!;

        screen.Finish(review.AcceptAll());
        Assert.True(review.IsBarShown);
        review.Saved();
        Assert.False(review.IsBarShown);

        screen.Undo();
        Assert.True(review.IsBarShown);
        Assert.Equal(MarkCount, review.Left);
        review.Saved();
        Assert.True(review.IsBarShown);

        // The file holds unsure notes now, so the finished list is not saved yet.
        screen.Redo();
        Assert.True(review.IsBarShown);
        review.Saved();
        Assert.False(review.IsBarShown);
    }

}
