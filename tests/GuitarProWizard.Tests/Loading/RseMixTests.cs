using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using AlphaTab.Model;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Loading;

/// <summary>The volume, pan and master volume changes of a Guitar Pro 6 to 8 file, which alphaTab's reader passes over.</summary>
public sealed class RseMixTests
{
    private const long Bar = 3840;
    private const int VolumeController = 7;
    private const int PanController = 10;
    private const int OwnLevel = 12; // 0.75 in the file, 96 in the MIDI
    private const string ScoreEntry = "Content/score.gpif";
    private const string MasterVolume = "DSPParam_00";
    private const string TrackPan = "DSPParam_11";
    private const string TrackVolume = "DSPParam_12";

    private const string Quarters = ":4 0.6 0.6 0.6 0.6 | 0.6 0.6 0.6 0.6 | 0.6 0.6 0.6 0.6 | 0.6 0.6 0.6 0.6 | 0.6 0.6 0.6 0.6 |";
    private const string SixQuarters = "\\ts 6 4 :4 0.6 0.6 0.6 0.6 0.6 0.6 | 0.6 0.6 0.6 0.6 0.6 0.6 |";

    private static XElement Change(string type, int bar, string position, string value, bool glides = false) =>
        new("Automation",
            new XElement("Type", type), new XElement("Linear", glides ? "true" : "false"), new XElement("Bar", bar),
            new XElement("Position", position), new XElement("Visible", "true"), new XElement("Value", value));

    private static XElement ChannelStripOf(XElement root, int track) =>
        root.Element("Tracks")!.Elements("Track").ElementAt(track).Element("RSE")!.Element("ChannelStrip")!;

    private static void ChangeTrack(XElement root, int track, params XElement[] changes) =>
        ChannelStripOf(root, track).Add(new XElement("Automations", changes));

    private static void ChangeMaster(XElement root, params XElement[] changes) =>
        root.Element("MasterTrack")!.Add(new XElement("RSE", new XElement("Master",
            new XElement("Effect", new XAttribute("id", "I01_VolumeAndPan"), new XElement("Automations", changes)))));

    /// <summary>A .gp file of the song, its score text changed.</summary>
    private static byte[] GuitarProFile(string alphaTex, Action<XElement> change, params int[] levels)
    {
        var score = TestSongs.FromAlphaTex(alphaTex);
        for (int track = 0; track < score.Tracks.Count; track++)
        {
            score.Tracks[track].PlaybackInfo.Volume = track < levels.Length ? levels[track] : OwnLevel;
            score.Tracks[track].PlaybackInfo.Balance = 8;
        }

        var stream = new MemoryStream();
        stream.Write(TestSongs.ToGuitarProBytes(score));
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            var entry = zip.GetEntry(ScoreEntry)!;
            XDocument document;
            using (var reader = entry.Open())
            {
                document = XDocument.Load(reader);
            }

            change(document.Root!);
            entry.Delete();
            using var writer = zip.CreateEntry(ScoreEntry).Open();
            document.Save(writer);
        }

        return stream.ToArray();
    }

    [Fact]
    public void ARunThatWritesAGuitarProFile_NamesTheVolumeChangesItLoses()
    {
        using var folder = new TempFolder("rse-run");
        string input = Path.Combine(folder.Path, "in");
        Directory.CreateDirectory(input);
        string path = Path.Combine(input, "song.gp");
        File.WriteAllBytes(path, GuitarProFile(Quarters, root => ChangeTrack(root, 0, Change(TrackVolume, 0, "0", "0.75"), Change(TrackVolume, 2, "0", "0.5"))));
        var settings = BuiltInPresets.Create(BuiltInPresets.ConvertOnlyPresetName);
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = Path.Combine(folder.Path, "out");
        settings.Output.Format = OutputFormat.GuitarPro;

        var report = new SongProcessor(settings, false, new HashSet<string>()).Process(path, "song.gp", _ => { }, CancellationToken.None);

        Assert.True(report.Status == FileStatus.Success, report.Reason);
        Assert.Contains(report.Warnings.Concat(report.Parts.SelectMany(part => part.Warnings)), warning => warning.Contains("the volume and pan changes inside the song are left out (1 track)", StringComparison.Ordinal));
    }

    /// <summary>The values of a controller on the track's first channel as (tick, value), in the order of the MIDI file.</summary>
    private static List<(long Tick, int Value)> Values(Score score, int controller, int track = 0)
    {
        int channel = (int)score.Tracks[track].PlaybackInfo.PrimaryChannel;
        return [.. MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetTimedEvents()
            .Where(timed => timed.Event is ControlChangeEvent change && change.ControlNumber == controller && change.Channel == channel)
            .Select(timed => (timed.Time, (int)((ControlChangeEvent)timed.Event).ControlValue))];
    }

    private static Score Loaded(string alphaTex, Action<XElement> change, params int[] levels) => ScoreReader.Load(GuitarProFile(alphaTex, change, levels));

    [Fact]
    public void AVolumeAndAPanChange_AreInTheMidiAtTheirBars()
    {
        var score = Loaded(Quarters, root => ChangeTrack(root, 0, Change(TrackVolume, 2, "0", "0.5"), Change(TrackPan, 1, "0", "0.25")));

        Assert.Equal([(0L, 96), (Bar * 2, 64)], Values(score, VolumeController));
        Assert.Equal([(0L, 64), (Bar, 32)], Values(score, PanController));
    }

    [Fact]
    public void TwoTracksWithTheSameNumber_AreRead_AndTheLaterOneCounts()
    {
        var score = Loaded(Quarters, root =>
        {
            var tracks = root.Element("Tracks")!;
            var later = new XElement(tracks.Element("Track")!);
            later.Element("Name")!.Value = "Later";
            tracks.Add(later);
            ChangeTrack(root, 1, Change(TrackVolume, 2, "0", "0.5"));
        });

        Assert.Equal("Later", Assert.Single(score.Tracks).Name);
        Assert.Equal([(0L, 96), (Bar * 2, 64)], Values(score, VolumeController));
    }

    [Fact]
    public void AGlidingMasterFade_FallsStepByStepToSilence()
    {
        var score = Loaded(Quarters, root => ChangeMaster(root,
            Change(MasterVolume, 0, "0", "0.8"), Change(MasterVolume, 1, "0", "0.8", glides: true), Change(MasterVolume, 3, "0", "0")));

        var steps = Enumerable.Range(1, 7).Select(step => (Bar + (step * 960L), 96 - (step * 12)));

        Assert.Equal([(0L, 96), .. steps, (Bar * 3, 0)], Values(score, VolumeController));
    }

    [Fact]
    public void ABypassedChange_GivesNothing()
    {
        var score = Loaded(Quarters, root => ChannelStripOf(root, 0).Add(new XElement("BypassedAutomations", Change(TrackVolume, 2, "0", "0.5"))));

        Assert.Equal([(0L, 96)], Values(score, VolumeController));
    }

    [Fact]
    public void AChangeAtTheStartOfTheSong_CountsFromTheFirstNote()
    {
        var score = Loaded(Quarters, root =>
        {
            var parameters = ChannelStripOf(root, 0).Element("Parameters")!;
            var numbers = parameters.Value.Split(' ');
            numbers[12] = "0.8";
            parameters.Value = string.Join(' ', numbers);
            ChangeTrack(root, 0, Change(TrackVolume, 0, "0", "0.37"));
        });

        Assert.Equal([(0L, 47)], Values(score, VolumeController));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ATrackThatStartsAtZeroAndIsTurnedUpLater_GetsItsLevelAndStaysSilentUntilThen(bool glides)
    {
        var score = Loaded(Quarters, root =>
        {
            var parameters = ChannelStripOf(root, 0).Element("Parameters")!;
            var numbers = parameters.Value.Split(' ');
            numbers[12] = "0";
            parameters.Value = string.Join(' ', numbers);
            ChangeTrack(root, 0, Change(TrackVolume, 0, "0", "0", glides), Change(TrackVolume, 1, "0", "1"));
        });

        Assert.Equal(16, score.Tracks[0].PlaybackInfo.Volume);
        var values = Values(score, VolumeController);
        Assert.Equal((0L, 0), values[0]);
        Assert.Equal((Bar, 127), values[^1]);
        Assert.Single(values, value => value.Tick == 0);
    }

    [Theory]
    [InlineData(Quarters, "0.5", 1920)]
    [InlineData(SixQuarters, "0.5", 2880)]
    [InlineData(Quarters, "1", 3840)]
    public void ThePositionIsAShareOfTheBar(string song, string position, long tick)
    {
        var score = Loaded(song, root => ChangeTrack(root, 0, Change(TrackVolume, 0, position, "0.5")));

        Assert.Equal([(0L, 96), (tick, 64)], Values(score, VolumeController));
    }

    [Fact]
    public void TheMasterVolumeIsMeasuredByItsHighestValue()
    {
        const string TwoTracks = "\\track \"A\" " + Quarters + " \\track \"B\" " + Quarters;
        var score = Loaded(TwoTracks, root => ChangeMaster(root, Change(MasterVolume, 0, "0", "0.2", glides: true), Change(MasterVolume, 4, "0", "0.8")), 8, 12);

        foreach (var (track, start, end) in new[] { (0, 16, 64), (1, 24, 96) })
        {
            var values = Values(score, VolumeController, track);
            Assert.Equal([(0L, start)], values.Where(value => value.Tick == 0));
            Assert.Equal((Bar * 4, end), values[^1]);
        }
    }

    [Fact]
    public void AMasterVolumeThatBeginsAtZero_FadesIn()
    {
        var score = Loaded(Quarters, root => ChangeMaster(root, Change(MasterVolume, 0, "0", "0", glides: true), Change(MasterVolume, 2, "0", "0.8")));

        var values = Values(score, VolumeController);

        Assert.Equal((0L, 0), values[0]);
        Assert.Equal((Bar * 2, 96), values[^1]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AGuitarPro6File_HasItsChangesToo(bool isCompressed)
    {
        byte[] zip = GuitarProFile(Quarters, root => ChangeTrack(root, 0, Change(TrackVolume, 2, "0", "0.5")));
        using var archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
        using var text = new MemoryStream();
        using (var entry = archive.GetEntry(ScoreEntry)!.Open())
        {
            entry.CopyTo(text);
        }

        byte[] container = ContainerOf(text.ToArray());

        var score = ScoreReader.Load(isCompressed ? Compressed(container) : container);

        Assert.Equal([(0L, 96), (Bar * 2, 64)], Values(score, VolumeController));
    }

    [Fact]
    public void ASaveOverTheFile_NamesAMasterFadeAsLost()
    {
        using var folder = new TempFolder("rse-losses");
        string path = Path.Combine(folder.Path, "fade.gp");
        File.WriteAllBytes(path, GuitarProFile(Quarters, root => ChangeMaster(root, Change(MasterVolume, 2, "0", "0"))));

        Assert.Contains("olume changes", GuitarProFileLosses.Sentence(path));
    }

    /// <summary>A "BCFS" file with one entry, score.gpif: blocks of 4,096 bytes, the first one empty, then the entry's head, then its bytes.</summary>
    internal static byte[] ContainerOf(byte[] scoreText)
    {
        const int Block = 4096;
        int contentBlocks = (scoreText.Length + Block - 1) / Block;
        var data = new byte[Block * (2 + contentBlocks)];
        BitConverter.GetBytes(2).CopyTo(data, Block);
        Encoding.ASCII.GetBytes("score.gpif").CopyTo(data, Block + 4);
        BitConverter.GetBytes(scoreText.Length).CopyTo(data, Block + 0x8C);
        for (int index = 0; index < contentBlocks; index++)
        {
            BitConverter.GetBytes(2 + index).CopyTo(data, Block + 0x94 + (4 * index));
        }

        scoreText.CopyTo(data, Block * 2);
        return [.. "BCFS"u8, .. data];
    }

    /// <summary>The same as a "BCFZ" file, packed with "new bytes" pieces only.</summary>
    internal static byte[] Compressed(byte[] container)
    {
        var packed = new List<byte>();
        int pending = 0;
        int count = 0;
        void Add(int bit)
        {
            pending = (pending << 1) | bit;
            if (++count == 8)
            {
                packed.Add((byte)pending);
                (pending, count) = (0, 0);
            }
        }

        for (int start = 0; start < container.Length; start += 3)
        {
            int length = Math.Min(3, container.Length - start);
            Add(0);
            Add(length & 1);
            Add((length >> 1) & 1);
            for (int index = start; index < start + length; index++)
            {
                for (int bit = 7; bit >= 0; bit--)
                {
                    Add((container[index] >> bit) & 1);
                }
            }
        }

        while (count != 0)
        {
            Add(0);
        }

        return [.. "BCFZ"u8, .. BitConverter.GetBytes(container.Length), .. packed];
    }
}
