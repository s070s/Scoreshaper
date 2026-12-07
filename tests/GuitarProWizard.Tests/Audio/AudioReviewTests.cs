using AlphaTab.Model;
using GuitarProWizard.Core.Audio;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Editing;

namespace GuitarProWizard.Tests.Audio;

/// <summary>SS-AU-REVIEW-A: checking the unsure notes (next, keep, delete, change, accept all, counter) and saving the check entry.</summary>
public sealed class AudioReviewTests : IDisposable
{
    private const string Song = "\\title \"T\" . :4 0.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 |";
    private const int NoteCount = 3;
    private const int NotesInSong = 8;

    private readonly TempFolder temp = new("audio-review");

    public void Dispose() => temp.Dispose();

    /// <summary>A song, its undo list and a review with three unsure notes (bar 1 beat 1, bar 1 beat 3, bar 2 beat 2).</summary>
    private sealed record Session(Score Score, EditHistory History, AudioReview Review)
    {
        public NoteMark First => Review.UnsureNotes[0];

        public NoteMark Second => Review.UnsureNotes[1];

        public NoteMark Third => Review.UnsureNotes[2];

        public Dictionary<string, string> Saved => EditTestHelper.SavedContent(Score);
    }

    private static Session Start(string alphaTex = Song)
    {
        var score = TestSongs.FromAlphaTex(alphaTex);
        var history = new EditHistory(score);
        var marks = new[] { MarkAt(score, 0, 0), MarkAt(score, 0, 2), MarkAt(score, 1, 1) };
        return new Session(score, history, new AudioReview(score, history, marks));
    }

    private static NoteMark MarkAt(Score score, int bar, int beatIndex)
    {
        var beat = score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[beatIndex];
        var note = beat.Notes[0];
        return new NoteMark(0, bar, (int)beat.PlaybackStart, (int)note.RealValue, (int)note.String, Sure: false, HeardAsPitch: (int)note.RealValue + 12, AfterBend: false);
    }

    private static int NotesInBeat(Score score, int bar, int beatIndex) => score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[beatIndex].Notes.Count;

    [Fact]
    public void Counter_StartsWithAllUnsureNotes()
    {
        var session = Start();

        Assert.Equal(NoteCount, session.Review.Left);
        Assert.Equal(session.First, session.Review.Current);
        Assert.False(session.Review.Check.Checked);
    }

    [Fact]
    public void NextAndPrevious_StepThroughTheNotesAndWrapAround()
    {
        var session = Start();

        Assert.Equal(session.Second, session.Review.Next());
        Assert.Equal(session.Third, session.Review.Next());
        Assert.Equal(session.First, session.Review.Next());
        Assert.Equal(session.Third, session.Review.Previous());
        Assert.Equal(session.Second, session.Review.Previous());
    }

    [Fact]
    public void NextAndPrevious_GiveNothingWhenNoneIsLeft()
    {
        var session = Start();
        session.Review.AcceptAll();

        Assert.Null(session.Review.Next());
        Assert.Null(session.Review.Previous());
        Assert.Null(session.Review.Current);
    }

    [Fact]
    public void Keep_MakesTheNoteSureAndLeavesTheSongAsItIs()
    {
        var session = Start();
        var before = session.Saved;
        var kept = session.First;
        var following = session.Second;

        var result = session.Review.Keep(kept);

        Assert.True(result.Success, result.Message);
        Assert.Equal(NoteCount - 1, session.Review.Left);
        Assert.DoesNotContain(kept, session.Review.UnsureNotes);
        Assert.Equal(following, session.Review.Current);
        Assert.True(before.SequenceEqual(session.Saved));
    }

    [Fact]
    public void Keep_UndoBringsTheNoteBackAndRedoTakesItAgain()
    {
        var session = Start();
        var kept = session.First;
        session.Review.Keep(kept);

        session.History.Undo();
        Assert.Equal(NoteCount, session.Review.Left);
        Assert.Equal(kept, session.Review.Current);

        Assert.True(session.History.Redo().Success);
        Assert.Equal(NoteCount - 1, session.Review.Left);
    }

    [Fact]
    public void Keep_RefusesANoteThatIsNotOnTheList()
    {
        var session = Start();
        var other = session.First with { Pitch = 99 };

        var result = session.Review.Keep(other);

        Assert.False(result.Success);
        Assert.Equal(NoteCount, session.Review.Left);
        Assert.Equal(0, session.History.UndoSteps);
    }

    [Fact]
    public void Delete_RemovesTheNoteFromTheSongAndTheList()
    {
        var session = Start();
        var deleted = session.Second;

        var result = session.Review.Delete(deleted);

        Assert.True(result.Success, result.Message);
        Assert.Equal(0, NotesInBeat(session.Score, 0, 2));
        Assert.Equal(NoteCount - 1, session.Review.Left);
        Assert.DoesNotContain(deleted, session.Review.UnsureNotes);
    }

    [Fact]
    public void Delete_UndoPutsTheNoteAndTheMarkBack()
    {
        var session = Start();
        var before = session.Saved;
        var current = session.First;
        session.Review.Delete(session.Second);

        session.History.Undo();

        Assert.True(before.SequenceEqual(session.Saved));
        Assert.Equal(NoteCount, session.Review.Left);
        Assert.Equal(current, session.Review.Current);
    }

    [Fact]
    public void Delete_RefusesATiedNote()
    {
        var session = Start("\\title \"T\" . :4 0.6 -.6 3.6 0.6 | 5.6 5.6 5.6 5.6 |");
        var tied = session.First;

        var result = session.Review.Delete(tied);

        Assert.False(result.Success);
        Assert.Equal(NoteCount, session.Review.Left);
    }

    [Fact]
    public void Change_FretMakesTheNoteSure()
    {
        var session = Start();
        var note = session.First;

        var result = session.Review.Change(note, new SetFretCommand(session.Review.PositionOf(note)!, note.String, 7));

        Assert.True(result.Success, result.Message);
        Assert.Equal(7, session.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0].Fret);
        Assert.Equal(NoteCount - 1, session.Review.Left);
    }

    [Fact]
    public void Change_PitchMakesTheNoteSure()
    {
        var session = Start();
        var note = session.First;

        var result = session.Review.Change(note, new SetPitchCommand(session.Review.PositionOf(note)!, note.Pitch + 2, note.String));

        Assert.True(result.Success, result.Message);
        Assert.Equal(note.Pitch + 2, session.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0].RealValue);
        Assert.Equal(NoteCount - 1, session.Review.Left);
    }

    [Fact]
    public void Change_LengthMakesTheNoteSure()
    {
        var session = Start();
        var note = session.First;

        var result = session.Review.Change(note, new SetLengthCommand([session.Review.PositionOf(note)!], Duration.Eighth));

        Assert.True(result.Success, result.Message);
        Assert.Equal(Duration.Eighth, session.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Duration);
        Assert.Equal(NoteCount - 1, session.Review.Left);
    }

    [Fact]
    public void Change_UndoTakesBackTheChangeAndTheMark()
    {
        var session = Start();
        var before = session.Saved;
        var note = session.First;
        session.Review.Change(note, new SetFretCommand(session.Review.PositionOf(note)!, note.String, 7));

        session.History.Undo();

        Assert.True(before.SequenceEqual(session.Saved));
        Assert.Equal(NoteCount, session.Review.Left);
    }

    [Fact]
    public void Change_ARefusedChangeKeepsTheNoteUnsure()
    {
        var session = Start();
        var note = session.First;

        var result = session.Review.Change(note, new SetFretCommand(session.Review.PositionOf(note)!, 9, 7));

        Assert.False(result.Success);
        Assert.Equal(NoteCount, session.Review.Left);
        Assert.Equal(0, session.History.UndoSteps);
    }

    [Fact]
    public void AcceptAll_MakesEveryNoteSureAndSaysChecked()
    {
        var session = Start();
        var before = session.Saved;

        var result = session.Review.AcceptAll();

        Assert.True(result.Success, result.Message);
        Assert.Equal(0, session.Review.Left);
        Assert.True(session.Review.Check.Checked);
        Assert.Empty(session.Review.Check.UnsureNotes);
        Assert.True(before.SequenceEqual(session.Saved));
    }

    [Fact]
    public void AcceptAll_UndoBringsEveryNoteBack()
    {
        var session = Start();
        session.Review.AcceptAll();

        session.History.Undo();

        Assert.Equal(NoteCount, session.Review.Left);
        Assert.False(session.Review.Check.Checked);
        Assert.Equal(session.First, session.Review.Current);
    }

    [Fact]
    public void AcceptAll_IsAvailableWithOneNoteLeftAndRefusedWithNone()
    {
        var session = Start();
        session.Review.Keep(session.First);
        session.Review.Keep(session.First);

        Assert.True(session.Review.AcceptAll().Success);
        Assert.False(session.Review.AcceptAll().Success);
    }

    [Fact]
    public void Save_WritesTheCheckEntryWithTheCurrentMarks()
    {
        var session = Start();
        session.Review.Keep(session.First);
        string path = Path.Combine(temp.Path, "song.gp");

        string problem = new SongSaver(isDemo: false).Save(session.Score, path, new SaveOptions(AudioCheck: session.Review.Check));

        Assert.Equal("", problem);
        var check = AudioCheckFile.Read(path);
        Assert.NotNull(check);
        Assert.False(check.Checked);
        Assert.Equal(session.Review.UnsureNotes, check.UnsureNotes);
        Assert.Equal("needs checking: 2 notes", AudioCheckFile.SkipReason(path));
        Assert.Equal(NotesInSong, ScoreFacts.CountNotes(ScoreReader.Load(File.ReadAllBytes(path))));
    }

    [Fact]
    public void Save_AtZeroLeftSaysCheckedAndTheSongBecomesNormalInput()
    {
        var session = Start();
        session.Review.AcceptAll();
        string path = Path.Combine(temp.Path, "done.gp");

        string problem = new SongSaver(isDemo: false).Save(session.Score, path, new SaveOptions(AudioCheck: session.Review.Check));

        Assert.Equal("", problem);
        Assert.True(AudioCheckFile.Read(path)?.Checked);
        Assert.Equal("", AudioCheckFile.SkipReason(path));
    }

    [Fact]
    public void Save_ANormalSongGetsNoEntry()
    {
        var score = TestSongs.FromAlphaTex(Song);
        string path = Path.Combine(temp.Path, "normal.gp");

        string problem = new SongSaver(isDemo: false).Save(score, path);

        Assert.Equal("", problem);
        Assert.Null(AudioCheckFile.Read(path));
    }

    [Fact]
    public void Save_AsMidiWritesNoEntry()
    {
        var session = Start();
        string path = Path.Combine(temp.Path, "song.mid");

        string problem = new SongSaver(isDemo: false).Save(session.Score, path, new SaveOptions(AudioCheck: session.Review.Check));

        Assert.Equal("", problem);
        Assert.Null(AudioCheckFile.Read(path));
    }
}
