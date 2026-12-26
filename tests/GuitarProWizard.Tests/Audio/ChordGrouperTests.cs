using GuitarProWizard.AudioAddon;
using GuitarProWizard.Core.Audio;

namespace GuitarProWizard.Tests.Audio;

/// <summary>SS-AU2-CHORD-CORE: notes that start within one beat position become one chord; repeated notes of a sustained note merge; short notes go; piano has at most 10.</summary>
public sealed class ChordGrouperTests
{
    private const double Tempo = 100; // one beat position: 0.075 s
    private const double OneStep = 0.075;
    private const double HeldSeconds = 1.2;

    private static FoundNote Note(int pitch, double start, double seconds = HeldSeconds, bool sure = true, int? heardAs = null) =>
        new(pitch, start, start + seconds, sure, heardAs ?? pitch, AfterBend: false);

    private static List<FoundNote> Group(IReadOnlyList<FoundNote> notes, AudioKind kind = AudioKind.Chords, double tempo = Tempo) =>
        ChordGrouper.Group(notes, kind, tempo).ToList();

    [Fact]
    public void OneBeatPosition_IsTheFinestGridStep_AndNeverMoreThanAStrum()
    {
        Assert.Equal(OneStep, ChordGrouper.WindowSeconds(100), 6); // a 32nd note at 100 BPM
        Assert.Equal(ChordGrouper.LongestStrumSeconds, ChordGrouper.WindowSeconds(50)); // half tempo found: still no wider than a strum
        Assert.Equal(ChordGrouper.WindowWithoutTempoSeconds, ChordGrouper.WindowSeconds(0));
    }

    [Fact]
    public void StrummedNotesWithinOneStep_StartTogetherAtTheirMiddle()
    {
        var strum = new[] { Note(40, 1.000), Note(47, 1.012), Note(52, 1.024), Note(55, 1.036), Note(59, 1.048), Note(64, 1.060) };

        List<FoundNote> chord = Group(strum);

        Assert.Equal([40, 47, 52, 55, 59, 64], chord.Select(note => note.Pitch));
        Assert.All(chord, note => Assert.Equal(1.030, note.StartSeconds, 6));
    }

    [Fact]
    public void NotesMoreThanOneStepApart_AreSeparateChords()
    {
        List<FoundNote> chords = Group([Note(40, 1.0), Note(47, 1.0), Note(52, 1.0 + OneStep + 0.01), Note(55, 1.0 + OneStep + 0.01)]);

        Assert.Equal([1.0, 1.0, 1.0 + OneStep + 0.01, 1.0 + OneStep + 0.01], chords.Select(note => note.StartSeconds));
    }

    [Fact]
    public void AChordIsMeasuredFromItsFirstNote_SoALongRunOfStartsIsNotOneChord()
    {
        // Each note is within one step of the one before, but the last is 3 steps from the first: two chords, not one.
        List<FoundNote> notes = Group([Note(40, 1.0), Note(47, 1.06), Note(52, 1.12), Note(55, 1.18)]);

        Assert.Equal(2, notes.Select(note => note.StartSeconds).Distinct().Count());
    }

    [Fact]
    public void WhetherANoteIsSure_IsNeverChangedByGrouping()
    {
        var notes = new[] { Note(40, 1.0), Note(47, 1.01, sure: false, heardAs: 48), Note(52, 1.02) };

        List<FoundNote> chord = Group(notes);

        Assert.Equal([true, false, true], chord.Select(note => note.Sure));
        Assert.Equal([40, 48, 52], chord.Select(note => note.HeardAsPitch));
    }

    [Fact]
    public void ARepeatedNote_ThatOnlyCarriesASustainedNoteOn_IsOneLongNote_StillUnsure()
    {
        // 45 is held for 1.2 s and starts again 20 ms after it ended, alone and not confirmed: the same note.
        var notes = new[] { Note(45, 1.0), Note(45, 2.22, seconds: 0.6, sure: false, heardAs: 46), Note(60, 1.0) };

        List<FoundNote> merged = Group(notes);

        FoundNote held = Assert.Single(merged, note => note.Pitch == 45);
        Assert.Equal((1.0, false, 46), (held.StartSeconds, held.Sure, held.HeardAsPitch));
        Assert.Equal(2.82, held.EndSeconds, 6);
    }

    [Fact]
    public void ARepeatedNote_ThatIsPlayedAgain_StaysTwoNotes()
    {
        var shortFirst = new[] { Note(45, 1.0, seconds: 0.3), Note(45, 1.3, seconds: 0.3, sure: false) }; // the first part is not sustained
        var confirmed = new[] { Note(45, 1.0), Note(45, 2.2, sure: true) }; // the second way confirms the new start
        var struckAgain = new[] { Note(45, 1.0), Note(45, 2.2, sure: false), Note(52, 2.21) }; // a chord struck again starts together
        var gap = new[] { Note(45, 1.0), Note(45, 2.2 + OneStep + 0.05, sure: false) }; // the gap is wider than one step

        Assert.All(new[] { shortFirst, confirmed, struckAgain, gap }, notes => Assert.Equal(notes.Length, Group(notes).Count));
    }

    [Fact]
    public void NotesUnderTheStageOneMinimumLength_AreDropped()
    {
        List<FoundNote> kept = Group([Note(40, 1.0), Note(47, 1.0, seconds: NoteCutter.MinNoteSeconds - 0.001), Note(52, 1.0, seconds: NoteCutter.MinNoteSeconds + 0.001)]);

        Assert.Equal([40, 52], kept.Select(note => note.Pitch));
    }

    [Fact]
    public void PianoChord_HasAtMostTenNotes_TheSureOnesFirstThenTheLongest()
    {
        var notes = Enumerable.Range(0, 12)
            .Select(index => Note(40 + (index * 3), 1.0, seconds: 0.5 + (index * 0.1), sure: index % 4 == 0))
            .ToList(); // sure: 0, 4, 8; the shortest unsure notes are 1 and 2 (0.6 s and 0.7 s)

        List<FoundNote> chord = Group(notes, AudioKind.Piano);

        Assert.Equal(ChordGrouper.MostPianoNotes, chord.Count);
        Assert.DoesNotContain(chord, note => note.Pitch == 43 || note.Pitch == 46);
        Assert.Equal(3, chord.Count(note => note.Sure));
    }

    [Fact]
    public void GuitarChord_IsLeftToTheSixStrings_SoNoNoteIsCutHere()
    {
        List<FoundNote> chord = Group(Enumerable.Range(0, 8).Select(index => Note(40 + (index * 3), 1.0)).ToList(), AudioKind.Chords);

        Assert.Equal(8, chord.Count);
    }

    [Fact]
    public void ANoteThatEndedBeforeTheMiddleStart_StillLastsTheShortestNote()
    {
        List<FoundNote> chord = Group([Note(40, 1.0, seconds: 0.06), Note(47, 1.07), Note(52, 1.07)]);

        Assert.All(chord, note => Assert.True(note.EndSeconds - note.StartSeconds >= NoteCutter.MinNoteSeconds - 1e-9));
    }

    [Fact]
    public void NoNotes_GiveNoChords_AndOrderIsByStartThenPitch()
    {
        Assert.Empty(Group([]));

        List<FoundNote> notes = Group([Note(64, 3.0), Note(52, 3.0), Note(40, 1.0)]);

        Assert.Equal([40, 52, 64], notes.Select(note => note.Pitch));
    }

    [Fact]
    public void GuitarChordNotes_EndTogetherAtTheMiddleEnd_NeverAfterTheNextChordStarts()
    {
        var notes = new[]
        {
            Note(40, 1.0, seconds: 0.8), Note(47, 1.0, seconds: 1.0), Note(52, 1.0, seconds: 1.4), // ends 1.8, 2.0, 2.4: the middle is 2.0
            Note(45, 1.9, seconds: 1.0), Note(52, 1.9, seconds: 1.0),
        };

        List<FoundNote> chords = Group(notes);

        Assert.Equal([1.9, 1.9, 1.9], chords.Where(note => note.StartSeconds < 1.5).Select(note => note.EndSeconds), new ToleranceComparer());
        Assert.Equal([2.9, 2.9], chords.Where(note => note.StartSeconds > 1.5).Select(note => note.EndSeconds), new ToleranceComparer());
    }

    [Fact]
    public void PianoNotes_KeepTheirOwnEnds_SoAHeldChordAndAMelodyNoteStayDifferentLengths()
    {
        List<FoundNote> chord = Group([Note(40, 1.0, seconds: 3.0), Note(64, 1.0, seconds: 0.3)], AudioKind.Piano);

        Assert.Equal([4.0, 1.3], chord.Select(note => note.EndSeconds), new ToleranceComparer());
    }

    [Fact]
    public void ANote_EndsWhenTheSamePitchIsStruckAgain()
    {
        List<FoundNote> notes = Group([Note(64, 1.0, seconds: 0.9), Note(64, 1.5, seconds: 0.3)], AudioKind.Piano);

        Assert.Equal([1.5, 1.8], notes.Select(note => note.EndSeconds), new ToleranceComparer());
    }

    [Theory]
    [InlineData(50, 100)]
    [InlineData(100, 50)]
    public void AJoinedNote_KeepsTheLargerLoudness(int first, int second)
    {
        var notes = new[] { Note(60, 1.0) with { Velocity = first }, Note(60, 2.2, seconds: 0.3, sure: false) with { Velocity = second } };

        FoundNote joined = Assert.Single(Group(notes, AudioKind.Piano));

        Assert.Equal(100, joined.Velocity);
    }

    [Fact]
    public void APitchHeardTwiceInOneChord_IsOneNote()
    {
        var notes = new[] { Note(60, 1.00, seconds: 0.5) with { Velocity = 60 }, Note(60, 1.07, seconds: 0.8, sure: false) with { Velocity = 90 } };

        FoundNote only = Assert.Single(Group(notes, AudioKind.Piano, tempo: 90));

        Assert.Equal(1.0, only.StartSeconds, 6);
        Assert.Equal(1.87, only.EndSeconds, 6);
        Assert.False(only.Sure);
        Assert.Equal(90, only.Velocity);
    }

    [Fact]
    public void PianoNotesThatEndCloseTogether_EndTogether()
    {
        var notes = new[] { Note(60, 0, seconds: 0.90), Note(64, 0, seconds: 1.00), Note(67, 0, seconds: 1.10) };

        List<FoundNote> chord = Group(notes, AudioKind.Piano, tempo: 120);

        Assert.Equal([1.0, 1.0, 1.0], chord.Select(note => note.EndSeconds), new ToleranceComparer());
    }

    [Fact]
    public void APianoNoteThatRunsALittleIntoTheNextChord_EndsThere_AndAHeldBassKeepsItsEnd()
    {
        var notes = new[]
        {
            Note(36, 0, seconds: 3.0), Note(60, 0, seconds: 0.95), Note(64, 0, seconds: 1.15),
            Note(62, 1.0, seconds: 1.0), Note(65, 1.0, seconds: 1.1), Note(64, 2.0, seconds: 1.0), Note(67, 2.0, seconds: 1.0),
        };

        List<FoundNote> chords = Group(notes, AudioKind.Piano, tempo: 120);

        Assert.Equal(3.0, chords.Single(note => note.Pitch == 36).EndSeconds, 6);
        Assert.Equal([1.0, 1.0], chords.Where(note => note.StartSeconds == 0 && note.Pitch != 36).Select(note => note.EndSeconds), new ToleranceComparer());
        Assert.Equal([2.0, 2.0], chords.Where(note => note.StartSeconds == 1.0).Select(note => note.EndSeconds), new ToleranceComparer());
    }

    [Theory]
    [InlineData(180, 8)]
    [InlineData(90, 4)]
    public void AStrum_IsOneChord_WhateverNoteTheTempoCounts(double beatsPerMinute, int unit)
    {
        var strum = new[] { Note(40, 1.000), Note(47, 1.012), Note(52, 1.024), Note(55, 1.036), Note(59, 1.048), Note(64, 1.060) };

        double quartersPerMinute = ChordGrouper.QuartersPerMinute(beatsPerMinute, unit);

        Assert.Equal(90, quartersPerMinute, 6);
        Assert.Single(Group(strum, tempo: quartersPerMinute).Select(note => note.StartSeconds).Distinct());
    }

    private sealed class ToleranceComparer : IEqualityComparer<double>
    {
        public bool Equals(double first, double second) => Math.Abs(first - second) < 1e-6;

        public int GetHashCode(double value) => 0;
    }
}
