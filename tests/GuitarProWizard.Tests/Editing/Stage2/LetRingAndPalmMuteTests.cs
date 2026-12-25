using System.Text;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Loading;

namespace GuitarProWizard.Tests.Editing.Stage2;

/// <summary>
/// Let ring and palm mute are marks of the notes: the beat has one when a note of it has it, and a rest has one while the notes before and after it do.
/// </summary>
public class LetRingAndPalmMuteTests
{
    private const string PalmMute = "pm";
    private const string LetRing = "lr";
    private const string Plain = "3.6 3.6 3.6 3.6";

    private static EditorScreen Open(string firstBar, string secondBar = Plain) =>
        new(new EditorSong(TestSongs.FromAlphaTex($"\\title \"T\" . :4 {firstBar} | {secondBar} |"), "", SongPlace.New, [], []));

    private static Beat BeatAt(EditorScreen screen, int bar, int beat) => screen.Score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[beat];

    private static bool Has(Note note, string mark) => mark == LetRing ? note.IsLetRing : note.IsPalmMute;

    private static bool Has(Beat beat, string mark) => mark == LetRing ? beat.IsLetRing : beat.IsPalmMute;

    private static List<bool> NoteMarksOf(Beat beat, string mark) => [.. beat.Notes.Select(note => Has(note, mark))];

    private static List<(bool LetRing, bool PalmMute)> BeatMarks(Score score) =>
        [.. score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).Select(beat => (beat.IsLetRing, beat.IsPalmMute))];

    private static void AssertMarksAsAfterReopening(Score score) => Assert.Equal(BeatMarks(TestSongs.RoundTrip(score)), BeatMarks(score));

    private static string ToolFor(string mark) => mark == LetRing ? "let-ring" : "palm-mute";

    private static EditResult PressKeyOn(EditorScreen screen, Note note, string mark)
    {
        screen.Selection.SelectNote(note);
        var tool = EditorTools.Registry.ForId(ToolFor(mark))!;
        return tool.Run(screen, ToolValues.Defaults(tool.Fields));
    }

    private static void ClearTechniquesOf(EditorScreen screen, Note note)
    {
        screen.Selection.SelectNote(note);
        var result = screen.Apply(new ClearTechniquesCommand(screen.Selection.Items));
        Assert.True(result.Success, result.Message);
    }

    private static void AssertUndoGivesTheSongBack(EditorScreen screen, Dictionary<string, string> before, List<(bool, bool)> marksBefore)
    {
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        Assert.Equal(marksBefore, BeatMarks(screen.Score));
    }

    [Theory]
    [InlineData(LetRing, "delete")]
    [InlineData(PalmMute, "delete")]
    [InlineData(LetRing, "insert")]
    [InlineData(PalmMute, "duplicate")]
    public void RestsBesideChangedBars_HaveTheLineOfAReopenedSong_AlsoAfterUndo(string mark, string change)
    {
        var screen = Open($"3.6{{{mark}}} r r r", $"r r r r | 3.6{{{mark}}} r r r | r r r r");
        Assert.True(screen.Apply(new SetSectionCommand(2, new SectionMarker("A", ""))).Success);
        IEditCommand command = change switch
        {
            "delete" => new DeleteBarsCommand(2, 2),
            "insert" => new InsertBarsCommand(1, 1),
            _ => new DuplicateSectionCommand(2),
        };
        var before = EditTestHelper.SavedContent(screen.Score);
        var marksBefore = BeatMarks(screen.Score);

        var result = screen.Apply(command);

        Assert.True(result.Success, result.Message);
        AssertMarksAsAfterReopening(screen.Score);
        AssertUndoGivesTheSongBack(screen, before, marksBefore);
        AssertMarksAsAfterReopening(screen.Score);
    }

    [Theory]
    [InlineData(PalmMute)]
    [InlineData(LetRing)]
    public void ClearTechniques_OnTheMarkedNoteOfAChord_LeavesTheOtherNoteWithoutAMark(string mark)
    {
        var screen = Open($"(3.6{{{mark}}} 4.5) r r r");
        var chord = BeatAt(screen, 0, 0);
        var before = EditTestHelper.SavedContent(screen.Score);
        var marksBefore = BeatMarks(screen.Score);

        ClearTechniquesOf(screen, chord.Notes[0]);

        Assert.Equal([false, false], NoteMarksOf(chord, mark));
        Assert.All(screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats, beat => Assert.False(Has(beat, mark)));
        AssertUndoGivesTheSongBack(screen, before, marksBefore);
    }

    [Theory]
    [InlineData(PalmMute)]
    [InlineData(LetRing)]
    public void TheKey_OnTheMarkedNoteOfAChord_LeavesTheOtherNoteWithoutAMark(string mark)
    {
        var screen = Open($"(3.6{{{mark}}} 4.5) r r r");
        var chord = BeatAt(screen, 0, 0);
        var before = EditTestHelper.SavedContent(screen.Score);
        var marksBefore = BeatMarks(screen.Score);

        var result = PressKeyOn(screen, chord.Notes[0], mark);

        Assert.True(result.Success, result.Message);
        Assert.Equal([false, false], NoteMarksOf(chord, mark));
        Assert.False(Has(chord, mark));
        AssertMarksAsAfterReopening(screen.Score);
        AssertUndoGivesTheSongBack(screen, before, marksBefore);
    }

    [Theory]
    [InlineData(PalmMute)]
    [InlineData(LetRing)]
    public void TheKey_OnThePlainNoteOfAChord_MarksIt_AndTheOtherNoteKeepsItsMark(string mark)
    {
        var screen = Open($"(3.6{{{mark}}} 4.5) 3.6 3.6 3.6");
        var chord = BeatAt(screen, 0, 0);
        var rollNotes = RollKeyEdits.EditedNotes(RollModel.Build(screen.Score, 0, 0, 0)).Take(2).ToList();
        Assert.Single(rollNotes, note => mark == LetRing ? note.IsLetRing : note.IsPalmMute);
        var before = EditTestHelper.SavedContent(screen.Score);
        var marksBefore = BeatMarks(screen.Score);

        var result = PressKeyOn(screen, chord.Notes[1], mark);

        Assert.True(result.Success, result.Message);
        Assert.Equal([true, true], NoteMarksOf(chord, mark));
        AssertUndoGivesTheSongBack(screen, before, marksBefore);
    }

    [Fact]
    public void PalmMuteOff_AndThenClearTechniques_LeavesBothNotesPlain()
    {
        var screen = Open("(3.6{pm} 4.5{ac}) 3.6 3.6 3.6");
        var chord = BeatAt(screen, 0, 0);

        Assert.True(PressKeyOn(screen, chord.Notes[0], PalmMute).Success);
        ClearTechniquesOf(screen, chord.Notes[1]);

        Assert.Equal([false, false], NoteMarksOf(chord, PalmMute));
        Assert.False(chord.IsPalmMute);
    }

    [Theory]
    [InlineData(PalmMute)]
    [InlineData(LetRing)]
    public void DeletingTheMarkedNote_LeavesNoMarkOnTheBeat(string mark)
    {
        var screen = Open($"(3.6{{{mark}}} 4.5) 3.6 3.6 3.6");
        var chord = BeatAt(screen, 0, 0);
        var before = EditTestHelper.SavedContent(screen.Score);
        var marksBefore = BeatMarks(screen.Score);
        screen.Selection.SelectNote(chord.Notes[0]);

        var result = screen.Apply(new DeleteSelectionCommand(screen.Selection.Items));

        Assert.True(result.Success, result.Message);
        Assert.False(Has(BeatAt(screen, 0, 0), mark));
        AssertUndoGivesTheSongBack(screen, before, marksBefore);
    }

    [Theory]
    [InlineData("P.M.", PalmMute)]
    [InlineData("LetRing", LetRing)]
    public void AMusicXmlChordWithTheLine_HasTheMarkOnBothNotes(string words, string mark)
    {
        string direction = $"<direction><direction-type><words>{words}</words></direction-type><direction-type><dashes type=\"start\"/></direction-type></direction>";
        static string Pitch(string step) => $"<pitch><step>{step}</step><octave>3</octave></pitch><duration>4</duration><voice>1</voice><type>whole</type>";
        string song = "<?xml version=\"1.0\" encoding=\"utf-8\"?><score-partwise version=\"4.0\">"
            + "<part-list><score-part id=\"P1\"><part-name>Guitar</part-name></score-part></part-list><part id=\"P1\"><measure number=\"1\">"
            + "<attributes><divisions>1</divisions><time><beats>4</beats><beat-type>4</beat-type></time></attributes>" + direction
            + "<note>" + Pitch("C") + "</note><note><chord/>" + Pitch("E") + "</note></measure></part></score-partwise>";

        var score = ScoreReader.Load(Encoding.UTF8.GetBytes(song));

        var chord = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];
        Assert.True(Has(chord, mark));
        Assert.Equal([true, true], NoteMarksOf(chord, mark));
    }

    [Fact]
    public void ARingingNoteBeforeRests_AndAPlainNoteAfterThem_LeaveTheRestsWithoutTheMark()
    {
        var screen = Open("3.6 3.6 3.6 3.6{lr}", "r r 5.6 3.6");

        ChangeFretOfFirstNote(screen);

        Assert.False(BeatAt(screen, 1, 0).IsLetRing);
        Assert.False(BeatAt(screen, 1, 1).IsLetRing);
        AssertMarksAsAfterReopening(screen.Score);
        Assert.True(screen.Undo().Success);
        Assert.False(BeatAt(screen, 1, 0).IsLetRing);
        AssertMarksAsAfterReopening(screen.Score);
    }

    [Theory]
    [InlineData("r r 5.6{lr} 3.6")]
    [InlineData("r r r r")]
    public void RestsBetweenRingingNotes_OrAfterTheLastOne_KeepTheMark(string secondBar)
    {
        var screen = Open("3.6 3.6 3.6 3.6{lr}", secondBar);

        ChangeFretOfFirstNote(screen);

        Assert.True(BeatAt(screen, 1, 0).IsLetRing);
        Assert.True(BeatAt(screen, 1, 1).IsLetRing);
        AssertMarksAsAfterReopening(screen.Score);
        Assert.True(screen.Undo().Success);
        Assert.True(BeatAt(screen, 1, 1).IsLetRing);
        AssertMarksAsAfterReopening(screen.Score);
    }

    [Fact]
    public void TheNoteAfterRestsAtTheEndOfTheBarBefore_MadePlainAndRingingAgain_TakesTheMarkOfThemAndGivesItBack()
    {
        var screen = Open("3.6{lr} r r r", "5.6{lr} 3.6 3.6 3.6");
        var first = BeatAt(screen, 1, 0).Notes[0];
        var marksBefore = BeatMarks(screen.Score);

        Assert.True(PressKeyOn(screen, first, LetRing).Success);

        Assert.False(BeatAt(screen, 0, 1).IsLetRing);
        Assert.False(BeatAt(screen, 0, 3).IsLetRing);
        AssertMarksAsAfterReopening(screen.Score);

        Assert.True(PressKeyOn(screen, first, LetRing).Success);

        Assert.Equal(marksBefore, BeatMarks(screen.Score));
        AssertMarksAsAfterReopening(screen.Score);
        Assert.True(screen.Undo().Success);
        Assert.True(screen.Undo().Success);
        Assert.Equal(marksBefore, BeatMarks(screen.Score));
    }

    private static void ChangeFretOfFirstNote(EditorScreen screen)
    {
        var result = screen.Apply(new TestEditCommand(0, 0, 0, beat => beat.Notes[0].Fret = 5, "Fret"));
        Assert.True(result.Success, result.Message);
    }
}
