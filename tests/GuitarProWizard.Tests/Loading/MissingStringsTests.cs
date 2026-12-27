using AlphaTab.Model;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Tests.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Loading;

/// <summary>Guitar Pro 6 can hold the notes of a guitar by name and octave only; opening the song gives them strings.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class MissingStringsTests
{
    private const string Title = "\\title \"T\" . \\track \"G\" ";
    private const string Chosen = "G: written without strings, so strings and frets were chosen for you.";
    private const string OneLeft = "G: written without strings, so strings and frets were chosen for you; 1 note fits on no string and stays as it is.";

    // E4 and F4 in one beat both lie best on the highest string.
    private const string Plain = Title + ":4 3.6 5.5 (0.1 6.2) 2.4 |";

    private static List<Note> Notes(Score score) => [.. ScoreFacts.AllNotes(score)];

    private static List<int> Pitches(Score score) => [.. Notes(score).Select(note => (int)note.RealValue).Order()];

    private static Beat BeatAt(Score score, int beat) => score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[beat];

    /// <summary>Takes the string and fret off each note, which keeps its name and octave.</summary>
    private static void TakeStringsOff(Score score)
    {
        foreach (var beat in ScoreFacts.AllBeats(score))
        {
            var notes = beat.Notes.ToList();
            var pitches = notes.Select(note => (int)note.RealValue).ToList();
            notes.ForEach(beat.RemoveNote);
            for (int index = 0; index < notes.Count; index++)
            {
                (notes[index].String, notes[index].Fret) = (-1, -1);
                (notes[index].Octave, notes[index].Tone) = (pitches[index] / 12, pitches[index] % 12);
                beat.AddNote(notes[index]);
            }
        }
    }

    private static byte[] WithoutStrings(string alphaTex, Action<Score>? change = null)
    {
        var score = TestSongs.FromAlphaTex(alphaTex);
        TakeStringsOff(score);
        change?.Invoke(score);
        return TestSongs.ToGuitarProBytes(score);
    }

    /// <summary>The first note goes down to C1, below every string.</summary>
    private static void SinkFirstNote(Score score) => (Notes(score)[0].Octave, Notes(score)[0].Tone) = (2, 0);

    private static Score TransposeAndCheck(Score score)
    {
        var plan = new PitchPlan { Semitones = 1 };
        var verifier = PitchVerifier.Before(score, plan);
        Repitcher.Apply(score, plan);
        var reopened = TestSongs.RoundTrip(score);
        Assert.Equal("", verifier.Check(reopened));
        return reopened;
    }

    private static EditResult Staccato(Score score, int beat) =>
        new ArticulationCommand([new SelectedItem(new BeatPosition(0, 0, 0, 0, beat), null)], NoteFlag.Staccato).Apply(score);

    [Fact]
    public void NotesWithoutAString_GetOneAtTheSamePitch_WithOneWarning()
    {
        var expected = Pitches(TestSongs.FromAlphaTex(Plain));

        var score = ScoreReader.Load(WithoutStrings(Plain));

        Assert.All(Notes(score), note => Assert.True(note.IsStringed));
        Assert.Equal(expected, Pitches(score));
        Assert.Equal(2, BeatAt(score, 2).Notes.Select(note => (int)note.String).Distinct().Count());
        Assert.Equal(Chosen, Assert.Single(MissingStringsFixer.WarningsFor(score)));
    }

    [Fact]
    public void ACapo_IsCounted()
    {
        const string capo = Title + "\\capo 2 :4 0.6 3.5 5.1 r |";

        var score = ScoreReader.Load(WithoutStrings(capo));

        Assert.All(Notes(score), note => Assert.True(note.IsStringed && note.Fret >= 0));
        Assert.Equal(Pitches(TestSongs.FromAlphaTex(capo)), Pitches(score));
    }

    [Fact]
    public void TransposedUpASemitone_ThePitchCheckPasses()
    {
        var score = ScoreReader.Load(WithoutStrings(Plain));
        var expected = Pitches(score).Select(pitch => pitch + 1).ToList();

        Assert.Equal(expected, Pitches(TransposeAndCheck(score)));
    }

    [Fact]
    public void AnEditInSuchABar_IsAccepted()
    {
        var score = ScoreReader.Load(WithoutStrings(Plain));

        var result = Staccato(score, 0);

        Assert.True(result.Success, result.Message);
    }

    [Fact]
    public void ANoteTooLowForTheTuning_StaysAsItIs_MovesWithTheSong_AndDoesNotBlockTheBar()
    {
        var score = ScoreReader.Load(WithoutStrings(Plain, SinkFirstNote));

        Assert.False(Notes(score)[0].IsStringed);
        Assert.All(Notes(score).Skip(1), note => Assert.True(note.IsStringed));
        Assert.Equal(OneLeft, Assert.Single(MissingStringsFixer.WarningsFor(score)));
        var result = Staccato(score, 1);
        Assert.True(result.Success, result.Message);
        var expected = Pitches(score).Select(pitch => pitch + 1).ToList();
        Assert.Equal(expected, Pitches(TransposeAndCheck(score)));
    }

    [Fact]
    public void ATiedNote_TakesThePlaceOfTheNoteItHolds()
    {
        var score = ScoreReader.Load(WithoutStrings(Title + ":2 5.5 -.5 |"));

        var notes = Notes(score);
        Assert.True(notes[1].IsTieDestination);
        Assert.Equal((notes[0].String, notes[0].Fret), (notes[1].String, notes[1].Fret));
        Assert.True(notes[0].IsStringed);
    }

    [Fact]
    public void ATiedNoteThatFitsNowhere_StaysTiedAfterAnEdit()
    {
        byte[] bytes = WithoutStrings(Title + ":2 5.5 -.5 |", song => Notes(song).ForEach(note => (note.Octave, note.Tone) = (2, 0)));
        var score = ScoreReader.Load(bytes);
        Assert.True(Notes(score)[1].IsTieDestination);

        var result = Staccato(score, 1);

        Assert.True(result.Success, result.Message);
        Assert.True(Notes(score)[1].IsTieDestination);
    }

    [Fact]
    public void ASongWithStrings_IsLeftAsItIs()
    {
        var score = TestSongs.FromAlphaTex(Plain);
        var before = EditTestHelper.SavedContent(score);

        MissingStringsFixer.Fix(score);

        Assert.Equal(before, EditTestHelper.SavedContent(score));
        Assert.Empty(MissingStringsFixer.WarningsFor(score));
    }

    [Fact]
    public void ARun_ReportsTheWarning()
    {
        var warnings = new List<string>();

        SongProcessor.ReadScore(WithoutStrings(Plain), warnings, out _);

        Assert.Contains(Chosen, warnings);
    }
}
