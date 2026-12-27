using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>The colour chosen for a track is also the colour of its faint notes and of its mark in the track list; MIDI keys held while the roll is hidden are forgotten.</summary>
public class RollChosenColourTests
{
    [Fact]
    public void ATrackWithAChosenColour_TakesIt_AndTheOthersKeepTheirs()
    {
        var light = RollColours.Light;
        int?[] chosen = [null, 3, null];

        Assert.Equal(RollTrackColours.Of(3, light), RollTrackColours.Of(1, chosen, light));
        Assert.Equal(RollTrackColours.Of(0, light), RollTrackColours.Of(0, chosen, light));
        Assert.Equal(RollTrackColours.Of(2, light), RollTrackColours.Of(2, chosen, light));
        Assert.Equal(RollTrackColours.Of(5, light), RollTrackColours.Of(5, chosen, light));
        Assert.Equal(RollTrackColours.Of(1, light), RollTrackColours.Of(1, null, light));
    }

    [Fact]
    public void TheWindow_GivesTheChosenColours_ToTheFaintNotesAndTheTrackList()
    {
        string roll = AppSource.File("ViewModels", "PianoRollViewModel.cs");
        string tracks = AppSource.File("ViewModels", "PianoRollViewModel.Tracks.cs");

        Assert.Contains("ChosenColours = RollTrackColours.ChosenIn(screen.Score),", roll);
        Assert.Contains("RollTrackColours.Of(track, RollTrackColours.ChosenIn(screen!.Score), colours)", tracks);
    }

    [Fact]
    public void MidiKeysHeldWhileTheRollIsHidden_OrOfAPulledOutDevice_AreForgotten()
    {
        string midi = AppSource.File("ViewModels", "PianoRollViewModel.MidiInput.cs");

        Assert.Contains("MidiInputHub.DeviceLost += OnMidiDeviceLost;", midi);
        Assert.Contains("MidiInputHub.DeviceLost -= OnMidiDeviceLost;", midi);
        Assert.Contains("ForgetHeldMidiKeys();", AppSource.Method(midi, "private void OnMidiDeviceLost("));
        Assert.Contains("midiEntry.Reset();", AppSource.Method(midi, "private void ForgetHeldMidiKeys("));
    }
}
