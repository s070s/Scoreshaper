using AlphaTab.Model;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Editing;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;
using Note = AlphaTab.Model.Note;

namespace GuitarProWizard.Tests.Loading;

/// <summary>Held notes that an old Guitar Pro file writes some beats or bars after the note they are held from.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class OldHeldNoteTests
{
    private const byte Tied = 2;
    private const sbyte Whole = -2;
    private const int BarTicks = 4 * 960;
    // Fret 2 on the third string from below (D, 50).
    private const int HeldKey = 52;
    private const int HeldString = 3;

    private static TestBeat WholeBeat(TestNote note) => new() { Duration = Whole, Notes = [note] };

    private static TestBeat Quarter(TestNote note) => new() { Notes = [note] };

    private static TestNote Struck => new(3, 2);

    private static TestNote Held => new(3, 0) { Kind = Tied };

    private static TestNote Other => new(1, 0);

    private static Score Load(params TestBeat[][] bars) => ScoreReader.Load(new OldSongBuilder().Build([.. bars.Select(bar => new[] { bar })]));

    private static List<Beat> Beats(Score score) =>
        [.. score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).Where(beat => beat.GraceType == GraceType.None)];

    private static Note? OnHeldString(Beat beat) => beat.GetNoteOnString(HeldString);

    private static void AssertHeldEverywhere(Score score)
    {
        var notes = Beats(score).Select(OnHeldString).ToList();
        Assert.All(notes, note => Assert.Equal(2, (int)Assert.IsType<Note>(note).Fret));
        Assert.False(notes[0]!.IsTieDestination);
        Assert.All(notes.Skip(1), note => Assert.True(note!.IsTieDestination));
    }

    private static void AssertStruckOnce(Score score, long ticks)
    {
        var midi = MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score)));
        var note = Assert.Single(midi.GetNotes(), found => (int)found.NoteNumber == HeldKey);
        Assert.Equal(ticks, note.Length);
    }

    [Theory]
    [InlineData(6)]
    [InlineData(42)]
    public void ANoteHeldOverManyBars_IsOneNote_AlsoAfterAChangeAndASave(int barCount)
    {
        var bars = new List<TestBeat[]> { new[] { WholeBeat(Struck) } };
        bars.AddRange(Enumerable.Range(0, barCount - 2).Select(_ => new[] { WholeBeat(Other) }));
        bars.Add([WholeBeat(Held)]);

        var score = Load([.. bars]);

        AssertHeldEverywhere(score);
        AssertStruckOnce(score, barCount * BarTicks);
        Assert.True(new TestEditCommand(0, barCount - 1, 0, beat => beat.Dynamics = DynamicValue.PP, "softer").Apply(score).Success);
        AssertHeldEverywhere(score);
        var reopened = TestSongs.RoundTrip(score);
        AssertHeldEverywhere(reopened);
        AssertStruckOnce(reopened, barCount * BarTicks);
    }

    [Fact]
    public void AGapOverARestAnotherStringAndAnEmptyBar_SoundsToTheEndOfTheLastPiece()
    {
        var score = Load(
            [Quarter(Struck), new TestBeat(), Quarter(Other), Quarter(Held)],
            [new TestBeat { Duration = Whole, IsUnused = true }],
            [WholeBeat(Held)],
            [WholeBeat(Other)],
            [WholeBeat(Held)]);

        AssertHeldEverywhere(score);
        AssertStruckOnce(score, 5 * BarTicks);
    }

    [Fact]
    public void AGraceBeatInTheGap_GetsNoHeldPiece()
    {
        var withGrace = new TestNote(1, 0) { Grace = new TestGrace(3, 0) };

        var score = Load([Quarter(Struck), Quarter(withGrace), Quarter(Other), Quarter(Held)]);

        AssertHeldEverywhere(score);
        var grace = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Single(beat => beat.GraceType != GraceType.None);
        Assert.Null(OnHeldString(grace));
    }

    [Fact]
    public void AHeldNoteWithoutANoteBefore_StaysStruck()
    {
        var score = Load([WholeBeat(Other)], [WholeBeat(Other)], [WholeBeat(Held)]);

        var beats = Beats(score);

        Assert.Null(OnHeldString(beats[1]));
        Assert.False(OnHeldString(beats[2])!.IsTieDestination);
        Assert.Equal(0, (int)OnHeldString(beats[2])!.Fret);
    }

    [Fact]
    public void Words_StayOnTheStruckNotes()
    {
        var builder = new OldSongBuilder { LyricsTrack = 1, Lyrics = [(1, "one two"u8.ToArray())] };

        var score = ScoreReader.Load(builder.Build([[WholeBeat(Struck)]], [[WholeBeat(Other)]], [[WholeBeat(Held)]]));

        var beats = Beats(score);
        Assert.Equal("one", beats[0].Lyrics![0]);
        Assert.Equal("two", beats[1].Lyrics![0]);
        Assert.Null(beats[2].Lyrics);
    }
}
