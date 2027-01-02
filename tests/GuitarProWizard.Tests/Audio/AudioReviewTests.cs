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

    // A piano chord has many notes without a string in one beat, so its marks are told apart by pitch.
    private const string PianoChordSong = "\\title \"T\" . \\track \"K\" \\instrument 0 :4 (c4 e4 g4) d4 e4 f4 |";
    private const string TwoVoiceSong = "\\title \"T\" . \\track \"A\" :4 1.6 3.6 r r | r.1 | \\voice 5.5.4 7.5 r r | r.1 |";
    private const string DrumSong = "\\title \"T\" . \\track \"D\" \\instrument percussion :4 36 42 38 42 |";
    private const int C4 = 60;
    private const int E4 = 64;
    private const int G4 = 67;

    private static List<Beat> BeatsOfFirstBar(Score score, int voice) => score.Tracks[0].Staves[0].Bars[0].Voices[voice].Beats.ToList();

    private static NoteMark MarkOf(Note note) =>
        new(0, 0, (int)note.Beat.PlaybackStart, (int)note.RealValue, note.IsStringed ? (int)note.String : 0, Sure: false, HeardAsPitch: 0, AfterBend: false);

    private static int[] ChordPitches(Score score) => BeatsOfFirstBar(score, 0)[0].Notes.Select(note => (int)note.RealValue).Order().ToArray();

    /// <summary>The first chord of the piano song with marks on its two upper notes.</summary>
    private static Session StartOnAPianoChord()
    {
        var score = TestSongs.FromAlphaTex(PianoChordSong);
        var history = new EditHistory(score);
        var upper = BeatsOfFirstBar(score, 0)[0].Notes.OrderBy(note => note.RealValue).Skip(1).Select(MarkOf).ToList();
        return new Session(score, history, new AudioReview(score, history, upper));
    }

    [Fact]
    public void Keep_OnAPianoChordTakesTheNoteOfThatPitch()
    {
        var session = StartOnAPianoChord();

        var result = session.Review.Keep(session.Second);

        Assert.True(result.Success, result.Message);
        Assert.Equal(E4, Assert.Single(session.Review.UnsureNotes).Pitch);
        Assert.Equal([C4, E4, G4], ChordPitches(session.Score));
    }

    [Fact]
    public void Delete_OnAPianoChordTakesTheNoteOfThatPitch()
    {
        var session = StartOnAPianoChord();

        var result = session.Review.Delete(session.Second);

        Assert.True(result.Success, result.Message);
        Assert.Equal([C4, E4], ChordPitches(session.Score));
        Assert.Equal(E4, Assert.Single(session.Review.UnsureNotes).Pitch);
    }

    [Fact]
    public void ANoteInVoiceTwo_CanBeKeptAndDeleted()
    {
        var score = TestSongs.FromAlphaTex(TwoVoiceSong);
        var history = new EditHistory(score);
        var marks = BeatsOfFirstBar(score, 1).Take(2).Select(beat => MarkOf(beat.Notes[0])).ToList();
        var review = new AudioReview(score, history, marks);

        Assert.True(review.Keep(marks[0]).Success);
        Assert.True(review.Delete(marks[1]).Success);

        Assert.Equal(0, review.Left);
        Assert.Single(BeatsOfFirstBar(score, 1)[0].Notes);
        Assert.Empty(BeatsOfFirstBar(score, 1)[1].Notes);
        Assert.Single(BeatsOfFirstBar(score, 0)[1].Notes);
    }

    [Theory]
    [InlineData(PianoChordSong, 0, true)]
    [InlineData(DrumSong, 0, false)]
    [InlineData(Song, 1, false)]
    public void IsPianoNote_IsTrueForAPianoNoteOnly(string alphaTex, int stringNumber, bool expected)
    {
        var score = TestSongs.FromAlphaTex(alphaTex);
        var review = new AudioReview(score, new EditHistory(score), []);

        Assert.Equal(expected, review.IsPianoNote(new NoteMark(0, 0, 0, C4, stringNumber, Sure: false, HeardAsPitch: 0, AfterBend: false)));
    }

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

    private static int[] NotesInBeats(Score score, int bar) =>
        score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats.Select(beat => beat.Notes.Count).ToArray();

    [Theory]
    // Over a bar line.
    [InlineData(":4 0.6 2.6 :2 3.6 | :4 -.6 5.6 5.6 5.6 |", new[] { 1, 1, 0 }, new[] { 0, 1, 1, 1 })]
    // Three tied parts.
    [InlineData(":4 0.6 2.6 3.6 -.6 | -.6 5.6 5.6 5.6 |", new[] { 1, 1, 0, 0 }, new[] { 0, 1, 1, 1 })]
    public void Delete_ATiedNoteTakesEveryNoteHeldFromIt_AndUndoBringsAllBack(string bars, int[] firstBar, int[] secondBar)
    {
        var session = Start("\\title \"T\" . " + bars);
        var before = session.Saved;

        var result = session.Review.Delete(session.Second);

        Assert.True(result.Success, result.Message);
        Assert.Equal(firstBar, NotesInBeats(session.Score, 0));
        Assert.Equal(secondBar, NotesInBeats(session.Score, 1));
        Assert.Equal(NoteCount - 1, session.Review.Left);

        session.History.Undo();
        Assert.True(before.SequenceEqual(session.Saved));
        Assert.Equal(NoteCount, session.Review.Left);
    }

    [Fact]
    public void Delete_ANoteHeldFromAnEarlierOne_LeavesTheEarlierNote()
    {
        var session = Start("\\title \"T\" . :4 0.6 3.6 -.6 -.6 | 5.6 5.6 5.6 5.6 |");
        var before = session.Saved;

        var result = session.Review.Delete(session.Second);

        Assert.True(result.Success, result.Message);
        Assert.Equal([1, 1, 0, 0], NotesInBeats(session.Score, 0));
        Assert.Null(session.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[1].Notes[0].TieDestination);

        session.History.Undo();
        Assert.True(before.SequenceEqual(session.Saved));
    }

    [Fact]
    public void Delete_OneTiedNoteOfAChordLeavesTheOthers()
    {
        var session = Start("\\title \"T\" . :4 (0.6 2.5) -.6 3.6 0.6 | 5.6 5.6 5.6 5.6 |");

        var result = session.Review.Delete(session.First);

        Assert.True(result.Success, result.Message);
        Assert.Equal([1, 0, 1, 1], NotesInBeats(session.Score, 0));
        Assert.Equal(2, (int)session.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0].Fret); // the 2 on the string above stays
    }

    /// <summary>The beat of an unsure note, as the Editor's cursor finds it.</summary>
    private static BeatPosition PlaceOf(Score score, NoteMark mark) => BeatPosition.Of(AudioReview.FindNote(score, mark)!.Beat);

    [Fact]
    public void Change_FretMakesTheNoteSure()
    {
        var session = Start();
        var note = session.First;

        var result = session.History.Do(new SetFretCommand(PlaceOf(session.Score, note), note.String, 7));

        Assert.True(result.Success, result.Message);
        Assert.Equal(7, session.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0].Fret);
        Assert.Equal(NoteCount - 1, session.Review.Left);
    }

    [Fact]
    public void Change_PitchMakesTheNoteSure()
    {
        var session = Start();
        var note = session.First;

        var result = session.History.Do(new SetPitchCommand(PlaceOf(session.Score, note), note.Pitch + 2, note.String));

        Assert.True(result.Success, result.Message);
        Assert.Equal(note.Pitch + 2, session.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0].RealValue);
        Assert.Equal(NoteCount - 1, session.Review.Left);
    }

    [Fact]
    public void Change_LengthMakesTheNoteSure()
    {
        var session = Start();
        var note = session.First;

        var result = session.History.Do(new SetLengthCommand([PlaceOf(session.Score, note)], Duration.Eighth));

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
        session.History.Do(new SetFretCommand(PlaceOf(session.Score, note), note.String, 7));

        session.History.Undo();

        Assert.True(before.SequenceEqual(session.Saved));
        Assert.Equal(NoteCount, session.Review.Left);
    }

    [Fact]
    public void Change_ARefusedChangeKeepsTheNoteUnsure()
    {
        var session = Start();
        var note = session.First;

        var result = session.History.Do(new SetFretCommand(PlaceOf(session.Score, note), 9, 7));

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
