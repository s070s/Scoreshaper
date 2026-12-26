using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Export;

/// <summary>Tremolo picking and trills are many MIDI notes: each gets the note's exact values and the hairpin, and they stay inside their own written beat.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class NoteStrokesTests
{
    private const string Song = "\\title \"T\" . :4 0.6 2.6 3.6 0.6 |";
    private const string TiedHalves = "\\title \"T\" . :2 0.6 -.6 |";
    private const int Quarter = 960;
    private const int Half = 2 * Quarter;
    private const int Eighth = Quarter / 2;
    private const int Stroke = Quarter / 4;

    private static Beat BeatAt(Score score, int beat) => score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[beat];

    private static List<SelectedItem> Items(params int[] beats) => [.. beats.Select(beat => new SelectedItem(new BeatPosition(0, 0, 0, 0, beat), null))];

    private static Score Stroked(string song, bool isTrill, Duration speed, params int[] beats)
    {
        var score = TestSongs.FromAlphaTex(song);
        if (!isTrill)
        {
            var result = new TremoloCommand(Items(beats), speed).Apply(score);
            Assert.True(result.Success, result.Message);
            return score;
        }

        // Set as a file brings it: the Editor's trill tool leaves tied notes alone.
        foreach (var note in beats.SelectMany(beat => BeatAt(score, beat).Notes))
        {
            note.TrillValue = note.StringTuning + note.Fret + 1;
            note.TrillSpeed = speed;
        }

        return score;
    }

    private static List<Melanchall.DryWetMidi.Interaction.Note> Notes(Score score) =>
        [.. MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetNotes().OrderBy(note => note.Time)];

    private static List<int> Velocities(IEnumerable<Melanchall.DryWetMidi.Interaction.Note> notes) => [.. notes.Select(note => (int)note.Velocity)];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void VelocityAndOffset_ReachEveryStroke(bool isTrill)
    {
        var score = Stroked(Song, isTrill, Duration.Sixteenth, 0);
        NotePerformances.Set(BeatAt(score, 0).Notes[0], new NotePerformance(Velocity: 20, OffsetTicks: 60));

        var strokes = Notes(score).Take(4).ToList();

        Assert.Equal([20, 20, 20, 20], Velocities(strokes));
        Assert.Equal([60L, 60 + Stroke, 60 + (2 * Stroke), 60 + (3 * Stroke)], strokes.Select(note => note.Time));
    }

    [Theory]
    [InlineData(500, 3)]
    [InlineData(1500, 4)]
    public void AnExactLength_CutsOrEndsTheLastStroke(int length, int strokeCount)
    {
        var score = Stroked(Song, isTrill: false, Duration.Sixteenth, 0);
        NotePerformances.Set(BeatAt(score, 0).Notes[0], new NotePerformance(LengthTicks: length));

        var notes = Notes(score);
        var strokes = notes.Take(strokeCount).ToList();

        Assert.Equal(strokeCount + 3, notes.Count);
        Assert.Equal(length, strokes[^1].Time + strokes[^1].Length);
        Assert.All(strokes.SkipLast(1), note => Assert.Equal(Stroke, note.Length));
    }

    [Fact]
    public void AHairpin_ChangesEveryStrokeOfANote()
    {
        var score = Stroked(Song, isTrill: false, Duration.Sixteenth, 1);
        Assert.True(new HairpinCommand(Items(0, 1), CrescendoType.Crescendo).Apply(score).Success);

        var notes = Notes(score);
        int louder = notes[0].Velocity + HairpinCommand.LoudnessChange;

        Assert.Equal([louder, louder, louder, louder], Velocities(notes.Skip(1).Take(4)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void StrokesOfTheFirstNote_EndWhereThePlainHeldNoteBegins(bool isTrill)
    {
        var score = Stroked(TiedHalves, isTrill, Duration.Eighth, 0);
        NotePerformances.Set(BeatAt(score, 0).Notes[0], new NotePerformance(Velocity: 20));

        var notes = Notes(score);

        Assert.All(notes, note => Assert.True(note.Time <= Half));
        Assert.Equal(40, (int)notes[^1].NoteNumber);
        Assert.Equal(2 * Half, notes[^1].Time + notes[^1].Length);
        Assert.All(notes, note => Assert.Equal(20, (int)note.Velocity));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TwoTiedNotesWithTheSign_StrikeEveryStrokeOnce(bool isTrill)
    {
        var score = Stroked(TiedHalves, isTrill, Duration.Eighth, 0, 1);

        var notes = Notes(score);

        Assert.Equal(Enumerable.Range(0, 8).Select(index => (long)index * Eighth), notes.Select(note => note.Time));
        Assert.All(notes, note => Assert.Equal(Eighth, note.Length));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void APlainNoteBeforeAStrokedHeldNote_EndsWhereTheStrokesBegin(bool isTrill)
    {
        var score = Stroked(TiedHalves, isTrill, Duration.Eighth, 1);

        var notes = Notes(score);

        Assert.Equal([0L, Half, Half + Eighth, Half + (2 * Eighth), Half + (3 * Eighth)], notes.Select(note => note.Time));
        Assert.Equal(Half, notes[0].Length);
    }

    [Theory]
    [InlineData(":2 2.6{sl} 4.6 |", false, 1)]
    [InlineData(":2 2.6{sl} 4.6 |", false, 2)]
    [InlineData(":2 2.6{sl} 4.6 |", true, 1)]
    [InlineData(":2 2.6{sl} 4.6 |", true, 2)]
    [InlineData(":4 2.6{sl} 4.6{sl} 5.6{sl} 7.6 |", false, 1)]
    public void StrokesOfASlidingNote_EndWhereTheNoteItLeadsToBegins(string bar, bool isTrill, int stroked)
    {
        var score = Stroked("\\title \"T\" . " + bar, isTrill, Duration.Eighth, [.. Enumerable.Range(0, stroked)]);
        var second = BeatAt(score, 1);

        var notes = Notes(score);

        Assert.All(notes.Zip(notes.Skip(1)), pair => Assert.True(pair.First.Time + pair.First.Length <= pair.Second.Time));
        Assert.Contains(notes, note => note.Time == second.PlaybackStart && (int)note.NoteNumber == (int)second.Notes[0].RealValue);
    }

    [Fact]
    public void ADrumRollOverABarLine_NeverStrikesAKeyTwiceAtOnce()
    {
        var score = TestSongs.FromAlphaTex("\\instrument percussion . :1 38 | 38{t} |");
        var beats = score.Tracks[0].Staves[0].Bars.Select(bar => bar.Voices[0].Beats[0]).ToList();
        Assert.True(beats[1].Notes[0].IsTieDestination);
        beats.ForEach(beat => beat.TremoloPicking = new TremoloPickingEffect { Marks = 1 });

        var notes = Notes(score);

        Assert.Equal(Enumerable.Range(0, 16).Select(index => (long)index * Eighth), notes.Select(note => note.Time));
    }
}
