using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Split voices into tracks and Remove voice keep the sound, volume and pan changes of the track, whichever voice they stand on.</summary>
[Collection(AlphaTabCollection.Name)]
public class SplitVoiceSoundTests
{
    private const string Guitar = "\\title \"T\" . \\track \"G\" :4 3.6 5.1 3.6 5.1 | 3.6 5.1 3.6 5.1 | 3.6 5.1 3.6 5.1 | 3.6 5.1 3.6 5.1 |";
    private const string Drums = "\\title \"T\" . \\track \"D\" \\instrument percussion :4 36 42 38 42 | 36 42 38 42 | 36 42 38 42 | 36 42 38 42 |";

    /// <summary>Bars 1, 2 and 4 have notes in voice 2; in bar 3 it is silent.</summary>
    private static Score TwoVoices(string song)
    {
        var score = TestSongs.FromAlphaTex(song);
        List<(int Bar, int Beat)> places = [(0, 1), (0, 3), (1, 1), (1, 3), (3, 1), (3, 3)];
        var moved = places.Select(place => new SelectedItem(new BeatPosition(0, 0, place.Bar, 0, place.Beat), null)).ToList();
        Assert.True(new MoveToVoiceCommand(moved, 2).Apply(score).Success);
        return score;
    }

    private static void Add(Score score, int bar, int voice, AutomationType type, double value) =>
        score.Tracks[0].Staves[0].Bars[bar].Voices[voice].Beats[0].Automations.Add(new Automation { Type = type, Value = value });

    private static string Sounds(Score score, int track) => string.Join(" / ", SoundCarrier.ReadSoundsAtBarStarts(score.Tracks[track])
        .Select(bar => string.Join(",", bar.OrderBy(sound => sound.Key).Select(sound => $"{sound.Key}={sound.Value}"))));

    [Theory]
    [InlineData(Guitar, AutomationType.Instrument)]
    [InlineData(Guitar, AutomationType.Balance)]
    [InlineData(Drums, AutomationType.Volume)]
    public void SplitVoices_TheNewTrackHasTheSameChanges(string song, AutomationType type)
    {
        var score = TwoVoices(song);
        Add(score, 1, 0, type, 12);
        Add(score, 2, 0, AutomationType.Volume, 7);
        string expected = Sounds(score, 0);
        var command = new SplitVoicesIntoTracksCommand(0);
        var before = EditTestHelper.SavedContent(score);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(expected, Sounds(score, 0));
        Assert.Equal(expected, Sounds(score, 1));
        // A Guitar Pro file does not keep volume and pan changes, so both tracks are compared as they come back from one.
        var saved = TestSongs.RoundTrip(score);
        Assert.Equal(Sounds(saved, 0), Sounds(saved, 1));
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    public static TheoryData<string> Commands => new() { "split", "remove" };

    [Theory]
    [MemberData(nameof(Commands))]
    public void AChangeOnVoiceTwo_StaysInTheOldTrack(string name)
    {
        var score = TwoVoices(Guitar);
        Add(score, 1, 1, AutomationType.Instrument, 40);
        string expected = Sounds(score, 0);
        IEditCommand command = name == "split" ? new SplitVoicesIntoTracksCommand(0) : new RemoveVoiceCommand(new BeatPosition(0, 0, 0, 0, 0), 4, 2);
        var before = EditTestHelper.SavedContent(score);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(expected, Sounds(score, 0));
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }
}
