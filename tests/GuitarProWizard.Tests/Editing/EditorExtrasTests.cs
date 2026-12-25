using System.IO.Compression;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Editing;

/// <summary>
/// What is kept beside a song (keyswitch maps, trill speeds, pitch ranges, colours) comes along when the song or a part of it is copied:
/// an exported part, a New part and a song restored from its backup copy. The two stores are static, so these tests run one at a time.
/// </summary>
[Collection(PatternStoreCollection.Name)]
public sealed class EditorExtrasTests : IDisposable
{
    private const string Song = "\\title \"K\" . \\track \"Rests\" :4 r r r r | \\track \"Bass\" :4 r 3.6{pm} 5.6 r |";
    private const int Lead = 60;
    private const int Colour = 3;

    private readonly TempFolder folder = new("extras");
    private readonly TrackRangeStore oldRanges = TrackRanges.Store;
    private readonly TrackColourStore oldColours = TrackColours.Store;

    public EditorExtrasTests()
    {
        TrackRanges.Store = new TrackRangeStore(folder.Path);
        TrackColours.Store = new TrackColourStore(folder.Path);
    }

    public void Dispose()
    {
        TrackRanges.Store = oldRanges;
        TrackColours.Store = oldColours;
        folder.Dispose();
    }

    private static Score SongWithExtras()
    {
        var score = TestSongs.FromAlphaTex(Song);
        var bass = score.Tracks[1];
        Assert.True(KeyswitchMap.TryParse("Palm mute=C1", Lead, out var map, out _));
        KeyswitchMaps.Set(bass, map);
        TrackRanges.Set(bass, new PitchRange(30, 60));
        TrackColours.Set(bass, Colour);
        var trill = ScoreFacts.AllNotes(score).Last();
        trill.TrillValue = trill.RealValue + 1;
        trill.TrillSpeed = Duration.ThirtySecond;
        return score;
    }

    private static List<(long Time, int Pitch)> NoteOns(byte[] midi) =>
        [.. MidiFile.Read(new MemoryStream(midi)).GetTimedEvents().Where(timed => timed.Event is NoteOnEvent)
            .Select(timed => (timed.Time, (int)((NoteOnEvent)timed.Event).NoteNumber)).Order()];

    private static List<SelectedItem> BassBeats() => [.. Enumerable.Range(0, 4).Select(beat => new SelectedItem(new BeatPosition(1, 0, 0, 0, beat), null))];

    private static void AssertKeepsMapAndTrill(Score copy, Track bass)
    {
        Assert.Equal(Lead, KeyswitchMaps.LeadTicksOf(bass));
        Assert.Equal(Duration.ThirtySecond, ScoreFacts.AllNotes(copy).Last().TrillSpeed);
    }

    private static void AssertStored(string path)
    {
        var reopened = ScoreReader.LoadFile(path);
        TrackRanges.Store.Load(path, reopened);
        TrackColours.Store.Load(path, reopened);
        var only = Assert.Single(reopened.Tracks);
        Assert.Equal(new PitchRange(30, 60), TrackRanges.Custom(only));
        Assert.Equal(Colour, TrackColours.Of(only));
    }

    private string ExportBass(Score score, ExportFormat format)
    {
        Assert.Equal("", SongParts.Add(score, "Bass line", out var part));
        Assert.Equal("", SongParts.SetTrack(part!, score.Tracks[1], true));
        Assert.Equal("", SongParts.SetTrack(part!, score.Tracks[0], false));
        var request = new ExportRequest(format, folder.Path, "Band", [part]);
        var result = EditorExport.Run(score, [], request, new SheetSettings(), new SongSaver(isDemo: false));
        Assert.Equal("", result.Problem);
        return result.Files.Single();
    }

    [Fact]
    public void AnExportedPart_PlaysItsKeyswitchesAndTrillsAsTheSongDoes()
    {
        var score = SongWithExtras();

        string path = ExportBass(score, ExportFormat.Midi);

        Assert.Equal(NoteOns(MidiWriter.ToBytes(score)), NoteOns(File.ReadAllBytes(path)));
    }

    [Fact]
    public void AnExportedGuitarProPart_HasTheRangeAndColourOfItsTrack()
    {
        AssertStored(ExportBass(SongWithExtras(), ExportFormat.GuitarPro));
    }

    [Fact]
    public void ANewPart_KeepsTheMapTheTrillSpeedTheRangeAndTheColour()
    {
        var score = SongWithExtras();

        var part = NewPart.Build(score, BassBeats(), out string problem);

        Assert.Equal("", problem);
        AssertKeepsMapAndTrill(part!, part!.Tracks[0]);
        Assert.Equal("", NewPart.Write(score, BassBeats(), folder.Path, new SongSaver(isDemo: false), out string path, out _));
        AssertStored(path);
    }

    [Fact]
    public void ARestoredBackup_PlaysAsTheSongItWasMadeFrom()
    {
        var score = SongWithExtras();
        var backups = new EditorBackups(folder.Path, isDemo: false);

        Assert.Equal("", backups.Write(new BackupInfo(Path.Combine(folder.Path, "Song.gp"), "", "Song.gp"), score));
        var restored = EditorBackups.Restore(backups.LeftOver().Single(), folder.Path, folder.Path).Song!.Score;

        AssertKeepsMapAndTrill(restored, restored.Tracks[1]);
        Assert.Equal(NoteOns(MidiWriter.ToBytes(score)), NoteOns(MidiWriter.ToBytes(restored)));
    }

    [Fact]
    public void ASwungSong_KeepsItsSwingSign_InAnExportedPart_ANewPartAndARestoredBackup()
    {
        var score = TestSongs.FromAlphaTex("\\title \"S\" . \\track \"Rests\" :1 r | \\track \"Bass\" :8 1.6 2.6 3.6 4.6 5.6 6.6 7.6 8.6 |");
        List<SelectedItem> bass = [.. Enumerable.Range(0, 8).Select(beat => new SelectedItem(new BeatPosition(1, 0, 0, 0, beat), null))];
        Assert.True(new SwingCommand(bass, SwingUnit.Eighth, 66).Apply(score).Success);

        string exported = ExportBass(score, ExportFormat.GuitarPro);
        Assert.Equal("", NewPart.Write(score, bass, folder.Path, new SongSaver(isDemo: false), out string newPart, out _));
        var backups = new EditorBackups(folder.Path, isDemo: false);
        Assert.Equal("", backups.Write(new BackupInfo(Path.Combine(folder.Path, "Song.gp"), "", "Song.gp"), score));
        var restored = EditorBackups.Restore(backups.LeftOver().Single(), folder.Path, folder.Path).Song!.Score;
        string saved = Path.Combine(folder.Path, "restored.gp");
        Assert.Equal("", new SongSaver(isDemo: false).Save(restored, saved));

        Assert.All([exported, newPart, saved], path => Assert.Equal(TripletFeel.Triplet8th, ScoreReader.LoadFile(path).MasterBars[0].TripletFeel));
    }

    [Fact]
    public void ABackupCopyWithoutTheNewLists_StillGivesItsNoteValues()
    {
        var score = TestSongs.FromAlphaTex(Song);
        using var stream = new MemoryStream();
        stream.Write(GuitarProWriter.ToBytes(score));
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            using var writer = new StreamWriter(zip.CreateEntry(NotePerformanceEntry.EntryName).Open());
            writer.Write("{\"noteCount\":2,\"notes\":[{\"index\":0,\"velocity\":90,\"offsetTicks\":0,\"lengthTicks\":null,\"keyswitch\":null,\"wheel\":[]}]}");
        }

        string path = Path.Combine(folder.Path, "old.gp");
        File.WriteAllBytes(path, stream.ToArray());

        Assert.Equal(1, NotePerformanceEntry.ApplyTo(path, score));
        Assert.Equal(90, NotePerformances.Get(ScoreFacts.AllNotes(score).First())!.Velocity);
    }
}
