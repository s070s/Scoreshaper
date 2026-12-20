using GuitarProWizard.AudioAddon;
using GuitarProWizard.Core.Audio;

namespace GuitarProWizard.Tests.Audio;

/// <summary>SS-AU2-OVERTONE: a quiet note 12, 19 or 24 semitones above a louder note that starts with it is dropped; single notes only.</summary>
public sealed class OvertoneFilterTests
{
    private const int LowPitch = 45;
    private const double Start = 1.0;

    private static BasicPitchNote Note(int pitch, double start, double amplitude) =>
        new(pitch, start, start + 0.5, amplitude, Velocity: (int)(amplitude * 127));

    [Theory]
    [InlineData(12)]
    [InlineData(19)]
    [InlineData(24)]
    public void QuietNoteAtAnOvertoneStep_AboveALouderNoteStartingTogether_IsDropped(int semitones)
    {
        BasicPitchNote low = Note(LowPitch, Start, 0.8);
        BasicPitchNote overtone = Note(LowPitch + semitones, Start + 0.01, 0.4);

        IReadOnlyList<BasicPitchNote> kept = OvertoneFilter.Apply([low, overtone]);

        Assert.Equal([low], kept);
    }

    [Theory]
    [InlineData(12)]
    [InlineData(19)]
    [InlineData(24)]
    public void GenuineHigherNote_LouderThanTheLowerOne_IsKept(int semitones)
    {
        BasicPitchNote[] notes = [Note(LowPitch, Start, 0.4), Note(LowPitch + semitones, Start, 0.8)];

        Assert.Equal(notes, OvertoneFilter.Apply(notes));
    }

    [Fact]
    public void AnOctaveThatStartsLater_IsAGenuineNote()
    {
        BasicPitchNote[] notes = [Note(LowPitch, Start, 0.8), Note(LowPitch + 12, Start + OvertoneFilter.StartToleranceSeconds + 0.01, 0.4)];

        Assert.Equal(notes, OvertoneFilter.Apply(notes));
    }

    [Fact]
    public void AnOctaveStartingJustInsideTheTolerance_IsDropped()
    {
        BasicPitchNote[] notes = [Note(LowPitch, Start, 0.8), Note(LowPitch + 12, Start + OvertoneFilter.StartToleranceSeconds - 0.001, 0.4)];

        Assert.Single(OvertoneFilter.Apply(notes));
    }

    [Theory]
    [InlineData(7)]
    [InlineData(11)]
    [InlineData(13)]
    [InlineData(18)]
    public void QuietNoteAtAnotherInterval_IsKept(int semitones)
    {
        BasicPitchNote[] notes = [Note(LowPitch, Start, 0.8), Note(LowPitch + semitones, Start, 0.4)];

        Assert.Equal(notes, OvertoneFilter.Apply(notes));
    }

    [Fact]
    public void EqualLoudness_IsKept_BecauseTheLowerMustBeLouder()
    {
        BasicPitchNote[] notes = [Note(LowPitch, Start, 0.6), Note(LowPitch + 12, Start, 0.6)];

        Assert.Equal(notes, OvertoneFilter.Apply(notes));
    }

    [Fact]
    public void ADroppedNote_StillJudgesTheNotesAboveIt()
    {
        // The 24-above note is judged against the lowest note too, so it goes although the 12-above note (which it follows) went.
        BasicPitchNote low = Note(LowPitch, Start, 0.8);
        BasicPitchNote[] notes = [low, Note(LowPitch + 12, Start, 0.5), Note(LowPitch + 24, Start, 0.6)];

        Assert.Equal([low], OvertoneFilter.Apply(notes));
    }

    [Fact]
    public void NoNotes_GiveNoNotes() => Assert.Empty(OvertoneFilter.Apply([]));

    [Theory]
    [InlineData(AudioKind.Guitar, true)]
    [InlineData(AudioKind.Bass, true)]
    [InlineData(AudioKind.Voice, true)]
    [InlineData(AudioKind.Chords, false)]
    [InlineData(AudioKind.Piano, false)]
    [InlineData(AudioKind.Drums, false)]
    public void IsOn_ForSingleNotes_AndOff_ForChordsAndPiano(AudioKind kind, bool expectedOn)
    {
        Assert.Equal(expectedOn, OvertoneFilter.IsOnFor(kind));
    }
}
