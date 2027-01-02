using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A song that begins with a grace note keeps the place of its opening sound after an edit in bar 1 and Undo.</summary>
[Collection(AlphaTabCollection.Name)]
public class GraceOpeningSoundTests
{
    private const string Bars = "3.6.8{gr} 5.6.2 7.6.2 | 1.6.1 |";

    private static Score Open()
    {
        var score = TestSongs.FromAlphaTex(Song(Bars));
        var first = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];
        if (first.Automations.All(change => change.Type != AutomationType.Instrument))
        {
            first.Automations.Add(new Automation { Type = AutomationType.Instrument, Value = 25 });
        }

        return TestSongs.RoundTrip(score);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void AnEditInBarOneAndUndo_GiveTheSameSavedContent(int beat)
    {
        var score = Open();
        var history = new EditHistory(score);
        var before = EditTestHelper.SavedContent(score);

        Assert.True(history.Do(new SetFretCommand(Beat(0, beat), 1, 9)).Success);
        history.Undo();

        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void TheOpeningSound_IsOnTheGraceNoteAlone_AlsoAfterAnEdit_AndASave()
    {
        var score = Open();
        Assert.True(new SetFretCommand(Beat(0, 1), 1, 9).Apply(score).Success);

        Assert.Equal("1 0 0", SoundMarks(score));
        Assert.Equal("1 0 0", SoundMarks(TestSongs.RoundTrip(score)));
    }

    private static string SoundMarks(Score score) => string.Join(" ", score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats
        .Select(beat => beat.Automations.Count(change => change.Type == AutomationType.Instrument)));
}
