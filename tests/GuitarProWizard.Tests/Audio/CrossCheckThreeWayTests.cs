using GuitarProWizard.AudioAddon;
using GuitarProWizard.Core.Audio;

namespace GuitarProWizard.Tests.Audio;

/// <summary>SS-AU2-CROSS3: pYIN, the spectrum method and Basic Pitch as three ways (single notes); Basic Pitch and the spectrum method for chords.</summary>
public sealed class CrossCheckThreeWayTests
{
    private const double NoteSeconds = 0.4;

    private static FoundNote Note(int pitch, double start, bool afterBend = false) =>
        new(pitch, start, start + NoteSeconds, Sure: true, HeardAsPitch: pitch, AfterBend: afterBend);

    [Fact]
    public void AllThreeAgree_IsSure()
    {
        IReadOnlyList<FoundNote> marked = CrossCheck.Mark([Note(60, 1.0)], [Note(60, 1.01)], [Note(60, 0.99)]);

        FoundNote note = Assert.Single(marked);
        Assert.True(note.Sure);
        Assert.Equal(60, note.HeardAsPitch);
    }

    [Fact]
    public void OnlyTheSpectrumMethodAgrees_IsUnsure()
    {
        IReadOnlyList<FoundNote> marked = CrossCheck.Mark([Note(60, 1.0)], [Note(60, 1.0)], [Note(72, 1.0)]);

        FoundNote note = Assert.Single(marked);
        Assert.False(note.Sure);
        Assert.Equal(72, note.HeardAsPitch);
    }

    [Fact]
    public void OnlyBasicPitchAgrees_IsUnsure()
    {
        // Measured: pYIN and Basic Pitch share mistakes on bends and distorted notes, so their agreement alone is not enough.
        IReadOnlyList<FoundNote> marked = CrossCheck.Mark([Note(60, 1.0)], [], [Note(60, 1.0)]);

        Assert.False(Assert.Single(marked).Sure);
    }

    [Fact]
    public void SpectrumAndBasicPitchAgreeAgainstPyin_IsUnsure_AndKeepsWhatTheyHeard()
    {
        IReadOnlyList<FoundNote> marked = CrossCheck.Mark([Note(60, 1.0)], [Note(72, 1.02)], [Note(72, 1.0)]);

        FoundNote note = Assert.Single(marked);
        Assert.False(note.Sure);
        Assert.Equal(60, note.Pitch);
        Assert.Equal(72, note.HeardAsPitch);
    }

    [Fact]
    public void NoOtherWayAgrees_IsUnsure()
    {
        Assert.All(CrossCheck.Mark([Note(60, 1.0), Note(62, 2.0)], [], []), note => Assert.False(note.Sure));
    }

    [Fact]
    public void SureNote_TakesBasicPitchsStart_WhichCanFixAStartJustOutsideTheScoringTolerance()
    {
        // pYIN starts 47 ms after Basic Pitch: the agreement holds, and the start is the one the model gave.
        IReadOnlyList<FoundNote> marked = CrossCheck.Mark([Note(55, 0.372)], [Note(55, 0.36)], [Note(55, 0.325)]);

        FoundNote note = Assert.Single(marked);
        Assert.True(note.Sure);
        Assert.Equal(0.325, note.StartSeconds, precision: 6);
        Assert.Equal(55, note.Pitch);
    }

    [Theory]
    [InlineData(40, 1.04)] // the guitar's low E: Basic Pitch's start
    [InlineData(39, 1.02)]
    [InlineData(23, 1.02)]
    public void SureNote_BelowTheGuitarsLowE_StartsInTheMiddleOfTheTwoStarts(int pitch, double expectedStart)
    {
        FoundNote note = Assert.Single(CrossCheck.Mark([Note(pitch, 1.0)], [Note(pitch, 1.0)], [Note(pitch, 1.04)]));

        Assert.True(note.Sure);
        Assert.Equal(expectedStart, note.StartSeconds, precision: 6);
    }

    [Theory]
    [InlineData(0.325)]
    [InlineData(0.41)]
    public void SureNote_MovedEarlierOrLater_TheNoteBeforeStaysTouching(double newStart)
    {
        var first = new FoundNote(55, 0.10, 0.372, Sure: true, HeardAsPitch: 55, AfterBend: false);
        var second = new FoundNote(57, 0.372, 0.70, Sure: true, HeardAsPitch: 57, AfterBend: false);

        IReadOnlyList<FoundNote> marked = CrossCheck.Mark([first, second], [Note(55, 0.10), Note(57, 0.372)], [Note(55, 0.10), Note(57, newStart)]);

        Assert.Equal(newStart, marked[1].StartSeconds, precision: 6);
        Assert.Equal(newStart, marked[0].EndSeconds, precision: 6);
    }

    [Fact]
    public void SureNote_MovedAfterAGap_TheNoteBeforeKeepsItsEnd()
    {
        var first = new FoundNote(55, 0.10, 0.30, Sure: true, HeardAsPitch: 55, AfterBend: false);
        var second = new FoundNote(57, 0.372, 0.70, Sure: true, HeardAsPitch: 57, AfterBend: false);

        IReadOnlyList<FoundNote> marked = CrossCheck.Mark([first, second], [Note(55, 0.10), Note(57, 0.372)], [Note(55, 0.10), Note(57, 0.325)]);

        Assert.Equal(0.30, marked[0].EndSeconds, precision: 6);
    }

    [Fact]
    public void WithTwoWays_TheStartStaysTheMainNotes()
    {
        FoundNote note = Assert.Single(CrossCheck.Mark([Note(60, 1.0)], [Note(60, 1.03)]));

        Assert.Equal(1.0, note.StartSeconds);
    }

    [Fact]
    public void AfterBend_IsUnsure_EvenWhenAllThreeAgree()
    {
        FoundNote note = Assert.Single(CrossCheck.Mark([Note(62, 1.0, afterBend: true)], [Note(62, 1.0)], [Note(62, 1.0)]));

        Assert.False(note.Sure);
        Assert.True(note.AfterBend);
        Assert.Equal(62, note.HeardAsPitch);
    }

    [Fact]
    public void EachNoteOfAnotherWay_ConfirmsOnlyOneNote()
    {
        // Two pYIN notes of one pitch close together, one note of each other way: only the closer pYIN note is sure.
        IReadOnlyList<FoundNote> marked = CrossCheck.Mark([Note(60, 1.0), Note(60, 1.04)], [Note(60, 1.0)], [Note(60, 1.0)]);

        Assert.Equal([true, false], marked.Select(note => note.Sure));
    }

    [Fact]
    public void ThreeWays_KeepTheOrderAndEveryNote()
    {
        IReadOnlyList<FoundNote> mainNotes = [Note(60, 1.0), Note(62, 2.0), Note(64, 3.0)];

        IReadOnlyList<FoundNote> marked = CrossCheck.Mark(mainNotes, [Note(62, 2.0), Note(64, 3.0)], [Note(60, 1.0), Note(62, 2.0)]);

        Assert.Equal([60, 62, 64], marked.Select(note => note.Pitch));
        Assert.Equal([false, true, false], marked.Select(note => note.Sure));
    }

    [Fact]
    public void Chords_BasicPitchNotesAreSure_OnlyWhereTheSpectrumMethodAgrees()
    {
        // Chords have no pYIN: Basic Pitch finds the notes (all unsure at first) and the spectrum method is the second way.
        IReadOnlyList<FoundNote> basicPitch = BasicPitchNotes.ToFoundNotes([
            new BasicPitchNote(48, 1.0, 1.5, 0.8, 100),
            new BasicPitchNote(52, 1.0, 1.5, 0.8, 100),
            new BasicPitchNote(55, 1.0, 1.5, 0.8, 100),
        ]);

        IReadOnlyList<FoundNote> marked = CrossCheck.Mark(basicPitch, [Note(48, 1.0), Note(55, 1.02)]);

        Assert.Equal([48, 52, 55], marked.Select(note => note.Pitch));
        Assert.Equal([true, false, true], marked.Select(note => note.Sure));
    }
}
