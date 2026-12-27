using AlphaTab.Model;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Export;

/// <summary>The strokes of a rasgueado and the ties around them: no held part is silent, and no key sounds twice.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class RasgueadoTieTests
{
    private const int Quarter = 960;

    private static Score Strummed(string beats, params int[] strummed)
    {
        var score = TestSongs.FromAlphaTex($"\\title \"T\" . {beats} |");
        foreach (int beat in strummed)
        {
            score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[beat].Rasgueado = Rasgueado.Ii;
        }

        return score;
    }

    private static List<IGrouping<int, Melanchall.DryWetMidi.Interaction.Note>> NotesByKey(Score score) =>
        [.. MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetNotes().OrderBy(note => note.Time).GroupBy(note => (int)note.NoteNumber)];

    private static void AssertNoKeySoundsTwice(List<IGrouping<int, Melanchall.DryWetMidi.Interaction.Note>> keys)
    {
        foreach (var notes in keys)
        {
            var sounds = notes.ToList();
            Assert.All(Enumerable.Range(1, sounds.Count - 1), index => Assert.True(sounds[index - 1].EndTime <= sounds[index].Time, $"key {notes.Key}"));
        }
    }

    [Fact]
    public void TheLastStroke_LastsToTheEndOfTheHeldPart()
    {
        var keys = NotesByKey(Strummed(":4 (0.6 2.5) :2 (-.6 -.5) :4 r", 0));

        Assert.Equal(2, keys.Count);
        Assert.All(keys, notes => Assert.Equal(2, notes.Count()));
        Assert.All(keys, notes => Assert.Equal(3L * Quarter, notes.Last().EndTime));
        AssertNoKeySoundsTwice(keys);
    }

    [Fact]
    public void AHeldNoteOfAStrummedChord_EndsWhereItsStrokesBegin()
    {
        var keys = NotesByKey(Strummed(":4 0.6 (-.6 2.5 2.4) r r", 1));

        var held = keys.Single(notes => notes.Key == 40).ToList();
        Assert.Equal(3, held.Count);
        Assert.Equal(Quarter, held[0].EndTime);
        Assert.Equal(2L * Quarter, held[^1].EndTime);
        AssertNoKeySoundsTwice(keys);
    }

    [Fact]
    public void AStrummedChordTiedIntoAStrummedOne_AndOnIntoAPlainPart_HasNoGap()
    {
        var keys = NotesByKey(Strummed(":4 0.6 -.6 -.6 r", 0, 1));

        var sounds = Assert.Single(keys).ToList();
        Assert.Equal(4, sounds.Count);
        Assert.Equal(Quarter, sounds[1].EndTime);
        Assert.Equal(3L * Quarter, sounds[^1].EndTime);
        AssertNoKeySoundsTwice(keys);
    }

    [Fact]
    public void AStrummedChordThatIsNotTied_KeepsItsStrokes()
    {
        var keys = NotesByKey(Strummed(":4 (0.6 2.5) r r r", 0));

        Assert.All(keys, notes => Assert.Equal(2, notes.Count()));
        Assert.All(keys, notes => Assert.InRange(notes.Last().EndTime, Quarter - 40, Quarter + 40));
    }
}
