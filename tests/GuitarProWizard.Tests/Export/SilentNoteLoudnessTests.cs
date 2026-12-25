using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Export;

/// <summary>SS-QB-C04-C04: a tied piece and the target of a legato slide make no note of their own, so a hairpin or an exact loudness must not take a neighbour's.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class SilentNoteLoudnessTests
{
    private static List<(long Time, int Velocity)> Played(Score score) =>
        [.. MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetNotes().OrderBy(note => note.Time).Select(note => (note.Time, (int)note.Velocity))];

    [Theory]
    [InlineData(CrescendoType.Decrescendo, -1)]
    [InlineData(CrescendoType.Crescendo, 1)]
    public void ATiedPieceUnderAHairpin_LeavesTheNoteAfterTheLineAlone(CrescendoType type, int sign)
    {
        var score = TestSongs.FromAlphaTex(":4 1.6 1.6 -.6 1.6 | 1.6 r r r |");
        var plain = Played(score);
        foreach (var beat in score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats)
        {
            beat.Crescendo = type;
        }

        var changes = Played(score).Zip(plain, (now, before) => (now.Time, now.Velocity - before.Velocity));

        Assert.Equal([(0L, 0), (960L, sign * 11), (2880L, sign * 32), (3840L, 0)], changes);
    }

    [Fact]
    public void AnExactLoudnessOnTheTargetOfALegatoSlide_DoesNotReachTheNextNote()
    {
        var score = TestSongs.FromAlphaTex(":4 1.6{sl} 3.6 3.6 r |");
        var plain = Played(score);
        NotePerformances.Set(score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[1].Notes[0], new NotePerformance { Velocity = 40 });

        Assert.Equal(plain, Played(score));
    }
}
