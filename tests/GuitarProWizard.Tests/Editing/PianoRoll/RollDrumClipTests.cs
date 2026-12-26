using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Midi;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>A drum clip that a music program wrote on channel 1 can be dropped or merged into a drum track (R2-U07-002).</summary>
public class RollDrumClipTests
{
    private const int Quarter = 960;
    private const int Kick = 36;
    private const int Snare = 38;
    private const string Drums = "\\title \"T\" . \\track \"Drums\" \\instrument percussion :4 r r r r | r r r r |";

    private static readonly RollKeyContext Context = new(0, 0, 0, true, Quarter / 2, false);

    private static EditorScreen Open() => new(new EditorSong(TestSongs.FromAlphaTex(Drums), "", SongPlace.New, [], []));

    private static RollModel ModelOf(EditorScreen screen) => RollModel.Build(screen.Score, 0, 0);

    private static MidiPart Part(bool isDrums, params int[] pitches)
    {
        var part = new MidiPart { IsDrums = isDrums };
        part.Notes.AddRange(pitches.Select((pitch, index) => new MidiNote(index * Quarter, (index * Quarter) + Quarter, pitch, 90)));
        return part;
    }

    private static MidiSong Song(params MidiPart[] parts)
    {
        var song = new MidiSong { TicksPerQuarter = Quarter };
        song.Parts.AddRange(parts);
        return song;
    }

    private static string Added(EditorScreen screen, RollKeyEdit edit)
    {
        Assert.True(edit.Command is not null, edit.Message);
        EditTestHelper.AssertUndoRestoresBytes(screen.Score, edit.Command!);
        Assert.True(screen.Apply(edit.Command!).Success);
        return string.Join(" ", RollKeyEdits.EditedNotes(ModelOf(screen)).Select(note => $"{note.Start}:{note.Pitch}"));
    }

    [Fact]
    public void Merge_AndDrop_ReadTheOnlyPartOfAClipAsDrumNumbers()
    {
        var clip = Song(Part(false, Kick, Snare));
        var merged = Open();
        var dropped = Open();

        Assert.Equal($"0:{Kick} {Quarter}:{Snare}", Added(merged, RollMidiImport.Merge(ModelOf(merged), Context, clip, merged.Score)));
        Assert.Equal($"{4 * Quarter}:{Kick} {5 * Quarter}:{Snare}", Added(dropped, RollMidiImport.Drop(ModelOf(dropped), Context, clip, 4 * Quarter)));
    }

    [Fact]
    public void Merge_OfAFileWithBothChannels_TakesOnlyTheDrumChannel()
    {
        var screen = Open();

        var edit = RollMidiImport.Merge(ModelOf(screen), Context, Song(Part(false, 60, 62), Part(true, Snare)), screen.Score);

        Assert.Equal($"0:{Snare}", Added(screen, edit));
    }

    [Fact]
    public void Merge_OfSeveralPartsWithoutADrumChannel_IsRefused()
    {
        var edit = RollMidiImport.Merge(ModelOf(Open()), Context, Song(Part(false, 60), Part(false, 40)), Open().Score);

        Assert.Null(edit.Command);
        Assert.Equal("This MIDI file has several parts and none of them is on the drum channel (10), so ScoreShaper cannot tell which one is the drums.", edit.Message);
    }

    [Fact]
    public void Merge_OfAFileWithoutNotes_SaysSo()
    {
        var edit = RollMidiImport.Merge(ModelOf(Open()), Context, Song(Part(false)), Open().Score);

        Assert.Equal("This MIDI file has no notes.", edit.Message);
    }
}
