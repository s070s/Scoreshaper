using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Loading;

/// <summary>A note of an old Guitar Pro file with a sounding length of its own sounds that long.</summary>
[Collection(AlphaTabCollection.Name)]
public class OldOwnLengthTests
{
    private const sbyte Half = -1;
    private const sbyte Quarter = 0;
    private const sbyte Eighth = 1;

    private static TestNote Note => new(6, 3);

    private static TestBeat Beat(sbyte duration, params TestNote[] notes) => new() { Duration = duration, Notes = notes };

    /// <summary>One eighth with the note, then rests up to the end of the bar, or a second note after one quarter.</summary>
    private static TestBeat[] Bar(TestNote note, bool hasNextNote = false) =>
        [Beat(Eighth, note), Beat(Eighth), hasNextNote ? Beat(Quarter, Note) : Beat(Quarter), Beat(Half)];

    private static AlphaTab.Model.Score Load(int version, params TestBeat[][] bars) =>
        ScoreReader.Load(new OldSongBuilder { Version = version }.Build([.. bars.Select(bar => new[] { bar })]));

    private static int? LengthOf(AlphaTab.Model.Score score, int bar = 0, int beat = 0) =>
        NotePerformances.Get(score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[beat].Notes[0])?.LengthTicks;

    [Fact]
    public void AGp4Eighth_WithTheLengthOfAHalfNote_SoundsTwoQuartersInMidi()
    {
        var score = Load(400, Bar(Note with { OwnLength = (Half, 0) }));

        var file = MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score)));

        short quarter = ((TicksPerQuarterNoteTimeDivision)file.TimeDivision).TicksPerQuarterNote;
        Assert.Equal(2 * quarter, file.GetNotes().First().Length);
    }

    [Fact]
    public void ALongerNote_EndsWhereTheNextNoteOnItsStringStarts() =>
        Assert.Equal(960, LengthOf(Load(400, Bar(Note with { OwnLength = (Half, 0) }, hasNextNote: true))));

    [Theory]
    [InlineData(2.0, false, 960)]
    [InlineData(4.0, false, 1920)]
    [InlineData(4.0, true, 960)]
    public void AGp5Share_IsAShareOfTheWrittenLength(double share, bool hasNextNote, int ticks) =>
        Assert.Equal(ticks, LengthOf(Load(500, Bar(Note with { Share = share }, hasNextNote))));

    [Fact]
    public void APalmMutedNote_IsUnchanged() => Assert.Null(LengthOf(Load(500, Bar(Note with { Share = 0.75, IsPalmMuted = true }))));

    [Fact]
    public void ADrumHit_IsUnchanged()
    {
        var builder = new OldSongBuilder { Tracks = [new TestTrack("Drums", 0x01) { Channel = 10 }] };
        byte[] bytes = builder.Build([Bar(new TestNote(6, 36) { Share = 2 })]);

        Assert.Null(LengthOf(ScoreReader.Load(bytes)));
    }

    [Theory]
    [InlineData(400)]
    [InlineData(500)]
    public void ANoteHeldIntoTheNextNote_IsUnchanged_AndTheSameNoteAloneIsNot(int version)
    {
        var shortened = Note with { OwnLength = (Eighth, 0), Share = 0.5 };
        TestBeat[] first = [Beat(Quarter), Beat(Quarter), Beat(Quarter), Beat(Quarter, shortened)];

        var tied = Load(version, first, [Beat(Quarter, Note with { Kind = 2 }), Beat(Quarter), Beat(Half)]);
        var alone = Load(version, first, [Beat(Quarter), Beat(Quarter), Beat(Half)]);

        Assert.Null(LengthOf(tied, beat: 3));
        Assert.Equal(480, LengthOf(alone, beat: 3));
    }

    [Theory]
    [InlineData(Quarter, null)]
    [InlineData(Eighth, 480)]
    public void ADottedGp4Quarter_WhoseBytesSayQuarter_IsAsWritten(sbyte own, int? ticks)
    {
        var dotted = Beat(Quarter, Note with { OwnLength = (own, 0) }) with { IsDotted = true };

        var score = Load(400, [dotted, Beat(Eighth), Beat(Half)]);

        Assert.Equal(ticks, LengthOf(score));
    }

    [Fact]
    public void ALengthThatIsAsWritten_GivesNoExactValue() =>
        Assert.Null(LengthOf(Load(400, Bar(Note with { OwnLength = (Eighth, 0) }))));
}
