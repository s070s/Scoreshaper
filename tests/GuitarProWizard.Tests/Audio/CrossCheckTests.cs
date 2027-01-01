using GuitarProWizard.AudioAddon;
using GuitarProWizard.Core.Audio;

namespace GuitarProWizard.Tests.Audio;

/// <summary>SS-AU-CROSS: pYIN notes marked sure or unsure by the spectrum method's notes, on hand-made note lists.</summary>
public sealed class CrossCheckTests
{
    private const double NoteSeconds = 0.4;

    private static FoundNote Note(int pitch, double start, bool afterBend = false) =>
        new(pitch, start, start + NoteSeconds, Sure: true, HeardAsPitch: pitch, AfterBend: afterBend);

    [Fact]
    public void Mark_AgreeingNoteIsSure()
    {
        IReadOnlyList<FoundNote> marked = CrossCheck.Mark([Note(60, 1.0)], [Note(60, 1.01)]);

        FoundNote note = Assert.Single(marked);
        Assert.True(note.Sure);
        Assert.Equal(60, note.HeardAsPitch);
    }

    [Fact]
    public void Mark_WrongPitchIsUnsureAndKeepsWhatTheSpectrumHeard()
    {
        IReadOnlyList<FoundNote> marked = CrossCheck.Mark([Note(60, 1.0)], [Note(72, 1.02)]);
        // At the same distance the last way asked names the other pitch.
        Assert.Equal(76, Assert.Single(CrossCheck.Mark([Note(64, 1.0)], [Note(52, 1.0)], [Note(76, 1.0)])).HeardAsPitch);

        FoundNote note = Assert.Single(marked);
        Assert.False(note.Sure);
        Assert.Equal(60, note.Pitch);
        Assert.Equal(72, note.HeardAsPitch);
    }

    [Fact]
    public void Mark_HeardAsTakesTheClosestStartInTheWindow()
    {
        IReadOnlyList<FoundNote> marked = CrossCheck.Mark([Note(60, 1.0)], [Note(70, 0.93), Note(71, 1.04), Note(72, 1.08)]);

        Assert.Equal(71, Assert.Single(marked).HeardAsPitch);
    }

    [Fact]
    public void Mark_NoSpectrumNoteInTheWindowGivesNoHeardAs()
    {
        IReadOnlyList<FoundNote> marked = CrossCheck.Mark([Note(60, 1.0)], [Note(72, 1.0 + CrossCheck.HeardAsWindowSeconds + 0.01)]);

        FoundNote note = Assert.Single(marked);
        Assert.False(note.Sure);
        Assert.Equal(60, note.HeardAsPitch);
    }

    [Fact]
    public void Mark_NoSpectrumNotesLeavesEveryNoteUnsure()
    {
        IReadOnlyList<FoundNote> marked = CrossCheck.Mark([Note(60, 1.0), Note(62, 2.0)], []);

        Assert.All(marked, note => Assert.False(note.Sure));
    }

    [Theory]
    [InlineData(0.049, true)]
    [InlineData(0.051, false)]
    public void Mark_StartWithinFiftyMillisecondsIsSure(double offsetSeconds, bool expectedSure)
    {
        IReadOnlyList<FoundNote> marked = CrossCheck.Mark([Note(60, 1.0)], [Note(60, 1.0 + offsetSeconds)]);

        Assert.Equal(expectedSure, Assert.Single(marked).Sure);
    }

    [Fact]
    public void Mark_AfterBendIsUnsureEvenWhenBothAgree()
    {
        IReadOnlyList<FoundNote> marked = CrossCheck.Mark([Note(62, 1.0, afterBend: true)], [Note(62, 1.0)]);

        FoundNote note = Assert.Single(marked);
        Assert.False(note.Sure);
        Assert.True(note.AfterBend);
        Assert.Equal(62, note.HeardAsPitch);
    }

    [Fact]
    public void Mark_OneSpectrumNoteCannotConfirmTwoNotes()
    {
        IReadOnlyList<FoundNote> marked = CrossCheck.Mark([Note(60, 1.0), Note(60, 1.03)], [Note(60, 1.02)]);

        Assert.Equal(1, marked.Count(note => note.Sure));
        Assert.True(marked[1].Sure, "the closer start (10 ms) wins");
        Assert.False(marked[0].Sure);
    }
}
