using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Midi;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Midi;

/// <summary>The drum kit of a MIDI file (the sound number on channel 10) stays with the song.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class MidiDrumKitTests
{
    private const int Brush = 40;
    private const int DrumChannel = 9;

    private static byte[] Song(int kit) => MidiTestFiles.BytesOf(
        MidiTestFiles.Chunk(MidiTestFiles.NoteEvents(0, 480, 60)),
        MidiTestFiles.Chunk([MidiTestFiles.ProgramAt(0, kit, DrumChannel), .. MidiTestFiles.NoteEvents(0, 480, 38, DrumChannel)]));

    private static Score Open(int kit) => MidiImporter.ToScore(Song(kit), []);

    private static List<int> DrumPrograms(Score score) => score.Tracks.Where(track => track.IsPercussion).Select(track => (int)track.PlaybackInfo.Program).ToList();

    private static List<int> ProgramsOnChannelTen(byte[] midiBytes) => MidiFile.Read(new MemoryStream(midiBytes)).GetTrackChunks()
        .SelectMany(chunk => chunk.Events).OfType<ProgramChangeEvent>().Where(change => (int)change.Channel == DrumChannel)
        .Select(change => (int)change.ProgramNumber).ToList();

    private static int DrumTrack(Score score) => score.Tracks.ToList().FindIndex(track => track.IsPercussion);

    [Fact]
    public void TheKitOfTheFile_IsOnTheDrumTrack_AndInTheSavedMidi()
    {
        var score = Open(Brush);

        Assert.Equal([Brush], DrumPrograms(score));
        byte[] saved = MidiWriter.ToBytes(score);
        Assert.Equal([Brush], ProgramsOnChannelTen(saved).Distinct());
        Assert.Equal([Brush], DrumPrograms(MidiImporter.ToScore(saved, [])));
    }

    [Fact]
    public void TheStandardKit_StaysZero_AndIsNotNamed()
    {
        var warnings = new List<string>();

        var score = MidiImporter.ToScore(Song(0), warnings);

        var again = MidiImporter.ToScore(MidiWriter.ToBytes(score), warnings);

        Assert.Equal([0], DrumPrograms(score));
        Assert.Equal([0], DrumPrograms(again));
        Assert.DoesNotContain(warnings, warning => warning.Contains("kit", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(40, "the brush drum kit")]
    [InlineData(32, "the jazz drum kit")]
    public void AnotherKit_IsNamedInTheLeftOutSentence(int kit, string name)
    {
        var warnings = new List<string>();

        MidiImporter.ToScore(Song(kit), warnings);

        Assert.Contains($"Not taken over from this MIDI file: {name} (only the Editor keeps it, for Play and MIDI files).", warnings);
    }

    [Fact]
    public void ADuplicatedAndAnAddedDrumTrack_KeepTheKit_AlsoAfterTheFirstIsDeleted()
    {
        var score = Open(Brush);

        Assert.True(new DuplicateTrackCommand(DrumTrack(score)).Apply(score).Success);
        Assert.True(new AddTrackCommand(InstrumentFamily.Drums, 0, "More drums").Apply(score).Success);

        Assert.Equal([Brush, Brush, Brush], DrumPrograms(score));
        Assert.Equal(Brush, ProgramsOnChannelTen(MidiWriter.ToBytes(score))[^1]);
        var delete = new DeleteTrackCommand(DrumTrack(score));
        Assert.True(delete.Apply(score).Success);
        Assert.Equal([Brush, Brush], DrumPrograms(score));
        delete.Undo(score);
        Assert.Equal([Brush, Brush, Brush], DrumPrograms(score));
    }

    [Fact]
    public void AnExportedDrumPart_AndASaveWithoutAHiddenTrack_HaveTheKit()
    {
        var score = Open(Brush);
        using var folder = new TempFolder("drumkit");
        var pitched = score.Tracks[1 - DrumTrack(score)];
        Assert.Equal("", SongParts.Add(score, "Drums only", out var part));
        Assert.Equal("", SongParts.SetTrack(part!, pitched, false));

        var exported = EditorExport.Run(score, [], new ExportRequest(ExportFormat.Midi, folder.Path, "Band", [part]), new SheetSettings(), new SongSaver(isDemo: false));
        pitched.IsVisibleOnMultiTrack = false;
        string saved = Path.Combine(folder.Path, "shown.mid");
        Assert.Equal("", new SongSaver(isDemo: false).Save(score, saved, new SaveOptions(LeaveOutHiddenTracks: true)));

        Assert.Equal("", exported.Problem);
        Assert.Equal([Brush], ProgramsOnChannelTen(File.ReadAllBytes(Assert.Single(exported.Files))).Distinct());
        Assert.Equal([Brush], ProgramsOnChannelTen(File.ReadAllBytes(saved)).Distinct());
    }
}
