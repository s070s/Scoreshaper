using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Export;

/// <summary>A fade out or volume swell ends with its note: the next note of the track has the track's volume again.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class FadeVolumeTests
{
    private const string Song = "\\title \"T\" . :4 0.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 |";
    private const int Quarter = 960;
    private const int VolumeController = 7;

    private static Beat BeatAt(Score score, int bar, int beat) => score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[beat];

    /// <summary>Every note-on with the volume of its channel at that moment (controller events before it in the file count).</summary>
    private static List<(long Time, int Volume)> Notes(byte[] midi)
    {
        var volumes = new Dictionary<int, int>();
        var notes = new List<(long Time, int Volume)>();
        foreach (var timed in MidiFile.Read(new MemoryStream(midi)).GetTimedEvents())
        {
            if (timed.Event is ControlChangeEvent change && (int)change.ControlNumber == VolumeController)
            {
                volumes[(int)change.Channel] = (int)change.ControlValue;
            }
            else if (timed.Event is NoteOnEvent on && on.Velocity > 0)
            {
                notes.Add((timed.Time, volumes[(int)on.Channel]));
            }
        }

        return notes;
    }

    [Theory]
    [InlineData(FadeType.FadeOut)]
    [InlineData(FadeType.VolumeSwell)]
    public void AfterAFade_TheNextNoteHasTheTracksVolume_AndTheFadedNoteStillDiesAway(FadeType fade)
    {
        var score = TestSongs.FromAlphaTex(Song);
        BeatAt(score, 0, 1).Fade = fade;

        byte[] midi = MidiWriter.ToBytes(score);

        var notes = Notes(midi);
        int own = notes[0].Volume;
        Assert.All(notes.Where(note => note.Time >= 2 * Quarter), note => Assert.Equal(own, note.Volume));
        var lastBeforeTheNextNote = MidiFile.Read(new MemoryStream(midi)).GetTimedEvents()
            .Last(timed => timed.Time < 2 * Quarter && timed.Event is ControlChangeEvent change && (int)change.ControlNumber == VolumeController);
        Assert.Equal(0, (int)((ControlChangeEvent)lastBeforeTheNextNote.Event).ControlValue);
    }

    [Fact]
    public void AfterTwoSwellsInARow_TheSecondStartsSilent_AndThePlainNoteHasTheTracksVolume()
    {
        var score = TestSongs.FromAlphaTex(Song);
        BeatAt(score, 0, 1).Fade = FadeType.VolumeSwell;
        BeatAt(score, 0, 2).Fade = FadeType.VolumeSwell;

        var notes = Notes(MidiWriter.ToBytes(score));

        Assert.Equal(0, notes[2].Volume);
        Assert.All(notes.Skip(3), note => Assert.Equal(notes[0].Volume, note.Volume));
    }

    [Fact]
    public void AFadeOutInsideARepeat_GivesTheVolumeBackOnEveryPass()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\ro :4 0.6 2.6 3.6 0.6 | \\rc 2 5.6 5.6 5.6 5.6 |");
        BeatAt(score, 0, 3).Fade = FadeType.FadeOut;

        var notes = Notes(MidiWriter.ToBytes(score));

        Assert.Equal(16, notes.Count);
        Assert.All(notes, note => Assert.Equal(notes[0].Volume, note.Volume));
    }

    [Theory]
    [InlineData(-60)]
    [InlineData(-400)]
    public void ANoteThatStartsEarlyAfterAFadeOut_HasTheTracksVolume(int offset)
    {
        var score = TestSongs.FromAlphaTex(Song);
        BeatAt(score, 0, 1).Fade = FadeType.FadeOut;
        NotePerformances.Set(BeatAt(score, 0, 2).Notes[0], new NotePerformance(OffsetTicks: offset));

        var notes = Notes(MidiWriter.ToBytes(score));

        Assert.Equal(2 * Quarter + offset, notes[2].Time);
        Assert.All(notes, note => Assert.Equal(notes[0].Volume, note.Volume));
    }
}
