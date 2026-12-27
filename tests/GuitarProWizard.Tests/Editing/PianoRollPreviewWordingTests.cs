using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Tests.Editing;

/// <summary>The sentences under the roll's tool settings agree with the number of selected notes ("1 note gets", "2 notes get", "an Augmented chord").</summary>
public sealed class PianoRollPreviewWordingTests
{
    private const string TwoNotes = "\\title \"Roll\" . :4 3.6 5.6 |";

    private static EditorScreen OpenWithNotesSelected(int count)
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(TwoNotes), "", SongPlace.New, [], []));
        var notes = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.SelectMany(beat => beat.Notes).Take(count).ToList();
        screen.Selection.SelectNotes(notes);
        return screen;
    }

    private static string PreviewOf(string toolId, EditorScreen screen, params (string Key, string Value)[] changes)
    {
        var tool = EditorTools.Registry.All.Single(candidate => candidate.Id == toolId);
        var values = changes.Aggregate(ToolValues.Defaults(tool.Fields), (current, change) => current.With(change.Key, change.Value));
        return tool.Preview!(screen, values);
    }

    [Theory]
    [InlineData(1, "1 note gets the pitch C4.")]
    [InlineData(2, "2 notes get the pitch C4.")]
    public void SetPitchPreview_PicksTheVerbFromTheCount(int count, string expected) =>
        Assert.Equal(expected, PreviewOf("set-pitch", OpenWithNotesSelected(count), ("pitch", "C4")));

    [Theory]
    [InlineData(1, "1 note is cut into 2 even parts each.")]
    [InlineData(2, "2 notes are cut into 2 even parts each.")]
    public void ChopPreview_PicksTheVerbFromTheCount(int count, string expected) =>
        Assert.Equal(expected, PreviewOf("chop-notes", OpenWithNotesSelected(count), ("parts", "2")));

    [Theory]
    [InlineData(1, "80", "1 note sounds 80% of its written length.")]
    [InlineData(2, "80", "2 notes sound 80% of their written length.")]
    public void PercentPreview_PicksTheVerbAndThePossessiveFromTheCount(int count, string percent, string expected) =>
        Assert.Equal(expected, PreviewOf("fixed-length-percent", OpenWithNotesSelected(count), ("percent", percent)));

    [Theory]
    [InlineData("1", "1 note moves by 1 grid step.")]
    [InlineData("2", "1 note moves by 2 grid steps.")]
    public void NudgePreview_SaysOneGridStepInTheSingular(string amount, string expected)
    {
        string preview = PreviewOf("exact-nudge", OpenWithNotesSelected(1), ("unit", "Grid steps"), ("amount", amount));
        Assert.StartsWith(expected, preview, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1, "Whole note", "1 note moves to 3.1.0. 960 ticks = a quarter note.")]
    [InlineData(1, "End only", "1 note moves to 3.1.0 (end only). 960 ticks = a quarter note.")]
    [InlineData(4, "Whole note", "The first of 4 notes moves to 3.1.0, the others keep their distance. 960 ticks = a quarter note.")]
    [InlineData(4, "End only", "The first end of 4 notes moves to 3.1.0, the others keep their distance. 960 ticks = a quarter note.")]
    public void NudgePreview_OfAnExactPlace_SaysThatOnlyTheFirstNoteGoesThere(int count, string part, string expected)
    {
        var screen = OpenFourNotes(count);

        Assert.Equal(expected, PreviewOf("exact-nudge", screen, ("unit", "Exact position"), ("position", "3.1.0"), ("part", part)));
    }

    [Fact]
    public void Nudge_OfFourNotesToAnExactPlace_PutsTheFirstOneThere_AsItsPreviewSays()
    {
        const long barTicks = 3840;
        var screen = OpenFourNotes(4);
        var tool = EditorTools.Registry.All.Single(candidate => candidate.Id == "exact-nudge");
        var values = ToolValues.Defaults(tool.Fields).With("unit", "Exact position").With("position", "3.1.0");

        var result = tool.Run(screen, values);

        Assert.True(result.Success, result.Message);
        var starts = RollModel.Build(screen.Score, 0, 0).NotesIn(0, 4 * barTicks, 0, 127).Select(note => note.WrittenStart).Order();
        Assert.Equal([2 * barTicks, (2 * barTicks) + 960, (2 * barTicks) + 1920, (2 * barTicks) + 2880], starts);
    }

    private static EditorScreen OpenFourNotes(int selected)
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex("\\title \"Roll\" . :4 3.6 5.6 7.6 8.6 | r.1 | r.1 | r.1 |"), "", SongPlace.New, [], []));
        screen.Selection.SelectNotes([.. screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.SelectMany(beat => beat.Notes).Take(selected)]);
        return screen;
    }

    [Theory]
    [InlineData(1, "1 note becomes the root of an Augmented chord.")]
    [InlineData(2, "2 notes become the root of an Augmented chord.")]
    public void BuildChordPreview_PicksTheVerbFromTheCountAndAnBeforeAVowel(int count, string expected) =>
        Assert.Equal(expected, PreviewOf("build-chord", OpenWithNotesSelected(count), ("chord", "Augmented")));
}
