using System.Diagnostics;
using GuitarProWizard.Core.Midi;

namespace GuitarProWizard.Tests.Midi;

public class NotePreviewTests
{
    private const int Quarter = 480;
    private const int Bar = Quarter * 4;

    private static MidiSong Song(params MidiPart[] parts)
    {
        var song = new MidiSong { TicksPerQuarter = Quarter };
        song.Tempos.Add(new MidiTempo(0, 120));
        song.Parts.AddRange(parts);
        return song;
    }

    private static MidiPart Part(bool isDrums = false, params MidiNote[] notes)
    {
        var part = new MidiPart { IsDrums = isDrums };
        part.Notes.AddRange(notes);
        return part;
    }

    private static MidiNote Beat(int beat, int pitch = 60) => new(beat * Quarter, (beat + 1) * Quarter, pitch);

    private static MidiSong SpeedUpSong()
    {
        // 8 beats at 60 bpm (8 s), then 8 beats at 240 bpm (2 s), a different pitch on every beat.
        var song = Song(Part(false, Enumerable.Range(0, 16).Select(beat => Beat(beat, 40 + beat)).ToArray()));
        song.Tempos.Clear();
        song.Tempos.Add(new MidiTempo(0, 60));
        song.Tempos.Add(new MidiTempo(8 * Quarter, 240));
        return song;
    }

    [Fact]
    public void TempoClock_WithoutATempo_PlaysAt120BeatsPerMinute()
    {
        var clock = new TempoClock(new MidiSong { TicksPerQuarter = Quarter });

        Assert.Equal(0.5, clock.SecondsAt(Quarter), 6);
        Assert.Equal(Quarter, clock.TickAt(0.5));
        Assert.Equal(0.5, clock.BeatSecondsAt(3), 6);
    }

    [Fact]
    public void TempoClock_SpeedUp_CountsEachStretchAtItsOwnTempo()
    {
        var song = Song();
        song.Tempos.Clear();
        song.Tempos.Add(new MidiTempo(0, 60));
        song.Tempos.Add(new MidiTempo(4 * Quarter, 120));

        var clock = new TempoClock(song);

        Assert.Equal(4.0, clock.SecondsAt(4 * Quarter), 6);
        Assert.Equal(6.0, clock.SecondsAt(8 * Quarter), 6);
        Assert.Equal(8 * Quarter, clock.TickAt(6.0));
        Assert.Equal(1.0, clock.BeatSecondsAt(1.0), 6);
        Assert.Equal(0.5, clock.BeatSecondsAt(5.0), 6);
    }

    [Fact]
    public void TempoClock_IgnoresAnImpossibleTempo_AndATempoListThatStartsLate()
    {
        var song = Song();
        song.Tempos.Clear();
        song.Tempos.Add(new MidiTempo(Quarter, 0));

        var clock = new TempoClock(song);

        Assert.Equal(1.0, clock.SecondsAt(2 * Quarter), 6);
    }

    [Theory]
    [InlineData(4, 4, 0.5, 2.0)]
    [InlineData(6, 8, 0.25, 1.5)]
    [InlineData(2, 2, 1.0, 2.0)]
    [InlineData(3, 4, 0.5, 1.5)]
    public void TempoClock_BeatAndBarFollowTheTimeSignature(int numerator, int denominator, double beatSeconds, double barSeconds)
    {
        var song = Song();
        song.TimeSignatures.Add(new MidiTimeSignature(0, numerator, denominator));

        var clock = new TempoClock(song);

        Assert.Equal(beatSeconds, clock.BeatSecondsAt(1.0), 6);
        Assert.Equal(barSeconds, clock.BarSecondsAt(1.0), 6);
    }

    [Fact]
    public void TempoClock_ATimeSignatureChange_AppliesFromItsTick()
    {
        var song = Song();
        song.TimeSignatures.Add(new MidiTimeSignature(0, 4, 4));
        song.TimeSignatures.Add(new MidiTimeSignature(Bar, 6, 8));

        var clock = new TempoClock(song);

        Assert.Equal(0.5, clock.BeatSecondsAt(1.0), 6);
        Assert.Equal(0.25, clock.BeatSecondsAt(2.5), 6);
        Assert.Equal(1.5, clock.BarSecondsAt(2.5), 6);
    }

    [Fact]
    public void TempoClock_TwoTimeSignaturesOnOneTick_TheLaterOneWins()
    {
        var song = Song();
        song.TimeSignatures.Add(new MidiTimeSignature(0, 4, 4));
        song.TimeSignatures.Add(new MidiTimeSignature(Bar, 3, 4));
        song.TimeSignatures.Add(new MidiTimeSignature(Bar, 6, 8));
        song.TimeSignatures.Add(new MidiTimeSignature(Bar, 2, 2));

        var clock = new TempoClock(song);

        // exactly on the tick of the change, where a search can land on any of the three
        Assert.Equal(1.0, clock.BeatSecondsAt(2.0), 6);
        Assert.Equal(2.0, clock.BarSecondsAt(2.0), 6);
        Assert.Equal(1.0, clock.BeatSecondsAt(2.5), 6);
        Assert.Equal(2.0, clock.BarSecondsAt(2.5), 6);
    }

    [Fact]
    public void Reduce_SpeedUpFile_PutsTheNotesWhereTheyAreHeard()
    {
        var preview = NotePreview.From(SpeedUpSong());

        var bars = preview.Reduce(100, 12);

        Assert.Equal(10.0, preview.DurationSeconds, 6);
        Assert.Equal(1.0, preview.BeatSecondsAt(2.0), 6);
        Assert.Equal(0.25, preview.BeatSecondsAt(9.0), 6);
        // The slow half (beats 0..7, 8 s of 10 s) fills columns 0..79; a tick axis would end it at column 50.
        Assert.Equal(0, bars.Min(bar => bar.Column));
        Assert.Equal(99, bars.Max(bar => bar.Column));
        Assert.Equal(100, bars.Select(bar => bar.Column).Distinct().Count());
        int firstBeatOfTheFastHalf = bars.Where(bar => bar.TopRow == bars.Min(other => other.TopRow)).Min(bar => bar.Column);
        Assert.True(firstBeatOfTheFastHalf >= 79, $"the top note starts at column {firstBeatOfTheFastHalf}");
    }

    [Fact]
    public void Reduce_SpeedUpFile_LineAndNotesStayWithinOneBeatAtStartMiddleAndEnd()
    {
        // The line sits at seconds / duration of the width; the note sounding at that second must be within one beat of it.
        var song = SpeedUpSong();
        var preview = NotePreview.From(song);
        var clock = new TempoClock(song);
        const int Width = 1000;
        var bars = preview.Reduce(Width, 64);

        foreach (double seconds in new[] { 0.5, 5.0, 9.9 })
        {
            long beatTick = clock.TickAt(seconds) / Quarter * Quarter;
            double lineColumn = seconds / preview.DurationSeconds * Width;
            int firstNoteColumn = (int)(clock.SecondsAt(beatTick) / preview.DurationSeconds * Width);
            int lastNoteColumn = (int)(clock.SecondsAt(beatTick + Quarter) / preview.DurationSeconds * Width);
            double oneBeatInColumns = preview.BeatSecondsAt(seconds) / preview.DurationSeconds * Width;

            Assert.InRange(lineColumn, firstNoteColumn - oneBeatInColumns, lastNoteColumn + oneBeatInColumns);
            Assert.Contains(bars, bar => bar.Column >= firstNoteColumn && bar.Column <= lastNoteColumn);
        }
    }

    [Fact]
    public void Reduce_AnEmptyPartOrNoSize_GivesNothing()
    {
        Assert.Empty(NotePreview.From(Song()).Reduce(100, 20));
        Assert.Empty(NotePreview.From(Song(Part())).Reduce(100, 20));
        Assert.False(NotePreview.From(Song(Part())).HasNotes);
        var withNotes = NotePreview.From(Song(Part(false, Beat(0))));
        Assert.Empty(withNotes.Reduce(0, 20));
        Assert.Empty(withNotes.Reduce(100, 0));
    }

    [Fact]
    public void Reduce_OneBarOrThreeHundred_AlwaysFillsTheWholeWidth()
    {
        foreach (int bars in new[] { 1, 300 })
        {
            var notes = Enumerable.Range(0, bars * 4).Select(beat => Beat(beat, 50 + (beat % 7))).ToArray();
            var preview = NotePreview.From(Song(Part(false, notes)));

            var picture = preview.Reduce(240, 40);

            Assert.Equal(0, picture.Min(bar => bar.Column));
            Assert.Equal(239, picture.Max(bar => bar.Column));
            Assert.Equal(bars * 2.0, preview.DurationSeconds, 6);
        }
    }

    [Fact]
    public void Reduce_OneLongNote_FillsTheWidthWithAShortBar()
    {
        var preview = NotePreview.From(Song(Part(false, new MidiNote(0, Bar, 60))));

        var bars = preview.Reduce(50, 24);

        Assert.Equal(50, bars.Count);
        Assert.All(bars, bar => Assert.InRange(bar.BottomRow - bar.TopRow + 1, 1, 2));
    }

    [Fact]
    public void Reduce_WidthOne_PutsEveryNoteInTheOnlyColumn()
    {
        var preview = NotePreview.From(Song(Part(false, Beat(0, 40), Beat(3, 70))));

        var bars = preview.Reduce(1, 30);

        Assert.NotEmpty(bars);
        Assert.All(bars, bar => Assert.Equal(0, bar.Column));
    }

    [Fact]
    public void Reduce_ZeroLengthNotes_AreOnePixelWide()
    {
        var preview = NotePreview.From(Song(Part(false, new MidiNote(0, 0, 60), new MidiNote(Bar, Bar, 60))));

        var bars = preview.Reduce(40, 12);

        Assert.Equal([0, 39], bars.Select(bar => bar.Column).Distinct().Order());
    }

    [Fact]
    public void Reduce_ASongWhereEveryNoteIsZeroLong_StillShowsThem()
    {
        var preview = NotePreview.From(Song(Part(false, new MidiNote(0, 0, 60))));

        Assert.Equal(0, preview.DurationSeconds);
        Assert.Equal([0], preview.Reduce(40, 12).Select(bar => bar.Column).Distinct());
    }

    [Fact]
    public void Reduce_ManyNotesNarrowerThanAPixel_AreMergedPerColumn()
    {
        var notes = Enumerable.Range(0, 5000).Select(index => new MidiNote(index * 10, (index * 10) + 5, 40 + (index % 24))).ToArray();
        var preview = NotePreview.From(Song(Part(false, notes)));

        var bars = preview.Reduce(100, 48);

        // At most one bar per column and starting row, however many notes there are.
        Assert.True(bars.Count <= 100 * 48);
        Assert.Equal(bars.Count, bars.Select(bar => (bar.Column, bar.TopRow)).Distinct().Count());
        Assert.All(bars, bar => Assert.True(bar.TopRow <= bar.BottomRow));
    }

    [Fact]
    public void Reduce_HigherNotesAreHigherInThePicture_AndEveryRowIsInside()
    {
        var preview = NotePreview.From(Song(Part(false, Beat(0, 0), Beat(1, 127), Beat(2, 64))));

        var bars = preview.Reduce(30, 36);

        var low = bars.Where(bar => bar.Column < 10).ToList();
        var high = bars.Where(bar => bar.Column is >= 10 and < 20).ToList();
        Assert.True(low.Min(bar => bar.TopRow) > high.Max(bar => bar.BottomRow));
        Assert.All(bars, bar => Assert.InRange(bar.TopRow, 0, 35));
        Assert.All(bars, bar => Assert.InRange(bar.BottomRow, 0, 35));
    }

    [Fact]
    public void Reduce_AOneNoteRiff_UsesAnOctaveOfHeightNotTheWholeStrip()
    {
        var preview = NotePreview.From(Song(Part(false, Beat(0, 60), Beat(1, 60))));

        var bars = preview.Reduce(20, 48);

        Assert.All(bars, bar => Assert.InRange(bar.BottomRow - bar.TopRow + 1, 1, 48 / 12));
    }

    [Fact]
    public void Reduce_EachPartKeepsItsNumber_AndDrumsSitInABandBelowTheOthers()
    {
        var song = Song(Part(false, Beat(0, 60)), Part(), Part(true, Beat(0, 38)));
        var preview = NotePreview.From(song);

        var bars = preview.Reduce(20, 40);

        Assert.Equal(3, preview.PartCount);
        Assert.Equal([0, 2], bars.Select(bar => bar.PartIndex).Distinct().Order());
        Assert.True(bars.Where(bar => bar.PartIndex == 0).Max(bar => bar.BottomRow) < bars.Where(bar => bar.PartIndex == 2).Min(bar => bar.TopRow));
    }

    [Fact]
    public void Reduce_OnlyDrums_UseTheWholeHeight()
    {
        var preview = NotePreview.From(Song(Part(true, Beat(0, 36), Beat(1, 49))));

        var bars = preview.Reduce(20, 40);

        Assert.Equal(0, bars.Min(bar => bar.TopRow));
        Assert.Equal(39, bars.Max(bar => bar.BottomRow));
    }

    [Fact]
    public void Reduce_AOneRowStrip_StillDrawsMelodyAndDrums()
    {
        var preview = NotePreview.From(Song(Part(false, Beat(0, 60)), Part(true, Beat(1, 38))));

        var bars = preview.Reduce(10, 1);

        Assert.Equal([0, 1], bars.Select(bar => bar.PartIndex).Distinct().Order());
        Assert.All(bars, bar => Assert.Equal(0, bar.TopRow));
    }

    [Fact]
    public void Reduce_ALargeSong_IsFast()
    {
        // 300 bars, 8 tracks, 16 notes per bar and track.
        var parts = Enumerable.Range(0, 8)
            .Select(track => Part(track == 7, Enumerable.Range(0, 300 * 16).Select(index => new MidiNote(index * 120, (index * 120) + 100, 36 + ((index * 7) % 40))).ToArray()))
            .ToArray();
        var song = Song(parts);
        var timer = Stopwatch.StartNew();

        var preview = NotePreview.From(song);
        var bars = preview.Reduce(600, 80);

        Assert.NotEmpty(bars);
        Assert.True(timer.ElapsedMilliseconds < 1000, $"took {timer.ElapsedMilliseconds} ms");
    }
}
