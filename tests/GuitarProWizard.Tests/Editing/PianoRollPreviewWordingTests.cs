using GuitarProWizard.Core.Editing;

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
    [InlineData("1", "1 note moves by 1 grid step (whole note).")]
    [InlineData("2", "1 note moves by 2 grid steps (whole note).")]
    public void NudgePreview_SaysOneGridStepInTheSingular(string amount, string expected)
    {
        string preview = PreviewOf("exact-nudge", OpenWithNotesSelected(1), ("unit", "Grid steps"), ("amount", amount));
        Assert.StartsWith(expected, preview, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1, "1 note becomes the root of an Augmented chord.")]
    [InlineData(2, "2 notes become the root of an Augmented chord.")]
    public void BuildChordPreview_PicksTheVerbFromTheCountAndAnBeforeAVowel(int count, string expected) =>
        Assert.Equal(expected, PreviewOf("build-chord", OpenWithNotesSelected(count), ("chord", "Augmented")));
}
