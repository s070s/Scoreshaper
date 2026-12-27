using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;
using Note = AlphaTab.Model.Note;

namespace GuitarProWizard.Tests.Editing;

public class SoloizeCommandTests
{
    // Voice 1 has F2 (fret 1 on string 6) from the 2nd beat for two beats; voice 2 has D3 (fret 5 on string 5) for the whole bar. The notes sound together.
    private const string TwoVoices = "r.4 1.6.2 r.4 | 3.6.1 | \\voice 5.5.1 | r.1 |";

    private static SoloizeCommand Soloize(SoloizeKeep keep)
    {
        var score = TestSongs.FromAlphaTex(Song(TwoVoices));
        var items = ScoreFacts.AllNotes(score).Select(note => new SelectedItem(BeatPosition.Of(note.Beat), null));
        return new SoloizeCommand([.. items], keep);
    }

    private static Score Open() => TestSongs.FromAlphaTex(Song(TwoVoices));

    private static List<(int Voice, int Bar, int Beat, int String, int Fret)> NotesOf(Score score) =>
        [.. ScoreFacts.AllNotes(score).OrderBy(note => note.Beat.Voice.Bar.Index).ThenBy(note => note.Beat.Voice.Index)
            .Select(note => ((int)note.Beat.Voice.Index, (int)note.Beat.Voice.Bar.Index, (int)note.Beat.Index, (int)note.String, (int)note.Fret))];

    private static EditResult Run(Score score, SoloizeKeep keep)
    {
        var items = ScoreFacts.AllNotes(score).Where(note => note.Beat.Voice.Bar.Index == 0).Select(note => new SelectedItem(BeatPosition.Of(note.Beat), null));
        return new SoloizeCommand([.. items], keep).Apply(score);
    }

    private static List<bool> IsRest(Score score, int voice) => [.. score.Tracks[0].Staves[0].Bars[0].Voices[voice].Beats.Select(beat => beat.Notes.Count == 0)];

    [Fact]
    public void Highest_KeepsTheHigherNoteAndLeavesARestOfTheSameLength()
    {
        var score = Open();

        Assert.True(Run(score, SoloizeKeep.Highest).Success);

        Assert.Equal([(1, 0, 0, 2, 5), (0, 1, 0, 1, 3)], NotesOf(score));
        Assert.Equal([true, true, true], IsRest(score, 0));
        Assert.Equal([4, 2, 4], score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Select(beat => (int)beat.Duration).ToList());
    }

    [Fact]
    public void Lowest_KeepsTheLowerNote()
    {
        var score = Open();

        Assert.True(Run(score, SoloizeKeep.Lowest).Success);

        Assert.Equal([(0, 0, 1, 1, 1), (0, 1, 0, 1, 3)], NotesOf(score));
        Assert.Equal([true], IsRest(score, 1));
    }

    [Fact]
    public void Loudest_KeepsTheNoteWithTheHigherVelocity()
    {
        var score = Open();
        var quiet = ScoreFacts.AllNotes(score).First(note => note.Beat.Voice.Index == 1 && note.Beat.Voice.Bar.Index == 0);
        var loud = ScoreFacts.AllNotes(score).First(note => note.Beat.Voice.Index == 0 && note.Beat.Voice.Bar.Index == 0);
        NotePerformances.Set(quiet, new NotePerformance(Velocity: 40));
        NotePerformances.Set(loud, new NotePerformance(Velocity: 100));

        Assert.True(Run(score, SoloizeKeep.Loudest).Success);

        Assert.Equal([(0, 0, 1, 1, 1), (0, 1, 0, 1, 3)], NotesOf(score));
    }

    [Fact]
    public void FirstStarted_KeepsTheNoteThatStartedFirst_EvenWhenItIsHigherOrLower()
    {
        var score = Open();

        Assert.True(Run(score, SoloizeKeep.FirstStarted).Success);

        Assert.Equal([(1, 0, 0, 2, 5), (0, 1, 0, 1, 3)], NotesOf(score));
    }

    [Fact]
    public void ANoteChordKeepsOneNote_AndTheBarKeepsItsRhythm()
    {
        var score = TestSongs.FromAlphaTex(Song("(0.6 2.5 2.4).4 3.6 5.6 7.6 |"));
        var all = new SoloizeCommand([new SelectedItem(Beat(0, 0), null)], SoloizeKeep.Lowest);

        Assert.True(all.Apply(score).Success);

        var beat = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];
        Assert.Equal([(0, 1)], beat.Notes.Select(note => ((int)note.Fret, (int)note.String)).ToList());
        Assert.Equal(4, score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Count);
    }

    [Fact]
    public void UndoRestoresTheNotesExactly_AndNotesThatDoNotSoundTogetherAreRefused()
    {
        EditTestHelper.AssertUndoRestoresBytes(Open(), Soloize(SoloizeKeep.Highest));
        AssertRefused(Song("1.6 2.6 3.6 4.6 |"), new SoloizeCommand([new SelectedItem(Beat(0, 0), null), new SelectedItem(Beat(0, 1), null)], SoloizeKeep.Highest),
            "No selected notes sound together, so nothing was changed.");
        AssertRefused(Song("1.6 2.6 3.6 4.6 |"), new SoloizeCommand([], SoloizeKeep.Highest), "Nothing is selected.");
    }

    [Fact]
    public void OnlyTheSelectedNotesAreChanged()
    {
        var score = Open();
        var selected = ScoreFacts.AllNotes(score).First(note => note.Beat.Voice.Index == 0 && note.Beat.Voice.Bar.Index == 0);

        var result = new SoloizeCommand([new SelectedItem(BeatPosition.Of(selected.Beat), null)], SoloizeKeep.Highest).Apply(score);

        Assert.False(result.Success);
        Assert.Equal(3, ScoreFacts.AllNotes(score).Count());
    }

    [Fact]
    public void Lowest_PicksAmongTheSoundingNotes_AndABeatOfMutedNotesStays()
    {
        var score = TestSongs.FromAlphaTex(Song("(0.6{x} 5.5) (0.6{x} 0.5{x}) r.2 | r.1 |"));

        Assert.True(Run(score, SoloizeKeep.Lowest).Success);

        Assert.Equal([(0, 0, 0, 2, 5), (0, 0, 1, 1, 0), (0, 0, 1, 2, 0)], NotesOf(score).Order().ToList());
    }

    private const string TiedSentence = "The selected notes that sound together are tied, and a tied note is not taken out: remove the tie first.";

    private static EditorScreen OpenChords(string bars)
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(Song(bars)), "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 1);
        return screen;
    }

    private static string PreviewOf(EditorScreen screen) => SoloizeTool.Preview(screen, ToolValues.Defaults(SoloizeTool.Fields));

    [Fact]
    public void ATiedChordAlone_SaysThatItIsTied_InThePreviewAndTheResult()
    {
        var screen = OpenChords("(8.1 10.2).1 | (-.1 -.2).1 |");

        Assert.Equal(TiedSentence, PreviewOf(screen));
        var result = screen.Apply(new SoloizeCommand(screen.Selection.Items, SoloizeKeep.Highest));

        Assert.False(result.Success);
        Assert.Equal(TiedSentence, result.Message);
    }

    [Fact]
    public void APlainAndATiedChord_ThinTheFirst_AndNameTheSecond()
    {
        var screen = OpenChords("(8.1 10.2).2 (8.1 10.2).2 | (-.1 -.2).1 |");

        Assert.EndsWith("Left 1 tied note in bar 1.", PreviewOf(screen), StringComparison.Ordinal);
        var result = screen.Apply(new SoloizeCommand(screen.Selection.Items, SoloizeKeep.Highest));

        Assert.True(result.Success, result.Message);
        Assert.Equal("Left 1 tied note in bar 1.", result.Message);
        Assert.Single(screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes);
    }
}
