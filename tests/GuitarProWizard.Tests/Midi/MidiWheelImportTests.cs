using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Midi;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;
using Note = AlphaTab.Model.Note;
using static GuitarProWizard.Tests.Midi.MidiTestFiles;

namespace GuitarProWizard.Tests.Midi;

/// <summary>The pitch wheel of a MIDI file. The file counts 480 ticks to the quarter note, the song 960.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class MidiWheelImportTests
{
    private const int FullWheel = 8191;

    private static List<Note> Notes(Score score) => [.. TrackSongs.Notes(score.Tracks[0]).Where(note => !note.IsTieDestination)];

    private static (int, int)[] CurveOf(Note note) =>
        [.. (NotePerformances.Get(note)?.Wheel ?? []).Select(point => (point.Tick, point.Value))];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WithoutABendRange_AFullWheelIsAWholeToneBend(bool returnsAtTheEnd)
    {
        var events = new List<(long, MidiEvent)>(MidiTestFiles.NoteEvents(0, Quarter, 57)) { Wheel(240, FullWheel) };
        if (returnsAtTheEnd)
        {
            events.Add(Wheel(Quarter - 1, 0));
        }

        var score = MidiImporter.ToScore(BytesOf(Chunk(events)), []);

        Assert.Equal([(0, 0), (479, 0), (480, 1024)], CurveOf(Notes(score)[0]));
        using var folder = new TempFolder("midi-wheel");
        string path = Path.Combine(folder.Path, "Bend.gp");
        Assert.Equal("", new SongSaver(_ => "", _ => true, null, false).Save(score, path));
        // 4 quarter tones are a whole step.
        Assert.Equal(4, Notes(ScoreReader.LoadFile(path))[0].BendPoints!.Max(point => point.Value));
    }

    [Fact]
    public void ABendRangeOfTwelve_IsFollowed()
    {
        var chunk = Chunk(
            [Control(0, 101, 0), Control(0, 100, 0), Control(0, 6, 12), Wheel(0, 4096), .. MidiTestFiles.NoteEvents(0, Quarter, 57)]);

        var score = MidiImporter.ToScore(BytesOf(chunk), []);

        Assert.Equal([(0, 3072)], CurveOf(Notes(score)[0]));
    }

    [Fact]
    public void ARangeSetInAnotherTrackOfTheChannel_Counts_AndItsHundredthsToo()
    {
        // 1 half step and 50 hundredths; the choice then ends, so the later 6 changes nothing.
        var setup = Chunk(
            Control(0, 101, 0), Control(0, 100, 0), Control(0, 6, 1), Control(0, 38, 50),
            Control(0, 101, 127), Control(0, 100, 127), Control(0, 6, 24));
        var notes = Chunk([Wheel(0, 4096), .. MidiTestFiles.NoteEvents(0, Quarter, 57)]);

        var score = MidiImporter.ToScore(BytesOf(setup, notes), []);

        Assert.Equal([(0, 384)], CurveOf(Notes(score)[0]));
    }

    [Fact]
    public void AWheelSetBeforeTheNote_IsItsFirstPoint_AndANoteInTheCentreGetsNone()
    {
        var chunk = Chunk(
        [
            Wheel(0, 4096), .. MidiTestFiles.NoteEvents(Quarter, 2 * Quarter, 57),
            Wheel(2 * Quarter, 0), .. MidiTestFiles.NoteEvents(2 * Quarter, 3 * Quarter, 59),
        ]);

        var score = MidiImporter.ToScore(BytesOf(chunk), []);

        Assert.Equal([(0, 512)], CurveOf(Notes(score)[0]));
        Assert.Empty(CurveOf(Notes(score)[1]));
    }

    [Fact]
    public void TheAppsOwnCurveInSmallSteps_ReadsItsNumbersBack()
    {
        var original = TrackSongs.Build("\\track \"Guitar\" :4 5.3 5.3 r r |");
        PitchWheelPoint[] curve = [new(0, 0), new(120, 60), new(240, 120), new(360, 180), new(480, 240)];
        NotePerformances.Set(Notes(original)[0], new NotePerformance(PitchWheel: curve));

        var score = MidiImporter.ToScore(MidiWriter.ToBytes(original), []);

        Assert.Equal([(0, 0), (120, 60), (240, 120), (360, 180), (480, 240)], CurveOf(Notes(score)[0]));
        Assert.Empty(CurveOf(Notes(score)[1]));
    }

    [Fact]
    public void ABentNoteOfASongSavedByTheApp_KeepsItsBend()
    {
        var original = TrackSongs.Build("\\track \"Guitar\" :4 5.3{b (0 4)} 5.3 r r |");

        var score = MidiImporter.ToScore(MidiWriter.ToBytes(original), []);

        // The writer reaches the whole step (1024) at the note's very end.
        Assert.Equal((960, 1024), CurveOf(Notes(score)[0])[^1]);
        Assert.Empty(CurveOf(Notes(score)[1]));
    }

    [Fact]
    public void AWheelSetAtTheNoteEnd_BelongsToTheNextNote()
    {
        var chunk = Chunk(
            [.. MidiTestFiles.NoteEvents(0, Quarter, 57), Wheel(Quarter, 4096), .. MidiTestFiles.NoteEvents(Quarter, 2 * Quarter, 59)]);

        var score = MidiImporter.ToScore(BytesOf(chunk), []);

        Assert.Empty(CurveOf(Notes(score)[0]));
        Assert.Equal([(0, 512)], CurveOf(Notes(score)[1]));
    }
}
