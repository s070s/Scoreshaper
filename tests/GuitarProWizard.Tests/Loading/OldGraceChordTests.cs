using AlphaTab.Model;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Tracks;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;
using Note = AlphaTab.Model.Note;

namespace GuitarProWizard.Tests.Loading;

/// <summary>Grace notes of a chord in old Guitar Pro songs.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class OldGraceChordTests
{
    private const byte Slide = 1;
    private const byte HammerOn = 3;
    private const byte DrumFlags = 1;

    private static List<Beat> Beats(Score score) => [.. score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats];

    private static List<Beat> GraceBeats(Score score) => [.. Beats(score).Where(beat => beat.GraceType != GraceType.None)];

    private static Score Load(params TestNote[] notes) => ScoreReader.Load(new OldSongBuilder().Build([[new TestBeat { Notes = notes }]]));

    [Theory]
    [InlineData(Slide)]
    [InlineData(HammerOn)]
    public void TwoGraceNotesOnAChord_AreOneBeatThatLeadsToItsNotes(byte transition)
    {
        var score = Load(
            new TestNote(3, 5) { Grace = new TestGrace(3, transition) },
            new TestNote(4, 7) { Grace = new TestGrace(5, transition) });

        var grace = Assert.Single(GraceBeats(score));
        var main = Beats(score)[1];
        Assert.Equal(2, grace.Notes.Count);
        Assert.Equal(Duration.Eighth, grace.Duration);
        Assert.All(grace.Notes.ToList(), note =>
        {
            Note target = main.GetNoteOnString(note.String)!;
            Assert.Same(target, transition == Slide ? note.SlideTarget : note.HammerPullDestination);
        });
        var keys = MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetNotes().ToList();
        Assert.Equal(keys.First(note => (int)note.NoteNumber == 53).Time, keys.First(note => (int)note.NoteNumber == 60).Time);
    }

    [Fact]
    public void GraceNotesBeforeAndOnTheBeat_StayOneBeatOfEachKind()
    {
        var score = Load(
            new TestNote(2, 5) { Grace = new TestGrace(3, 0) },
            new TestNote(3, 5) { Grace = new TestGrace(3, 0) },
            new TestNote(4, 7) { Grace = new TestGrace(5, 0) { IsOnBeat = true } });

        var graces = GraceBeats(score);

        Assert.Equal([1, 2], graces.Select(beat => beat.Notes.Count).Order());
        Assert.Equal([GraceType.OnBeat, GraceType.BeforeBeat], graces.Select(beat => beat.GraceType).Order());
    }

    [Fact]
    public void AFlamOnTwoDrums_IsOneGraceBeatWithTwoHits()
    {
        var builder = new OldSongBuilder { Tracks = [new TestTrack("Drums", DrumFlags) { Channel = 10 }] };
        TestNote[] hits = [new TestNote(5, 38) { Grace = new TestGrace(38, 0) }, new TestNote(6, 36) { Grace = new TestGrace(36, 0) }];

        var score = ScoreReader.Load(builder.Build([[new TestBeat { Notes = hits }]]));

        var grace = Assert.Single(GraceBeats(score));
        Assert.Equal([36, 38], grace.Notes.Select(DrumSounds.SoundingPitch).Order());
    }

    [Fact]
    public void OneGraceNote_StaysAsItIs()
    {
        var score = Load(new TestNote(3, 5) { Grace = new TestGrace(3, 0) }, new TestNote(4, 7));

        var grace = Assert.Single(GraceBeats(score));
        Assert.Single(grace.Notes.ToList());
        Assert.Equal(Duration.Eighth, grace.Duration);
    }

    [Fact]
    public void TwoGraceBeatsOfAGuitarProSong_AreNotTouched()
    {
        var made = TestSongs.FromAlphaTex("\\track \"G\" :32 3.3{gr} 5.3{gr} :4 7.3 r r r |");

        var reopened = TestSongs.RoundTrip(made);

        Assert.Equal(2, GraceBeats(reopened).Count);
    }
}
