using AlphaTab.Model;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;
using Melanchall.DryWetMidi.Interaction;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Common;
using GuitarProWizard.Tests.Editing.Stage2;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Midi;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using System.IO.Compression;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Validation;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Loading;

[Collection(AlphaTabCollection.Name)]
/// <summary>Fixes made while loading, so saved .gp files keep drum sounds and bends.</summary>
public sealed class LoadFixTests
{
    [Theory]
    [InlineData("<?xml version=\"1.0\"?><!DOCTYPE score-partwise SYSTEM \"missing.dtd\"><score-partwise />", true)]
    [InlineData("<!-- a comment --><score-timewise />", true)]
    [InlineData("<GPIF />", false)]
    [InlineData("\\title \"T\" . :4 0.6 |", false)]
    public void IsMusicXml_LooksAtTheFirstElement(string text, bool expected)
    {
        Assert.Equal(expected, FileSignatures.IsMusicXml(System.Text.Encoding.UTF8.GetBytes(text)));
    }

    [Theory]
    [InlineData("META-INF/container.xml", true)]
    [InlineData("Content/score.gpif", false)]
    public void IsMusicXml_KnowsACompressedFileByItsContainer(string entry, bool expected)
    {
        using var output = new MemoryStream();
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            zip.CreateEntry(entry);
        }

        Assert.Equal(expected, FileSignatures.IsMusicXml(output.ToArray()));
    }

    [Fact]
    public void MusicXml_VoiceFiveOnTheSecondStaff_OpensAsVoiceOne()
    {
        var score = ScoreReader.Load(MusicXmlSongs.Piano());

        var lower = score.Tracks[0].Staves[1];
        Assert.All(lower.Bars, bar => Assert.Single(bar.Voices));
        Assert.Equal([48, 50, 52, 53, 55, 57, 59, 60], lower.Bars.SelectMany(bar => bar.Voices[0].Beats).SelectMany(beat => beat.Notes).Select(note => (int)note.RealValue));
        Assert.All(lower.Bars, bar => Assert.False(bar.IsMultiVoice));
    }

    [Fact]
    public void AGuitarProFile_KeepsItsEmptyFirstVoice()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"A\" :4 0.6 2.6 3.6 0.6 |");
        var bar = score.Tracks[0].Staves[0].Bars[0];
        var empty = new AlphaTab.Model.Voice();
        bar.AddVoice(empty);
        (bar.Voices[0], bar.Voices[1]) = (empty, bar.Voices[0]);
        (bar.Voices[0].Index, bar.Voices[1].Index) = (0, 1);
        var placeholder = new AlphaTab.Model.Beat { IsEmpty = true };
        empty.AddBeat(placeholder);
        score.Finish(ScoreReader.CreateAlphaTabSettings());

        var reopened = TestSongs.RoundTrip(score).Tracks[0].Staves[0].Bars[0];

        Assert.True(reopened.Voices[0].IsEmpty);
        Assert.False(reopened.Voices[1].IsEmpty);
    }

    private static List<bool> GradualMarks(AlphaTab.Model.Score score) =>
        score.MasterBars.SelectMany(bar => bar.TempoAutomations).Select(tempo => tempo.IsLinear).ToList();

    private static List<string> LinearTextsOfTempos(byte[] guitarPro)
    {
        using var archive = new ZipArchive(new MemoryStream(guitarPro), ZipArchiveMode.Read);
        using var entry = archive.GetEntry("Content/score.gpif")!.Open();
        return System.Xml.Linq.XDocument.Load(entry).Descendants("Automation")
            .Where(automation => automation.Element("Type")?.Value == "Tempo")
            .Select(automation => automation.Element("Linear")!.Value)
            .ToList();
    }

    [Fact]
    public void TempoChangesOfAnOldSong_AreJumps_AlsoInItsGuitarProSave()
    {
        var score = ScoreReader.Load(OldGuitarPro5File.WithTempoChanges(90, 140, 100));

        var linearTexts = LinearTextsOfTempos(GuitarProWriter.ToBytes(score));

        Assert.All(GradualMarks(score), Assert.False);
        Assert.All(score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.SelectMany(beat => beat.Automations).Where(automation => automation.Type == AlphaTab.Model.AutomationType.Tempo), automation => Assert.False(automation.IsLinear));
        Assert.True(linearTexts.Count >= 3);
        Assert.All(linearTexts, text => Assert.Equal("false", text));
    }

    [Fact]
    public void AGradualTempoMarkOfAGuitarPro7Song_StaysGradual()
    {
        var score = TestSongs.FromBarFrets(3, 5);
        score.MasterBars[1].TempoAutomations.Add(new AlphaTab.Model.Automation { Type = AlphaTab.Model.AutomationType.Tempo, Value = 90, IsLinear = true });

        var reopened = TestSongs.RoundTrip(score);

        Assert.True(Assert.Single(reopened.MasterBars[1].TempoAutomations).IsLinear);
    }

    [Fact]
    public void StandardKit_IsFoundInAlphaTab() => Assert.True(DrumKitFixer.StandardKitSize > 0);

    private static (byte Drum, bool IsTied)[] Hit(params byte[] drums) => [.. drums.Select(drum => (drum, false))];

    // Guitar Pro 3 to 5 write a held drum hit with the drum number 0.
    private static (byte Drum, bool IsTied)[] Held(params byte[] drums) => [.. drums.Select(drum => (drum, true))];

    /// <summary>A crash (49) held over the bar line, a kick (36) and a crash both held, and a held hit with a number of its own (a snare, 38).</summary>
    private static byte[] OldSongWithHeldDrums() => OldGuitarPro5File.WithDrumBars(
        [Hit(36), Hit(36), Hit(36), Hit(49)],
        [Held(0), Hit(36), Hit(36, 49), Held(0, 0)],
        [Hit(49), Held(38), Hit(36), Hit(36)]);

    /// <summary>One entry for each beat: its drums, a held one with "~".</summary>
    private static List<string> DrumHits(AlphaTab.Model.Score score) =>
        [.. score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).Select(beat =>
            string.Join("+", beat.Notes.Select(note => Core.Tracks.DrumSounds.SoundingPitch(note) + (note.IsTieDestination ? "~" : "")).Order()))];

    private static readonly string[] HeldDrumHits = ["36", "36", "36", "49", "49~", "36", "36+49", "36~+49~", "49", "38~", "36", "36"];

    // As for any tie between two drums, a change of the bar or a run takes the tie mark off the snare that is held from a crash.
    private static readonly string[] HeldDrumHitsAfterAChange = ["36", "36", "36", "49", "49~", "36", "36+49", "36~+49~", "49", "38", "36", "36"];

    // The hits that are struck: a held one makes no MIDI note of its own.
    private static readonly int[] StruckDrums = [36, 36, 36, 49, 36, 36, 49, 49, 38, 36, 36];

    [Fact]
    public void AnOldSong_AHeldDrumHit_StaysOnTheDrumItComesFrom_AlsoAfterAnEditAndASave()
    {
        var score = ScoreReader.Load(OldSongWithHeldDrums());

        Assert.Equal(HeldDrumHits, DrumHits(score));
        Assert.DoesNotContain(score.Tracks[0].PercussionArticulations, drum => (int)drum.Id == 0);
        Assert.Equal(HeldDrumHits, DrumHits(TestSongs.RoundTrip(score)));
        var edit = new Editing.TestEditCommand(0, 1, 1, beat => beat.Dynamics = AlphaTab.Model.DynamicValue.PP, "softer");
        Assert.True(edit.Apply(score).Success);
        Assert.Equal(HeldDrumHitsAfterAChange, DrumHits(score));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AHeldHitOfADrumChord_GoesOnFromItsOwnDrum_SoAnUndoneChangeLeavesTheSameFile(bool isSavedAsGuitarPro7)
    {
        var old = ScoreReader.Load(OldGuitarPro5File.WithDrumBars([Hit(36, 49), Held(49), Hit(36, 49), Held(36)], [Hit(36, 49), Held(36, 49), Hit(36), Hit(36)]));
        var score = isSavedAsGuitarPro7 ? TestSongs.RoundTrip(old) : old;

        var notes = score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).SelectMany(beat => beat.Notes).ToList();
        var held = notes.Where(note => note.IsTieDestination).ToList();
        Assert.Equal([49, 36, 36, 49], held.Select(Core.Tracks.DrumSounds.SoundingPitch));
        Assert.Equal([49, 36, 36, 49], held.Select(note => Core.Tracks.DrumSounds.SoundingPitch(note.TieOrigin!)));
        Assert.Equal(held, notes.Where(note => note.TieDestination is not null).Select(note => note.TieDestination));

        var before = Editing.EditTestHelper.SavedContent(score);
        var edit = new Editing.TestEditCommand(0, 0, 1, beat => beat.Dynamics = AlphaTab.Model.DynamicValue.PP, "softer");
        Assert.True(edit.Apply(score).Success);
        edit.Undo(score);
        Assert.Equal(before, Editing.EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void AHeldDrumHit_GoesOnFromTheBeatBefore_NotFromAChordFurtherBack()
    {
        // The held hit is the second (or first) drum of its chord, and the beat before has one drum only.
        var score = ScoreReader.Load(OldGuitarPro5File.WithDrumBars(
            [Hit(36, 49), Hit(49), [.. Hit(36), .. Held(49)], Hit(38)], [Hit(36, 49), Hit(36), [.. Held(36), .. Hit(49)], Hit(38)]));

        var held = score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).SelectMany(beat => beat.Notes).Where(note => note.IsTieDestination).ToList();

        Assert.Equal([49, 36], held.Select(Core.Tracks.DrumSounds.SoundingPitch));
        Assert.All(held, note =>
        {
            Assert.Same(note.Beat.PreviousBeat, note.TieOrigin!.Beat);
            Assert.Equal(note.PercussionArticulation, note.TieOrigin.PercussionArticulation);
            Assert.Same(note, note.TieOrigin.TieDestination);
        });

        var before = Editing.EditTestHelper.SavedContent(score);
        var edit = new Editing.TestEditCommand(0, 0, 0, beat => beat.Dynamics = AlphaTab.Model.DynamicValue.PP, "softer");
        Assert.True(edit.Apply(score).Success);
        edit.Undo(score);
        Assert.Equal(before, Editing.EditTestHelper.SavedContent(score));
    }

    [Fact]
    public async Task ARun_OfAnOldSongWithHeldDrumHits_KeepsTheTies_AndWritesNoMidiNoteZero()
    {
        using var folder = new TempFolder("helddrums");
        var settings = BuiltInPresets.Create("Whole songs, one file per track");
        settings.Input.InputFolder = Path.Combine(folder.Path, "in");
        settings.Output.OutputFolder = Path.Combine(folder.Path, "out");
        Directory.CreateDirectory(settings.Input.InputFolder);
        File.WriteAllBytes(Path.Combine(settings.Input.InputFolder, "held.gp5"), OldSongWithHeldDrums());

        var result = await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);

        var outputs = result.Files.Single().Parts.Single().Outputs;
        Assert.Equal(HeldDrumHitsAfterAChange, DrumHits(ScoreReader.LoadFile(outputs.Single(path => path.EndsWith(".gp", StringComparison.Ordinal)))));
        var keys = MidiFile.Read(outputs.Single(path => path.EndsWith(".mid", StringComparison.Ordinal))).GetNotes()
            .OrderBy(note => note.Time).ThenBy(note => (int)note.NoteNumber).Select(note => (int)note.NoteNumber);
        Assert.Equal(StruckDrums, keys);
    }

    [Fact]
    public void DrumsWithoutAList_KeepTheirSoundsWhenSavedAsGuitarPro7()
    {
        // alphaTex, like Guitar Pro 3-6, gives drum notes no drum list; 36 = kick, 38 = snare, 42 = closed hi-hat, 49 = crash.
        var score = TrackSongs.Build("\\track \"Drums\" \\instrument percussion :4 36 38 42 49 |");
        var sounds = TrackSongs.SortedPitches(score.Tracks[0]);

        var reopened = TestSongs.RoundTrip(score);

        Assert.Equal([36, 38, 42, 49], sounds);
        Assert.Equal(sounds, TrackSongs.SortedPitches(reopened.Tracks[0]));
    }

    [Fact]
    public void EveryGeneralMidiDrumSound_SurvivesSaving()
    {
        // The General MIDI drum sounds 35-81, four quarter notes per bar.
        var bars = Enumerable.Range(35, 47).Chunk(4)
            .Select(chunk => string.Join(" ", chunk.Select(sound => sound.ToString(System.Globalization.CultureInfo.InvariantCulture)).Concat(Enumerable.Repeat("r", 4 - chunk.Length))));
        var score = TrackSongs.Build("\\track \"Drums\" \\instrument percussion :4 " + string.Join(" | ", bars) + " |");
        var before = TrackSongs.Notes(score.Tracks[0]).Select(Core.Tracks.DrumSounds.SoundingPitch).ToList();

        var after = TrackSongs.Notes(TestSongs.RoundTrip(score).Tracks[0]).Select(Core.Tracks.DrumSounds.SoundingPitch).ToList();

        Assert.Equal(before, after);
    }

    [Fact]
    public void LongBendCurves_AreKeptWhenSavedAsGuitarPro7()
    {
        // Older files allow more than 4 bend points; Guitar Pro 7 files hold 4, and alphaTab used to leave such bends out.
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 7.3{b (0 4 4 4 0)} r r r |");
        var bend = TrackSongs.Notes(score.Tracks[0]).Single().BendPoints!;

        var reopened = TrackSongs.Notes(TestSongs.RoundTrip(score).Tracks[0]).Single();

        Assert.True(bend.Count <= 4);
        Assert.True(reopened.HasBend);
        Assert.Equal(4, reopened.BendPoints!.Max(point => point.Value));
        Assert.Equal(0, reopened.BendPoints!.Last().Value);
    }

    [Fact]
    public void WrittenGuitarProFile_HasTheRightChecksumInEveryEntry()
    {
        // 7-Zip and unzip check the stored CRC-32 of each entry; alphaTab's own zip writer stores wrong ones.
        var score = TestSongs.FromBarFrets(3, 5);

        byte[] bytes = GuitarProWriter.ToBytes(score);

        using var archive = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        Assert.NotEmpty(archive.Entries);
        foreach (var entry in archive.Entries)
        {
            using var content = new MemoryStream();
            using (var stream = entry.Open())
            {
                stream.CopyTo(content);
            }

            Assert.True(Crc32Of(content.ToArray()) == entry.Crc32, $"Wrong checksum for {entry.FullName}");
        }
    }

    [Fact]
    public void WrittenGuitarProFile_ReadsBackWithTheSameNotes()
    {
        var score = TestSongs.FromBarFrets(3, 5);

        var reopened = ScoreReader.Load(GuitarProWriter.ToBytes(score));

        Assert.Equal(TrackSongs.SortedPitches(score.Tracks[0]), TrackSongs.SortedPitches(reopened.Tracks[0]));
    }

    [Theory]
    [InlineData(25, 1)]
    [InlineData(0, 0)]
    public void AHighFret_IsWarnedAboutOnlyForATrackPlayedOnStrings(int program, int warnings)
    {
        var score = TestSongs.FromAlphaTex($"\\title \"T\" . \\track \"Part\" \\instrument {program} \\tuning E4 B3 G3 D3 A2 E2 :4 30.1 r r r |");

        Assert.Equal(warnings, OutputValidator.NoteRangeWarnings(score).Count);
    }

    [Fact]
    public void FretAboveTheHighestFret_GetsAWarning_AndNormalSongsGetNone()
    {
        var impossible = TestSongs.FromAlphaTex("\\title \"T\" . :4 99.6 3.6 r r |");
        var normal = TestSongs.FromBarFrets(3);
        var impossibleWarnings = new List<string>();
        var normalWarnings = new List<string>();

        SongProcessor.ReadScore(TestSongs.ToGuitarProBytes(impossible), impossibleWarnings, out _);
        SongProcessor.ReadScore(TestSongs.ToGuitarProBytes(normal), normalWarnings, out _);

        // Fret 99 on the low string is also a pitch far above 127, so both warnings are right.
        var fretWarning = Assert.Single(impossibleWarnings, text => text.Contains("above fret 24", StringComparison.Ordinal));
        Assert.Contains("fret 99", fretWarning, StringComparison.Ordinal);
        Assert.Contains("Check that your instrument has these frets.", fretWarning, StringComparison.Ordinal);
        Assert.DoesNotContain("Guitar Pro", fretWarning, StringComparison.Ordinal);
        Assert.Single(impossibleWarnings, text => text.Contains("pitch range 0-127", StringComparison.Ordinal));
        Assert.Empty(normalWarnings);
    }

    // Guitar and a drum track that only the channel marks; 27, 28 and 32 are the old numbers that alphaTab changes for marked drum tracks.
    private const byte OldDotBit = 0x02;
    private const byte OldAccentBit = 0x40;

    private static List<AlphaTab.Model.AccentuationType> AccentsOf(AlphaTab.Model.Score score) =>
        [.. TrackSongs.Notes(score.Tracks[0]).Select(note => note.Accentuated)];

    private static List<int> MidiLoudness(AlphaTab.Model.Score score) =>
        [.. MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetNotes().Select(note => (int)note.Velocity)];

    private static byte[] OldDottedSong(bool isVersion4, byte noteBits) =>
        OldGuitarProFile.Make(isVersion4, new OldTrack("Guitar", 1, 2, 25, 5, 7, 8, 10) { IsDotted = true, NoteBits = noteBits });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnOldSong_ADottedNote_HasNoAccent_InTheSongTheSaveAndTheMidi(bool isVersion4)
    {
        var score = ScoreReader.Load(OldDottedSong(isVersion4, OldDotBit));
        var withoutTheBit = ScoreReader.Load(OldDottedSong(isVersion4, 0));

        Assert.All(AccentsOf(score), accent => Assert.Equal(AlphaTab.Model.AccentuationType.None, accent));
        Assert.All(AccentsOf(TestSongs.RoundTrip(score)), accent => Assert.Equal(AlphaTab.Model.AccentuationType.None, accent));
        Assert.Equal(MidiLoudness(withoutTheBit), MidiLoudness(score));
    }

    [Fact]
    public void AnOldSong_TheAccentBitWithoutADot_StaysANormalAccent()
    {
        var score = ScoreReader.Load(OldGuitarProFile.Make(true, new OldTrack("Guitar", 1, 2, 25, 5) { NoteBits = OldAccentBit }));

        Assert.All(AccentsOf(score), accent => Assert.Equal(AlphaTab.Model.AccentuationType.Normal, accent));
    }

    [Fact]
    public void AnOldSong_TheSameBytesBehaveAlike_WhateverTheFileIsCalled()
    {
        using var folder = new TempFolder("accents");
        byte[] bytes = OldDottedSong(true, OldDotBit);
        foreach (string name in new[] { "song.gp3", "song.gp4", "song.gp5" })
        {
            string path = Path.Combine(folder.Path, name);
            File.WriteAllBytes(path, bytes);

            Assert.All(AccentsOf(ScoreReader.LoadFile(path)), accent => Assert.Equal(AlphaTab.Model.AccentuationType.None, accent));
        }
    }

    [Fact]
    public void AVersionFiveSong_KeepsItsHeavyAccent()
    {
        var score = ScoreReader.Load(OldGuitarPro5File.WithNote(OldDotBit));

        Assert.Equal([AlphaTab.Model.AccentuationType.Heavy], AccentsOf(score));
    }

    private static readonly OldTrack OldGuitar = new("Guitar", 1, 2, 25, 5, 7, 8, 10, 5, 7, 8, 10);
    private static readonly OldTrack UnmarkedDrums = new("Drums", 10, 10, 0, 36, 38, 42, 27, 28, 29, 30, 32);
    // 29, 30 and 31 are drums of the standard kit that play keys 59, 49 and 40.
    private static readonly int[] UnmarkedDrumSounds = [36, 38, 42, 42, 60, 59, 49, 40];

    private static List<int> SoundsInOrder(AlphaTab.Model.Track track) => TrackSongs.Notes(track).Select(Core.Tracks.DrumSounds.SoundingPitch).ToList();

    private static List<int> MidiKeysOnDrumChannel(AlphaTab.Model.Score score) =>
        [.. MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetNotes().Where(note => (int)note.Channel == 9).Select(note => (int)note.NoteNumber)];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnOldSong_TrackMarkedOnlyByChannelTen_IsADrumTrack(bool isVersion4)
    {
        var score = ScoreReader.Load(OldGuitarProFile.Make(isVersion4, OldGuitar, UnmarkedDrums));
        var drums = score.Tracks[1];
        var staff = drums.Staves[0];

        Assert.Equal(InstrumentFamily.Drums, InstrumentFamilies.Of(drums));
        Assert.True(staff.IsPercussion);
        Assert.False(staff.ShowTablature);
        Assert.True(staff.ShowStandardNotation);
        Assert.Empty(staff.Tuning);
        Assert.Equal(0, staff.DisplayTranspositionPitch);
        Assert.All(staff.Bars, bar => Assert.Equal(AlphaTab.Model.Clef.Neutral, bar.Clef));
        Assert.Equal((0, 9, 9), ((int)drums.PlaybackInfo.Program, (int)drums.PlaybackInfo.PrimaryChannel, (int)drums.PlaybackInfo.SecondaryChannel));
        Assert.True(RollDrumRows.IsDrumView(staff));
        Assert.Equal(UnmarkedDrumSounds, SoundsInOrder(drums));
        Assert.Equal(UnmarkedDrumSounds, MidiKeysOnDrumChannel(score));
        Assert.Equal(UnmarkedDrumSounds, SoundsInOrder(TestSongs.RoundTrip(score).Tracks[1]));
    }

    [Fact]
    public void AnOldSong_MarkedDrumTrack_HasTheSameDrumsAsAnUnmarkedOne()
    {
        var score = ScoreReader.Load(OldGuitarProFile.Make(true, OldGuitar, UnmarkedDrums with { IsMarked = true }));

        Assert.Equal(UnmarkedDrumSounds, SoundsInOrder(score.Tracks[1]));
    }

    [Fact]
    public void AnOldSong_WithDrumsMarkedOnlyByChannelTen_HasTheKeyOfItsOtherTracks_AndKeepsTheDrumsWhenTransposed()
    {
        var score = ScoreReader.Load(OldGuitarProFile.Make(true, OldGuitar, UnmarkedDrums));
        var withoutDrums = ScoreReader.Load(OldGuitarProFile.Make(true, OldGuitar));
        var guitar = SoundsInOrder(score.Tracks[0]);

        Assert.Equivalent(KeyFinder.Find(withoutDrums), KeyFinder.Find(score));
        Repitcher.Apply(score, new PitchPlan { Semitones = 2 });
        Assert.Equal(UnmarkedDrumSounds, SoundsInOrder(score.Tracks[1]));
        Assert.Equal(guitar.Select(pitch => pitch + 2), SoundsInOrder(score.Tracks[0]));
        Repitcher.Apply(score, new PitchPlan { Semitones = -2 });
        Assert.Equal(UnmarkedDrumSounds, SoundsInOrder(score.Tracks[1]));
        Assert.Equal(guitar, SoundsInOrder(score.Tracks[0]));
    }

    [Fact]
    public void AMidiSong_FifthTrackWithASecondChannelOfNine_StaysAPitchedTrack()
    {
        var score = PitchedTracks(5);

        var fifth = score.Tracks[4];
        Assert.False(fifth.IsPercussion);
        Assert.Equal(5, (int)fifth.PlaybackInfo.Program);
        Assert.NotEqual(InstrumentFamily.Drums, InstrumentFamilies.Of(fifth));
    }

    /// <summary>A song of guitar-string tracks, each with a sound of its own (program 1, 2, 3 ...).</summary>
    private static AlphaTab.Model.Score PitchedTracks(int count) =>
        TrackSongs.Build([.. Enumerable.Range(1, count).Select(number => $"\\track \"P{number}\" \\instrument {number} \\tuning E4 B3 G3 D3 A2 E2 :4 0.6 r r r |")]);

    private static List<(int Primary, int Secondary)> ChannelsOf(AlphaTab.Model.Score score) =>
        [.. score.Tracks.Select(track => ((int)track.PlaybackInfo.PrimaryChannel, (int)track.PlaybackInfo.SecondaryChannel))];

    /// <summary>Drums on channel 9; every other track on channels of its own from 0 to 15 without 9; each MIDI track starts with its own sound, also after saving.</summary>
    private static void AssertEveryTrackHasItsOwnSound(AlphaTab.Model.Score score)
    {
        Assert.All(score.Tracks.Where(track => track.IsPercussion), track =>
            Assert.Equal((9, 9), ((int)track.PlaybackInfo.PrimaryChannel, (int)track.PlaybackInfo.SecondaryChannel)));
        var used = score.Tracks.Where(track => !track.IsPercussion)
            .SelectMany(track => new[] { (int)track.PlaybackInfo.PrimaryChannel, (int)track.PlaybackInfo.SecondaryChannel }.Distinct()).ToList();
        Assert.All(used, channel => Assert.True(channel is >= 0 and <= 15 and not 9, $"channel {channel}"));
        Assert.Equal(used.Distinct(), used);
        AssertMidiTracksStartWithTheirSounds(score, MidiWriter.ToBytes(score));
        Assert.Equal(ChannelsOf(score), ChannelsOf(TestSongs.RoundTrip(score)));
    }

    private static void AssertMidiTracksStartWithTheirSounds(AlphaTab.Model.Score score, byte[] midi)
    {
        var chunks = MidiFile.Read(new MemoryStream(midi)).GetTrackChunks().Where(chunk => chunk.Events.OfType<ChannelEvent>().Any()).ToList();
        var expected = score.Tracks.Select(track => (track.Name, (int)track.PlaybackInfo.PrimaryChannel, (int)track.PlaybackInfo.Program));
        var written = chunks.Select(chunk =>
        {
            var sound = chunk.Events.OfType<ProgramChangeEvent>().First();
            return (chunk.Events.OfType<SequenceTrackNameEvent>().First().Text, (int)sound.Channel, (int)sound.ProgramNumber);
        });
        Assert.Equal(expected, written);
    }

    [Fact]
    public void AnOldSong_WithFiveTracksOnTheUsualChannelsAndUnmarkedDrums_GivesEveryTrackItsOwnSound()
    {
        var score = ScoreReader.Load(OldGuitarProFile.Make(true,
            new OldTrack("One", 1, 2, 25, 5), new OldTrack("Two", 3, 4, 29, 5), new OldTrack("Three", 5, 6, 33, 5),
            new OldTrack("Four", 7, 8, 48, 5), new OldTrack("Five", 9, 11, 81, 5), UnmarkedDrums));

        Assert.True(score.Tracks[5].IsPercussion);
        AssertEveryTrackHasItsOwnSound(score);
    }

    [Theory]
    [InlineData(8)]
    [InlineData(13)]
    public void AGuitarProSong_WithEmptyChannelEntries_GivesEveryTrackItsOwnSound(int tracks)
    {
        var made = PitchedTracks(tracks);
        foreach (var track in made.Tracks)
        {
            (track.PlaybackInfo.PrimaryChannel, track.PlaybackInfo.SecondaryChannel) = (0, 1);
        }

        AssertEveryTrackHasItsOwnSound(ScoreReader.Load(TestSongs.ToGuitarProBytes(made)));
    }

    /// <summary>A MIDI file as music programs write it: each track on its own channel with its own sound, and a drum track on channel 9.</summary>
    private static byte[] MidiSongBytes(int pitchedTracks)
    {
        var channels = Enumerable.Range(0, 16).Where(channel => channel != 9).Take(pitchedTracks).Append(9).ToList();
        var chunks = channels.Select((channel, index) =>
        {
            var on = (FourBitNumber)channel;
            byte key = channel == 9 ? (byte)36 : (byte)60;
            return new TrackChunk(
                new ProgramChangeEvent((SevenBitNumber)(channel == 9 ? 0 : index + 1)) { Channel = on },
                new NoteOnEvent((SevenBitNumber)key, (SevenBitNumber)100) { Channel = on },
                new NoteOffEvent((SevenBitNumber)key, (SevenBitNumber)0) { Channel = on, DeltaTime = 480 });
        });
        using var stream = new MemoryStream();
        new MidiFile(chunks) { TimeDivision = new TicksPerQuarterNoteTimeDivision(480) }.Write(stream);
        return stream.ToArray();
    }

    [Theory]
    [InlineData(5)]
    [InlineData(9)]
    [InlineData(15)]
    public void AMidiSong_GivesEveryTrackItsOwnSound(int pitchedTracks)
    {
        var score = MidiImporter.ToScore(MidiSongBytes(pitchedTracks), []);

        Assert.Equal(pitchedTracks + 1, score.Tracks.Count);
        AssertEveryTrackHasItsOwnSound(score);
    }

    [Fact]
    public void AMidiSong_ABendOnTheFifthTrack_IsNotPlayedOnTheDrumChannel()
    {
        var score = TrackSongs.Build([.. Enumerable.Range(1, 4).Select(number => $"\\track \"P{number}\" :4 r r r r |"), "\\track \"Five\" :4 7.3{b (0 4)} r r r |"]);

        var notes = MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetNotes();

        Assert.NotEmpty(notes);
        Assert.All(notes, note => Assert.Equal((int)score.Tracks[4].PlaybackInfo.SecondaryChannel, (int)note.Channel));
        Assert.DoesNotContain(notes, note => (int)note.Channel == 9);
    }

    [Fact]
    public async Task ARun_OfAMidiSongWithNineTracks_WritesMidiTracksWithTheirOwnSounds()
    {
        using var folder = new TempFolder("channels");
        var settings = BuiltInPresets.Create(BuiltInPresets.ConvertOnlyPresetName);
        settings.Input.InputFolder = Path.Combine(folder.Path, "in");
        settings.Output.OutputFolder = Path.Combine(folder.Path, "out");
        settings.Output.Format = OutputFormat.GuitarProAndMidi;
        Directory.CreateDirectory(settings.Input.InputFolder);
        File.WriteAllBytes(Path.Combine(settings.Input.InputFolder, "nine.mid"), MidiSongBytes(9));

        await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);

        byte[] written = File.ReadAllBytes(Assert.Single(Directory.GetFiles(settings.Output.OutputFolder, "*.mid", SearchOption.AllDirectories)));
        var programs = MidiFile.Read(new MemoryStream(written)).GetTrackChunks().SelectMany(chunk => chunk.Events.OfType<ProgramChangeEvent>().Take(1))
            .Where(change => (int)change.Channel != 9).Select(change => ((int)change.Channel, (int)change.ProgramNumber)).ToList();
        Assert.Equal(Enumerable.Range(1, 9), programs.Select(sound => sound.Item2));
        Assert.Equal(9, programs.Select(sound => sound.Item1).Distinct().Count());
    }

    [Fact]
    public void ASongWithGoodChannels_KeepsThem()
    {
        var made = TrackSongs.GuitarBassDrums();
        (made.Tracks[0].PlaybackInfo.PrimaryChannel, made.Tracks[0].PlaybackInfo.SecondaryChannel) = (5, 2);
        (made.Tracks[1].PlaybackInfo.PrimaryChannel, made.Tracks[1].PlaybackInfo.SecondaryChannel) = (11, 3);

        var score = ScoreReader.Load(TestSongs.ToGuitarProBytes(made));

        Assert.Equal([(5, 2), (11, 3), (9, 9)], ChannelsOf(score));
    }

    [Fact]
    public void AnOldSong_TwoGuitarsOnOneChannel_GetTheirOwnChannelsAndSettings()
    {
        var score = ScoreReader.Load(OldGuitarProFile.Make(true, new OldTrack("One", 1, 2, 25, 5), new OldTrack("Two", 1, 2, 25, 7)));
        var (first, second) = (score.Tracks[0].PlaybackInfo, score.Tracks[1].PlaybackInfo);

        AssertEveryTrackHasItsOwnSound(score);
        double volume = first.Volume;
        (second.Volume, second.Balance, second.Program) = (3, 1, 29);
        Assert.Equal((volume, 25.0), (first.Volume, first.Program));
        Assert.NotEqual(second.Balance, first.Balance);
    }

    [Theory]
    [InlineData(17, 1, false)]
    [InlineData(16, 15, false)]
    [InlineData(17, 17, true)]
    public void ASongWithMoreTracksThanChannels_SharesChannels_AndWarnsOnlyWhenDifferentSoundsShare(int tracks, int sounds, bool warns)
    {
        var made = TrackSongs.Build([.. Enumerable.Range(0, tracks).Select(number => $"\\track \"P{number}\" \\instrument {1 + (number % sounds)} \\tuning E4 B3 G3 D3 A2 E2 :4 0.6 r r r |")]);
        var warnings = new List<string>();

        var score = SongProcessor.ReadScore(TestSongs.ToGuitarProBytes(made), warnings, out _);

        Assert.All(ChannelsOf(score), channels => Assert.True(channels.Primary is >= 0 and <= 15 and not 9 && channels.Secondary is >= 0 and <= 15 and not 9));
        const string Sentence = "This song has more tracks than MIDI has sound channels, so some tracks share the sound of another one in Play, WAV and MIDI files.";
        Assert.Equal(warns ? 1 : 0, warnings.Count(warning => warning == Sentence));
    }

    private const int LowestOpenString = 40;
    private const byte MutedGraceByte = 255;

    /// <summary>One bar with one quarter note that has a grace note before it.</summary>
    private static byte[] GraceSong(int version, TestTrack track, byte fret, byte graceFret)
    {
        var note = new TestNote(1, fret) { Grace = new TestGrace(graceFret, 0) };
        return new OldSongBuilder { Version = version, Tracks = [track] }.Build([[new TestBeat { Notes = [note] }]]);
    }

    private static List<int> MidiKeys(AlphaTab.Model.Score score) =>
        [.. MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetNotes().Select(note => (int)note.NoteNumber)];

    [Theory]
    [InlineData(300)]
    [InlineData(406)]
    public void AnOldSong_AMutedGraceNote_IsADeadNote_AndItsBarCanBeEdited(int version)
    {
        var score = ScoreReader.Load(GraceSong(version, new TestTrack(), 5, MutedGraceByte));
        var beats = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        var grace = beats[0].Notes[0];

        Assert.True(grace.IsDead);
        Assert.Equal(0, (int)grace.Fret);
        Assert.All(MidiKeys(score), key => Assert.True(key >= LowestOpenString, $"key {key}"));
        var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
        var result = screen.Apply(new Editing.TestEditCommand(0, 0, 1, beat => beat.Notes[0].Fret = 7, "Fret"));
        Assert.True(result.Success, result.Message);
    }

    [Fact]
    public void AVersionFiveSong_KeepsItsGraceNote()
    {
        var score = ScoreReader.Load(GraceSong(500, new TestTrack(), 5, 3));
        var grace = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0];

        Assert.False(grace.IsDead);
        Assert.Equal(3, (int)grace.Fret);
    }

    [Theory]
    [InlineData(300, 0x01, 36)]
    [InlineData(406, 0x01, 36)]
    // Marked only by its channel: the file's guitar tuning (low E, 40) counts for its sound, as it did before.
    [InlineData(406, 0x00, 76)]
    public void AnOldSong_AMutedGraceNoteOnADrumTrack_IsTakenOut(int version, byte flags, int sound)
    {
        var score = ScoreReader.Load(GraceSong(version, new TestTrack("Drums", flags) { Channel = 10 }, 36, MutedGraceByte));
        var beats = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;

        var beat = Assert.Single(beats);
        Assert.Equal(AlphaTab.Model.GraceType.None, beat.GraceType);
        Assert.Equal([sound], SoundsInOrder(score.Tracks[0]));
        Assert.Equal([sound], MidiKeys(score));
    }

    /// <summary>One quarter note on the A string (open note 45) with this harmonic.</summary>
    private static byte[] HarmonicSong(int version, byte fret, params byte[] harmonic)
    {
        var note = new TestNote(2, fret) { Harmonic = harmonic };
        return new OldSongBuilder { Version = version }.Build([[new TestBeat { Notes = [note] }]]);
    }

    private static AlphaTab.Model.Note FirstNote(AlphaTab.Model.Score score) => score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0];

    [Theory]
    [InlineData(500, 4, 16, 12)]
    [InlineData(510, 5, 17, 12)]
    [InlineData(500, 6, 18, 12)]
    [InlineData(500, 5, 12, 12)]
    [InlineData(500, 5, 10, 5)]
    [InlineData(500, 7, 17, 9.6)]
    [InlineData(500, 6, 7, 12)]
    public void AHarmonic_TappedInAVersionFiveSong_IsReadAsTheTappedFret_AlsoAfterASave(int version, byte heldFret, byte tappedFret, double value)
    {
        const byte Tapped = 3;
        var score = ScoreReader.Load(HarmonicSong(version, heldFret, Tapped, tappedFret));

        Assert.Equal(value, FirstNote(score).HarmonicValue, 3);
        Assert.Equal(value, FirstNote(TestSongs.RoundTrip(score)).HarmonicValue, 3);
        if (value == 12)
        {
            Assert.Equal(45 + heldFret + 12, (int)FirstNote(score).RealValue);
        }
    }

    [Fact]
    public void AHarmonic_TappedInAVersionFourSong_StaysAsItWasRead()
    {
        byte[] bytes = HarmonicSong(406, 4, 3);
        var asRead = AlphaTab.Importer.ScoreLoader.LoadScoreFromBytes(new AlphaTab.Core.EcmaScript.Uint8Array(bytes), ScoreReader.CreateAlphaTabSettings());

        var note = FirstNote(ScoreReader.Load(bytes));

        Assert.Equal(AlphaTab.Model.HarmonicType.Tap, note.HarmonicType);
        Assert.Equal(FirstNote(asRead).HarmonicValue, note.HarmonicValue, 3);
    }

    [Fact]
    public void AHarmonic_TappedInAGuitarProSevenSong_KeepsItsValue()
    {
        var score = ScoreReader.Load(HarmonicSong(400, 4, 3));
        FirstNote(score).HarmonicType = AlphaTab.Model.HarmonicType.Tap;
        FirstNote(score).HarmonicValue = 16;

        Assert.Equal(16, FirstNote(TestSongs.RoundTrip(score)).HarmonicValue, 3);
    }

    [Theory]
    [InlineData(5)]
    [InlineData(7)]
    [InlineData(9)]
    public void AHarmonic_ArtificialInAVersionThreeSong_IsAnOctaveUp_AlsoAfterASave(byte fret)
    {
        // Version 3 marks it in the beat effects.
        const byte ArtificialBit = 0x08;
        var beat = new TestBeat { VibratoBits = ArtificialBit, Notes = [new TestNote(2, fret)] };
        var score = ScoreReader.Load(new OldSongBuilder { Version = 300 }.Build([[beat]]));

        var note = FirstNote(score);
        Assert.Equal(AlphaTab.Model.HarmonicType.Artificial, note.HarmonicType);
        Assert.Equal(12, note.HarmonicValue, 3);
        Assert.Equal(12, (int)(note.RealValue - note.RealValueWithoutHarmonic));
        Assert.Equal(12, FirstNote(TestSongs.RoundTrip(score)).HarmonicValue, 3);
    }

    [Fact]
    public void AHarmonic_NaturalInAVersionThreeSong_KeepsItsFret()
    {
        const byte NaturalBit = 0x04;
        var beat = new TestBeat { VibratoBits = NaturalBit, Notes = [new TestNote(2, 5)] };

        var score = ScoreReader.Load(new OldSongBuilder { Version = 300 }.Build([[beat]]));

        Assert.Equal(AlphaTab.Model.HarmonicType.Natural, FirstNote(score).HarmonicType);
        Assert.Equal(5, FirstNote(score).HarmonicValue, 3);
    }

    [Theory]
    // Held on the D string (line 3): F with A, D with A, G with D, and the same note with each octave mark.
    [InlineData(3, 9, 2, 28)]
    [InlineData(0, 9, 2, 31)]
    [InlineData(5, 2, 2, 31)]
    [InlineData(3, 5, 1, 12)]
    [InlineData(3, 5, 2, 24)]
    public void AHarmonic_ArtificialInAVersionFiveSong_SoundsAsTheFileNamesIt(byte fret, byte soundingNote, byte octaveMark, int above)
    {
        var note = new TestNote(3, fret) { Harmonic = [2, soundingNote, 0, octaveMark] };
        var score = ScoreReader.Load(new OldSongBuilder { Version = 510 }.Build([[new TestBeat { Notes = [note] }]]));

        var read = FirstNote(score);
        Assert.Equal(above, (int)(read.RealValue - read.RealValueWithoutHarmonic));
    }

    /// <summary>The standard CRC-32 (the one zip files store), written out so the test does not depend on a library.</summary>
    private static uint Crc32Of(byte[] data)
    {
        const uint Polynomial = 0xEDB88320;
        uint crc = 0xFFFFFFFF;
        foreach (byte value in data)
        {
            crc ^= value;
            for (int bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ Polynomial : crc >> 1;
            }
        }

        return ~crc;
    }

    [Fact]
    public void TempoMarks_OfOneBarAreInTheOrderOfTime()
    {
        // The order in which the tracks of an old song add their marks: the middle of the bar, its start, a third.
        var made = TestSongs.FromBarFrets(3, 5, 3);
        foreach (var (place, tempo) in new[] { (0.5f, 90.0), (0f, 120.0), (0.33f, 100.0) })
        {
            made.MasterBars[1].TempoAutomations.Add(new AlphaTab.Model.Automation
            {
                Type = AlphaTab.Model.AutomationType.Tempo,
                Value = tempo,
                RatioPosition = place,
            });
        }

        var score = TestSongs.RoundTrip(made);

        Assert.Equal([120.0, 100.0, 90.0], score.MasterBars[1].TempoAutomations.Select(mark => mark.Value));
        Assert.Equal(90, Core.Editing.PianoRoll.RollPlayLine.TempoAt(score, 1));
        Assert.Equal(90, Core.Music.BarInfoReader.TempoAtEnd(score.MasterBars[1]));
    }

    private const string HighETuning = "\\tuning E4 B3 G3 D3 A2 E2";

    private static List<AlphaTab.Model.Note> NotesOf(AlphaTab.Model.Score score) =>
        score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes).ToList();

    /// <summary>The song opened as a text song, and again after saving it as a Guitar Pro file.</summary>
    private static List<AlphaTab.Model.Score> OpenedAndReopened(string alphaTex)
    {
        var opened = TestSongs.FromAlphaTex(alphaTex);
        return [opened, TestSongs.RoundTrip(opened)];
    }

    [Theory]
    [InlineData("12.1 12.1{nh}", 74, 74)]
    [InlineData("12.1 1.1", 74, 63)]
    [InlineData("1.1 12.1", 63, 74)]
    public void TransposedGuitarTrack_KeepsItsSoundingPitches(string frets, int first, int second)
    {
        string[] notes = frets.Split(' ');
        var scores = OpenedAndReopened($"\\track \"Guitar\" \\transpose -2 {HighETuning} :2 {notes[0]} {notes[1]} |");

        foreach (var score in scores)
        {
            Assert.Equal(0, score.Tracks[0].Staves[0].TranspositionPitch);
            Assert.Equal([first, second], NotesOf(score).Select(note => (int)note.RealValue));
        }
    }

    [Theory]
    [InlineData("5.1{tr 7} 5.1")]
    [InlineData("5.1{tr 7} 12.1{nh}")]
    [InlineData("5.1{tr 7} 1.1")]
    public void TransposedGuitarTrill_SoundsAsBefore(string frets)
    {
        string[] notes = frets.Split(' ');
        var scores = OpenedAndReopened($"\\track \"Guitar\" \\transpose -2 {HighETuning} :2 {notes[0]} {notes[1]} |");

        foreach (var score in scores)
        {
            var trilled = NotesOf(score)[0];
            Assert.Equal(67, (int)trilled.RealValue);
            Assert.Equal(69, (int)trilled.TrillValue);
        }
    }

    [Fact]
    public void TransposedPianoTrack_KeepsItsNotesAndTrill()
    {
        var scores = OpenedAndReopened("\\track \"Piano\" \\instrument 0 \\staff {score} \\tuning piano \\transpose -2 :2 C4{tr 62} E4 |");

        foreach (var score in scores)
        {
            Assert.Equal([58, 62], NotesOf(score).Select(note => (int)note.RealValue));
            Assert.Equal(60, (int)NotesOf(score)[0].TrillValue);
        }
    }

    [Fact]
    public void TransposedTrack_PartSavesTheSamePitchesAsGuitarProAndMidi()
    {
        var score = TestSongs.FromAlphaTex($"\\track \"Guitar\" \\transpose -2 {HighETuning} :2 12.1 5.1 |");

        var reopened = TestSongs.RoundTrip(score);
        var midi = MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score)));
        var midiKeys = midi.GetNotes().OrderBy(note => note.Time).Select(note => (int)note.NoteNumber);

        Assert.Equal(NotesOf(reopened).Select(note => (int)note.RealValue), midiKeys);
    }

    [Fact]
    public void SaveCheck_NoticesAChangedPitch()
    {
        var score = TestSongs.FromAlphaTex($"\\track \"Guitar\" {HighETuning} :2 12.1 5.1 |");
        byte[] bytes = TestSongs.ToGuitarProBytes(score);
        long pitchSum = NotesOf(score).Sum(note => (long)note.RealValueWithoutHarmonic);
        var expected = new GuitarProWizard.Core.Validation.ExpectedContent(1, 1, 2) { PitchSum = pitchSum + 2 };

        Assert.Contains("pitches", GuitarProWizard.Core.Validation.OutputValidator.CheckGuitarPro(bytes, expected));
        Assert.Equal("", GuitarProWizard.Core.Validation.OutputValidator.CheckGuitarPro(bytes, expected with { PitchSum = pitchSum }));
    }

    private const string Quarter = "<note><pitch><step>C</step><octave>4</octave></pitch><duration>3</duration><voice>1</voice><type>quarter</type></note>";
    private const string TripletEighth = "<note><pitch><step>D</step><octave>4</octave></pitch><duration>1</duration><voice>1</voice><type>eighth</type>" +
        "<time-modification><actual-notes>3</actual-notes><normal-notes>2</normal-notes></time-modification></note>";

    /// <summary>A pickup, a full bar, the short bar in the middle and a full bar, in 4/4.</summary>
    private static byte[] WithShortBarInTheMiddle(string shortBar)
    {
        const string attributes = "<attributes><divisions>3</divisions><time><beats>4</beats><beat-type>4</beat-type></time></attributes>";
        string full = string.Concat(Enumerable.Repeat(Quarter, 4));
        return System.Text.Encoding.UTF8.GetBytes(
            "<?xml version=\"1.0\" encoding=\"utf-8\"?><score-partwise version=\"4.0\">" +
            "<part-list><score-part id=\"P1\"><part-name>Piano</part-name></score-part></part-list><part id=\"P1\">" +
            $"<measure number=\"0\" implicit=\"yes\">{attributes}{Quarter}</measure><measure number=\"1\">{full}</measure>" +
            $"<measure number=\"2\" implicit=\"yes\">{shortBar}</measure><measure number=\"3\">{full}</measure></part></score-partwise>");
    }

    private static List<int> BarStarts(Score score) => [.. score.MasterBars.Select(bar => (int)bar.Start)];

    [Fact]
    public void MusicXml_AShortBarInTheMiddle_KeepsItsLengthInTheSavedFileAndInARun()
    {
        var warnings = new List<string>();

        var score = SongProcessor.ReadScore(WithShortBarInTheMiddle(Quarter), warnings, out _);
        var saved = ScoreReader.Load(TestSongs.ToGuitarProBytes(score));

        List<int> expected = [0, 960, 4800, 5760];
        Assert.Equal(expected, BarStarts(score));
        Assert.Equal(expected, BarStarts(saved));
        Assert.True(score.MasterBars[0].IsAnacrusis);
        Assert.False(score.MasterBars[2].IsAnacrusis);
        Assert.Equal(4, (int)score.MasterBars[3].TimeSignatureNumerator);
        Assert.Empty(warnings);
    }

    [Fact]
    public void MusicXml_AShortBarNoTimeSignatureCanShow_BecomesAFullBar_AndSaysSo()
    {
        var warnings = new List<string>();

        var score = SongProcessor.ReadScore(WithShortBarInTheMiddle(TripletEighth), warnings, out _);

        Assert.False(score.MasterBars[2].IsAnacrusis);
        Assert.Equal([0, 960, 4800, 8640], BarStarts(score));
        Assert.Contains(warnings, warning => warning.StartsWith("Bar 3 is shorter than its time signature", StringComparison.Ordinal));
    }

    // What a .gp3 to .gp5 file stores as the fret of an x that was typed without one.
    private const byte NoFret = 255;
    private const byte TiedKind = 2;
    private const byte MutedKind = 3;

    private static List<AlphaTab.Model.Beat> FirstBarBeats(AlphaTab.Model.Score score) => [.. score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats];

    private static List<(int String, int Fret)> StringsAndFrets(AlphaTab.Model.Beat beat) =>
        [.. beat.Notes.Select(note => ((int)note.String, (int)note.Fret)).Order()];

    private static TestBeat QuarterBeat(params TestNote[] notes) => new() { Notes = notes };

    private static BeatPosition FirstBarBeat(int beat) => new(0, 0, 0, 0, beat);

    private static void AssertApplies(AlphaTab.Model.Score score, IEditCommand command)
    {
        var result = command.Apply(score);
        Assert.True(result.Success, result.Message);
    }

    [Theory]
    [InlineData(406)]
    [InlineData(500)]
    public void AnOldSong_MutedNotesWithoutAFret_GetFretZero_AlsoTheTiedOne_AndTheBarCanBeEdited(int version)
    {
        var muted = new TestNote(3, NoFret) { Kind = MutedKind };
        byte[] bytes = new OldSongBuilder { Version = version }.Build([[
            QuarterBeat(muted, new TestNote(4, 9)),
            QuarterBeat(new TestNote(3, 0) { Kind = TiedKind }),
            QuarterBeat(muted),
            QuarterBeat(new TestNote(2, 5)),
        ]]);

        var score = ScoreReader.Load(bytes);

        var onTheMutedString = FirstBarBeats(score).SelectMany(beat => beat.Notes).Where(note => note.String == 3).ToList();
        Assert.Equal([0, 0, 0], onTheMutedString.Select(note => (int)note.Fret));
        Assert.True(onTheMutedString[1].IsTieDestination);
        AssertApplies(score, new SetFretCommand(FirstBarBeat(3), 2, 7));
        AssertApplies(score, new PalmMuteCommand([new SelectedItem(FirstBarBeat(3), null)]));
        AssertApplies(score, new SetTuningCommand(0, [38, 45, 50, 55, 59, 64], 0, TuningKeep.Frets));
    }

    [Theory]
    [InlineData(300)]
    [InlineData(406)]
    [InlineData(500)]
    [InlineData(510)]
    public void AnOldSong_TheNoteNobodyWroteBesideAGraceNote_IsTakenOut(int version)
    {
        var onlyGrace = new TestNote(1, 0) { HasNoKindAndFret = true, Grace = new TestGrace(3, 0) };
        byte[] bytes = new OldSongBuilder { Version = version }.Build([[
            QuarterBeat(onlyGrace, new TestNote(2, 5), new TestNote(3, 7)),
            QuarterBeat(onlyGrace),
            QuarterBeat(new TestNote(2, 5)),
            QuarterBeat(new TestNote(3, 0) { Kind = TiedKind }),
        ]]);

        var score = ScoreReader.Load(bytes);

        var beats = FirstBarBeats(score);
        Assert.Equal([(1, 3)], StringsAndFrets(beats[0]));
        Assert.Equal([(2, 5), (3, 7)], StringsAndFrets(beats[1]));
        Assert.Equal([0, 1], beats[1].Notes.Select(note => (int)note.Index).Order());
        // The second beat had nothing but the note that goes. It lies between the held note and its start, so it shows that note held.
        Assert.NotEqual(AlphaTab.Model.GraceType.None, beats[2].GraceType);
        Assert.Equal([(3, 7)], StringsAndFrets(beats[3]));
        Assert.True(beats[3].Notes[0].IsTieDestination);
        Assert.Equal(AlphaTab.Model.GraceType.None, beats[3].GraceType);
        Assert.Equal([(2, 5), (3, 7)], StringsAndFrets(beats[4]));
        Assert.Empty(BarRules.FindLengthProblems(score));
        Assert.True(beats[5].Notes[0].IsTieDestination);
        Assert.Equal([(3, 7)], StringsAndFrets(beats[5]));
        Assert.All(MidiKeys(score), key => Assert.True(key >= LowestOpenString, $"key {key}"));
        AssertApplies(score, new SetFretCommand(FirstBarBeat(4), 2, 7));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void AnOldSong_TheGraceNoteThatLedToAFalseNote_LeadsNowhere(byte transition)
    {
        var onlyGrace = new TestNote(1, 0) { HasNoKindAndFret = true, Grace = new TestGrace(3, transition) };
        byte[] bytes = new OldSongBuilder().Build([[QuarterBeat(onlyGrace, new TestNote(2, 5))]]);

        var score = ScoreReader.Load(bytes);
        var saved = TestSongs.RoundTrip(score);

        foreach (var opened in new[] { score, saved })
        {
            var grace = Assert.Single(FirstBarBeats(opened)[0].Notes);
            Assert.Equal(AlphaTab.Model.SlideOutType.None, grace.SlideOutType);
            Assert.Null(grace.SlideTarget);
            Assert.False(grace.IsHammerPullOrigin);
            Assert.Equal([(2, 5)], StringsAndFrets(FirstBarBeats(opened)[1]));
        }
    }

    [Fact]
    public void AnOldSong_AWhammyBarOnABeatWithAFalseNote_PlaysOnTheNotesThatStay()
    {
        // The false note stands on the highest string, so the file has it first: it would carry the whammy bar.
        var onlyGrace = new TestNote(6, 0) { HasNoKindAndFret = true, Grace = new TestGrace(3, 0) };
        var beat = new TestBeat { Dive = 100, Notes = [onlyGrace, new TestNote(2, 5), new TestNote(3, 7)] };

        var score = ScoreReader.Load(new OldSongBuilder { Version = 300 }.Build([[beat]]));

        var chord = FirstBarBeats(score)[1];
        Assert.True(chord.HasWhammyBar);
        Assert.Equal([0, 1], chord.Notes.Select(note => (int)note.Index).Order());
        var bends = MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetTimedEvents().Select(timed => timed.Event).OfType<PitchBendEvent>();
        Assert.Contains(bends, bend => bend.PitchValue < 8192);
    }

    [Fact]
    public void AnOldSong_TakingOutAFalseNote_LeavesTheSecondVoice()
    {
        var onlyGrace = new TestNote(1, 0) { HasNoKindAndFret = true, Grace = new TestGrace(3, 0) };
        var builder = new OldSongBuilder { SecondVoice = [QuarterBeat(new TestNote(4, 2))] };

        var score = ScoreReader.Load(builder.Build([[QuarterBeat(onlyGrace, new TestNote(2, 5))]]));

        Assert.Equal([(2, 5)], StringsAndFrets(FirstBarBeats(score)[1]));
        Assert.Equal([(4, 2)], StringsAndFrets(score.Tracks[0].Staves[0].Bars[0].Voices[1].Beats[0]));
    }

    [Theory]
    [InlineData(300)]
    [InlineData(406)]
    public void AnOldSong_AGraceXBeforeAStringWithoutAMainNote_OpensWithTheXAlone(int version)
    {
        var onlyGrace = new TestNote(1, 0) { HasNoKindAndFret = true, Grace = new TestGrace(NoFret, 0) };
        byte[] bytes = new OldSongBuilder { Version = version }.Build([[QuarterBeat(onlyGrace), QuarterBeat(new TestNote(2, 5))]]);

        var score = ScoreReader.Load(bytes);

        var muted = Assert.Single(FirstBarBeats(score)[0].Notes);
        Assert.True(muted.IsDead);
        Assert.Equal(0, (int)muted.Fret);
        Assert.Equal(2, FirstBarBeats(score).Sum(beat => beat.Notes.Count));
        AssertApplies(score, new SetFretCommand(FirstBarBeat(2), 2, 7));
    }

    [Fact]
    public void AnOldSong_WithoutNotesBelowFretZero_KeepsItsNotesAsRead()
    {
        byte[] bytes = new OldSongBuilder().Build([[
            QuarterBeat(new TestNote(3, 3) { Kind = MutedKind }, new TestNote(4, 9)),
            QuarterBeat(new TestNote(4, 0) { Kind = TiedKind }),
            QuarterBeat(new TestNote(2, 5) { Grace = new TestGrace(3, 1) }),
        ]]);
        var asRead = AlphaTab.Importer.ScoreLoader.LoadScoreFromBytes(new AlphaTab.Core.EcmaScript.Uint8Array(bytes), ScoreReader.CreateAlphaTabSettings());

        var score = ScoreReader.Load(bytes);

        static List<string> Facts(AlphaTab.Model.Score song) =>
            [.. FirstBarBeats(song).SelectMany(beat => beat.Notes)
                .Select(note => $"{note.String} {note.Fret} {note.Index} {note.IsDead} {note.IsTieDestination} {note.SlideOutType}")];
        Assert.Equal(Facts(asRead), Facts(score));
    }

    [Fact]
    public void ADeadNoteWithoutAString_IsLeftAsItWasRead()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 0.6 2.6 3.6 0.6 |");
        var note = FirstNote(score);
        note.IsDead = true;
        note.String = -1;
        note.Fret = -1;

        OldMutedGraceFixer.FixFretsBelowZero(score, isOldFile: false);

        Assert.Equal(-1, (int)note.Fret);
    }

    [Theory]
    [InlineData(-5)]
    [InlineData(-15)]
    public void AGpSong_ARealNoteBelowFretZero_Stays_AndItsBarCanBeEdited(int fret)
    {
        var made = TestSongs.FromAlphaTex("\\title \"T\" . :4 0.6 2.6 3.6 0.6 |");
        FirstNote(made).Fret = fret;

        var score = ScoreReader.Load(TestSongs.ToGuitarProBytes(made));

        Assert.Equal(fret, (int)FirstNote(score).Fret);
        Assert.Equal(LowestOpenString + fret, (int)FirstNote(score).RealValue);
        AssertApplies(score, new SetFretCommand(FirstBarBeat(1), 1, 4));
        Assert.Equal(fret, (int)FirstNote(score).Fret);
        // A fret below 0 that is typed now is still refused.
        Assert.False(new SetFretCommand(FirstBarBeat(2), 1, -1).Apply(score).Success);
    }

    // The quarter tone of a bend in an old file is 25.
    private const int OldBendStep = 25;

    private static TestBeat OldBentBeat(string curve)
    {
        Assert.True(BendGraph.TryParse(curve, out var points));
        var inFile = points.Select(point => (point.Offset, point.Value * OldBendStep)).ToArray();
        return new TestBeat { Notes = [new TestNote(1, 5) { Bend = inFile }] };
    }

    // One bar: a plain note, the bent note and two rests.
    private static AlphaTab.Model.Score OldSongWithBend(string curve) =>
        ScoreReader.Load(new OldSongBuilder().Build([[new TestBeat { Notes = [new TestNote(1, 3)] }, OldBentBeat(curve), new TestBeat(), new TestBeat()]]));

    private static AlphaTab.Model.Note NoteOfBeat(AlphaTab.Model.Score score, int beat) => score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[beat].Notes[0];

    private static string BendTextOf(AlphaTab.Model.Note note) =>
        BendGraph.TextOf(note.BendPoints!.Select(point => ((int)Math.Round(point.Offset), (int)Math.Round(point.Value))));

    [Theory]
    [InlineData("0:4 15:4 30:0 60:0", "15:4 30:0", BendType.PrebendRelease)]
    [InlineData("0:0 15:0 30:2 60:2", "15:0 30:2", BendType.Bend)]
    [InlineData("0:0 25:1 40:4 60:4", "0:0 40:4", BendType.Bend)]
    [InlineData("0:0 5:4 10:0 20:4 30:0 40:4 60:0", "0:0 5:4 40:4 60:0", BendType.BendRelease)]
    [InlineData("0:0 10:2 20:4 30:2 60:0", "0:0 20:4 20:4 60:0", BendType.BendRelease)]
    [InlineData("0:0 10:4 30:4 60:0", "0:0 10:4 30:4 60:0", BendType.BendRelease)]
    public void AnOldSongsBend_StaysAsItOpened_ThroughEditsUndoARunAndASave(string inFile, string kept, BendType type)
    {
        var score = OldSongWithBend(inFile);
        Assert.Equal((kept, type), (BendTextOf(NoteOfBeat(score, 1)), NoteOfBeat(score, 1).BendType));
        var history = new EditHistory(score);

        // A change of the other note finishes the whole bar again.
        Assert.True(history.Do(new SetFretCommand(FirstBarBeat(0), 1, 7)).Success);
        Assert.Equal(kept, BendTextOf(NoteOfBeat(score, 1)));
        Assert.True(history.Undo().Success);
        Assert.Equal(kept, BendTextOf(NoteOfBeat(score, 1)));
        Assert.True(history.Redo().Success);
        Assert.Equal(kept, BendTextOf(NoteOfBeat(score, 1)));

        var built = ScoreBuilder.Build(new BarPool(new ScoreSource(TestSongs.ToGuitarProBytes(score))), [0], [0], new KeepSettings()).Score;
        Assert.Equal(kept, BendTextOf(NoteOfBeat(built, 1)));
        Assert.Equal(kept, BendTextOf(NoteOfBeat(TestSongs.RoundTrip(score), 1)));
    }

    [Fact]
    public void AnOldSongsBendOnATiedNote_KeepsItsPlaceInTheChain()
    {
        var held = OldBentBeat("0:4 15:4 30:0 60:0");
        var tied = held with { Notes = [held.Notes[0] with { Kind = 2 }] };
        var score = ScoreReader.Load(new OldSongBuilder().Build([[OldBentBeat("0:0 15:4 60:4"), tied, new TestBeat { Notes = [new TestNote(1, 3)] }, new TestBeat()]]));

        Assert.True(NoteOfBeat(score, 1).IsContinuedBend);
        Assert.Equal(("15:4 30:0", BendType.Release), (BendTextOf(NoteOfBeat(score, 1)), NoteOfBeat(score, 1).BendType));
        // Another note: a new fret on the first note of the tie would end the tie.
        Assert.True(new SetFretCommand(FirstBarBeat(2), 1, 7).Apply(score).Success);
        Assert.Equal("15:4 30:0", BendTextOf(NoteOfBeat(score, 1)));
        Assert.Equal(("15:4 30:0", BendType.Release), (BendTextOf(NoteOfBeat(TestSongs.RoundTrip(score), 1)), NoteOfBeat(TestSongs.RoundTrip(score), 1).BendType));
    }

    [Theory]
    [InlineData("0:4 15:4 30:0 60:0", "0:4 15:4 30:0 60:0")]
    [InlineData("0:0 15:0 30:2 60:2", "0:0 15:0 30:2 60:2")]
    public void TheBendWindow_ShowsAnOldSongsBend_AndOkWithoutAChangeWritesNothing(string inFile, string shown)
    {
        var score = OldSongWithBend(inFile);
        var kept = BendTextOf(NoteOfBeat(score, 1));

        var read = BendGraph.ReadPoints(NoteOfBeat(score, 1));
        var graph = new BendGraph();
        graph.Load(read, keepsEndPlaces: true);
        var result = new GuitarBendCommand([new SelectedItem(FirstBarBeat(1), null)], GuitarBendSettings.ForCurve(graph.Points)).Apply(score);

        Assert.Equal(shown, graph.ToText());
        Assert.False(result.Success);
        Assert.Contains("already", result.Message);
        Assert.Equal(kept, BendTextOf(NoteOfBeat(score, 1)));
    }

    private static byte[] OldSongWithSigns(int version, int bars, int headKey, Dictionary<int, TestBarSigns> signs) =>
        new OldSongBuilder { Version = version, Key = headKey, Tracks = [new TestTrack("A"), new TestTrack("B")], Signs = signs }.Build(
            [.. Enumerable.Range(0, bars).Select(_ => new[] { new[] { new TestBeat() }, new[] { new TestBeat() } })]);

    private static string EndingsOf(AlphaTab.Model.Score score) => string.Join(' ', score.MasterBars.Select(bar => (int)bar.AlternateEndings));

    // The numbers of an ending are bits: 1 is "1.", 2 is "2.", 3 is "1. 2.", 4 is "3.".
    [Theory]
    [InlineData(300)]
    [InlineData(406)]
    public void AnOldSong_ThreeEndingsWithARepeatSignEach_AreNumberedOneTwoThree(int version)
    {
        var signs = new Dictionary<int, TestBarSigns>
        {
            [0] = new(IsRepeatStart: true),
            [1] = new(IsRepeatEnd: true, Ending: 1),
            [2] = new(IsRepeatEnd: true, Ending: 2),
            [3] = new(Ending: 3),
        };

        var score = ScoreReader.Load(OldSongWithSigns(version, 4, 0, signs));

        Assert.Equal("0 1 2 4", EndingsOf(score));
    }

    [Fact]
    public void AnOldSong_AnEndingForTwoPasses_KeepsBothNumbers()
    {
        var signs = new Dictionary<int, TestBarSigns> { [0] = new(IsRepeatStart: true), [1] = new(IsRepeatEnd: true, Ending: 2), [2] = new(Ending: 3) };

        var score = ScoreReader.Load(OldSongWithSigns(406, 3, 0, signs));

        Assert.Equal("0 3 4", EndingsOf(score));
    }

    [Fact]
    public void AnOldSong_TwoRepeatsInARow_NumberTheirEndingsEachForItself()
    {
        var signs = new Dictionary<int, TestBarSigns>
        {
            [0] = new(IsRepeatStart: true),
            [1] = new(IsRepeatEnd: true, Ending: 1),
            [2] = new(Ending: 2),
            [3] = new(IsRepeatStart: true),
            [4] = new(IsRepeatEnd: true, Ending: 1),
            [5] = new(Ending: 2),
        };

        var score = ScoreReader.Load(OldSongWithSigns(406, 6, 0, signs));

        Assert.Equal("0 1 2 0 1 2", EndingsOf(score));
    }

    private static List<string> KeysOfTracks(AlphaTab.Model.Score score) =>
        [.. score.Tracks.Select(track => string.Join(' ', track.Staves[0].Bars.Select(bar => (int)bar.KeySignature)))];

    [Theory]
    [InlineData(300, 2, -1, "2 2 2")]
    [InlineData(300, -1, -1, "-1 -1 -1")]
    [InlineData(300, 2, 0, "0 0 0")]
    [InlineData(300, 0, -1, "0 0 0")]
    [InlineData(406, 2, -1, "0 0 0")]
    public void AnOldSong_TheKeyOfTheHead_CountsOnlyInVersion3WithoutAKeyAtTheFirstBar(int version, int headKey, int barWithKey, string expected)
    {
        // The bar with a key of its own says C.
        var signs = new Dictionary<int, TestBarSigns>();
        if (barWithKey >= 0)
        {
            signs[barWithKey] = new(Key: 0);
        }

        var score = ScoreReader.Load(OldSongWithSigns(version, 3, headKey, signs));
        var saved = ScoreReader.Load(TestSongs.ToGuitarProBytes(score));

        Assert.Equal([expected, expected], KeysOfTracks(score));
        Assert.Equal([expected, expected], KeysOfTracks(saved));
    }

    [Fact]
    public void AnOldSong_TheKeyOfTheHead_EndsAtTheFirstKeyOfABar()
    {
        var signs = new Dictionary<int, TestBarSigns> { [2] = new(Key: -1) };

        var score = ScoreReader.Load(OldSongWithSigns(300, 3, 2, signs));

        Assert.Equal(["2 2 -1", "2 2 -1"], KeysOfTracks(score));
    }

    private static byte[] OldDrumSongWithGrace(byte fret)
    {
        var builder = new OldSongBuilder { Tracks = [new TestTrack("Drums", 0x01) { Channel = 10 }] };
        return builder.Build([[new TestBeat { Notes = [new TestNote(1, fret) { Grace = new TestGrace(fret, 0) }] }]]);
    }

    [Theory]
    [InlineData(32)]
    [InlineData(36)]
    public void AnOldSong_AGraceNoteOnADrum_IsTheSameDrumAsTheHitAfterIt(byte number)
    {
        var track = ScoreReader.Load(OldDrumSongWithGrace(number)).Tracks[0];

        var sounds = SoundsInOrder(track);
        Assert.Equal(2, sounds.Count);
        Assert.Equal(sounds[1], sounds[0]);
        Assert.DoesNotContain(track.PercussionArticulations, drum => (int)drum.Id == 32);
    }

    [Fact]
    public void AMidiSong_ARealDrum32_IsStillLeftOutWithAWarning()
    {
        var channel = (FourBitNumber)9;
        var chunk = new TrackChunk(
            new NoteOnEvent((SevenBitNumber)32, (SevenBitNumber)90) { Channel = channel },
            new NoteOffEvent((SevenBitNumber)32, (SevenBitNumber)0) { Channel = channel, DeltaTime = 480 },
            new NoteOnEvent((SevenBitNumber)36, (SevenBitNumber)90) { Channel = channel },
            new NoteOffEvent((SevenBitNumber)36, (SevenBitNumber)0) { Channel = channel, DeltaTime = 480 });
        using var stream = new MemoryStream();
        new MidiFile(chunk) { TimeDivision = new TicksPerQuarterNoteTimeDivision(480) }.Write(stream);

        var warnings = new List<string>();
        var score = MidiImporter.ToScore(stream.ToArray(), warnings);

        Assert.Equal([36], SoundsInOrder(score.Tracks[0]));
        Assert.NotEmpty(warnings);
    }

    [Theory]
    [InlineData("P.M.", true)]
    [InlineData("pm", true)]
    [InlineData("let ring", false)]
    [InlineData("LetRing", false)]
    public void AMusicXmlLine_EndsAtItsStopWithoutText_AndStaysInItsPart(string words, bool isPalmMute)
    {
        var score = ScoreReader.Load(MusicXmlWithMarkLine(words));
        var saved = ScoreReader.Load(TestSongs.ToGuitarProBytes(score));

        foreach (var song in new[] { score, saved })
        {
            var beats = song.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).ToList();
            Assert.Equal([true, true, true, true, false], beats.Select(beat => isPalmMute ? beat.IsPalmMute : beat.IsLetRing));
            Assert.Equal([true, true, true, true, false], beats.Select(beat => isPalmMute ? beat.Notes[0].IsPalmMute : beat.Notes[0].IsLetRing));
            var next = song.Tracks[1].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).ToList();
            Assert.DoesNotContain(next, beat => beat.IsPalmMute || beat.IsLetRing || beat.Notes.Any(note => note.IsPalmMute || note.IsLetRing));
        }
    }

    // Two guitar parts of two bars; the first has the line over its four quarter notes, and the stop has no text.
    private static byte[] MusicXmlWithMarkLine(string words)
    {
        static string Note(int length, string type) =>
            $"<note><pitch><step>C</step><octave>3</octave></pitch><duration>{length}</duration><voice>1</voice><type>{type}</type></note>";
        const string attributes = "<attributes><divisions>1</divisions><time><beats>4</beats><beat-type>4</beat-type></time></attributes>";
        string start = $"<direction><direction-type><words>{words}</words></direction-type><direction-type><dashes type=\"start\"/></direction-type></direction>";
        const string stop = "<direction><direction-type><dashes type=\"stop\"/></direction-type></direction>";
        string quarters = string.Concat(Enumerable.Repeat(Note(1, "quarter"), 4));
        string whole = "<measure number=\"2\">" + Note(4, "whole") + "</measure>";
        string song = "<?xml version=\"1.0\" encoding=\"utf-8\"?><score-partwise version=\"4.0\">"
            + "<part-list><score-part id=\"P1\"><part-name>Guitar</part-name></score-part>"
            + "<score-part id=\"P2\"><part-name>Guitar 2</part-name></score-part></part-list>"
            + "<part id=\"P1\"><measure number=\"1\">" + attributes + start + quarters + stop + "</measure>" + whole + "</part>"
            + "<part id=\"P2\"><measure number=\"1\">" + attributes + quarters + "</measure>" + whole + "</part></score-partwise>";
        return System.Text.Encoding.UTF8.GetBytes(song);
    }

    private static string XmlNote(int length, string type, int staff = 1) =>
        $"<note><pitch><step>C</step><octave>4</octave></pitch><duration>{length}</duration><voice>{staff}</voice><type>{type}</type><staff>{staff}</staff></note>";

    private static string XmlClef(int staff, string sign) =>
        $"<clef number=\"{staff}\"><sign>{sign}</sign><line>{(sign == "F" ? 4 : 2)}</line></clef>";

    private static string XmlWords(string words, int staff = 1) =>
        $"<direction><direction-type><words>{words}</words></direction-type><staff>{staff}</staff></direction>";

    private const string XmlBackup = "<backup><duration>4</duration></backup>";

    // One or two piano parts; each measure is its inner XML, and the first one of a part gets the divisions and the staves.
    private static byte[] XmlPiano(params string[][] parts)
    {
        string list = string.Concat(parts.Select((_, part) => $"<score-part id=\"P{part + 1}\"><part-name>Piano</part-name></score-part>"));
        string body = string.Concat(parts.Select((measures, part) => $"<part id=\"P{part + 1}\">"
            + string.Concat(measures.Select((measure, bar) => $"<measure number=\"{bar + 1}\">{measure}</measure>")) + "</part>"));
        return System.Text.Encoding.UTF8.GetBytes(
            $"<?xml version=\"1.0\" encoding=\"utf-8\"?><score-partwise version=\"4.0\"><part-list>{list}</part-list>{body}</score-partwise>");
    }

    private static string XmlHead(string clefs) =>
        "<attributes><divisions>1</divisions><time><beats>4</beats><beat-type>4</beat-type></time><staves>2</staves>" + clefs + "</attributes>";

    private static List<AlphaTab.Model.Clef> ClefsOf(AlphaTab.Model.Staff staff) => [.. staff.Bars.Select(bar => bar.Clef)];

    [Fact]
    public void AMusicXmlClefInsideABar_HoldsInThatBarOrFromTheNextOne()
    {
        string twoQuarters = XmlNote(1, "quarter") + XmlNote(1, "quarter");
        string both = XmlNote(4, "whole") + XmlBackup + XmlNote(4, "whole", 2);
        string first = XmlHead(XmlClef(1, "G") + XmlClef(2, "F")) + twoQuarters + "<attributes>" + XmlClef(1, "F") + "</attributes>" + twoQuarters
            + XmlBackup + "<attributes>" + XmlClef(2, "G") + "</attributes>" + XmlNote(4, "whole", 2);
        string third = "<attributes>" + XmlClef(1, "G") + "</attributes>" + both;

        var score = ScoreReader.Load(XmlPiano([first, both, third]));

        var staves = score.Tracks[0].Staves;
        Assert.Equal([AlphaTab.Model.Clef.G2, AlphaTab.Model.Clef.F4, AlphaTab.Model.Clef.G2], ClefsOf(staves[0]));
        Assert.Equal([AlphaTab.Model.Clef.G2, AlphaTab.Model.Clef.G2, AlphaTab.Model.Clef.G2], ClefsOf(staves[1]));
    }

    [Fact]
    public void AMusicXmlSongWithClefsAtBarStarts_KeepsThem()
    {
        string both = XmlNote(4, "whole") + XmlBackup + XmlNote(4, "whole", 2);

        var score = ScoreReader.Load(XmlPiano([XmlHead(XmlClef(1, "G") + XmlClef(2, "F")) + both,
            "<attributes>" + XmlClef(1, "F") + "</attributes>" + both, both]));

        Assert.Equal([AlphaTab.Model.Clef.G2, AlphaTab.Model.Clef.F4, AlphaTab.Model.Clef.F4], ClefsOf(score.Tracks[0].Staves[0]));
        Assert.Equal([AlphaTab.Model.Clef.F4, AlphaTab.Model.Clef.F4, AlphaTab.Model.Clef.F4], ClefsOf(score.Tracks[0].Staves[1]));
    }

    [Fact]
    public void AMusicXmlText_StaysWithItsPartStaffBarAndNote()
    {
        string head = XmlHead(XmlClef(1, "G") + XmlClef(2, "F"));
        string quarters = string.Concat(Enumerable.Repeat(XmlNote(1, "quarter"), 4));
        string lower = XmlBackup + XmlNote(4, "whole", 2);
        string both = XmlNote(4, "whole") + lower;
        // Two texts at the first note, one for the left hand written ahead of the right hand, and one behind the last note.
        string first = head + XmlWords("one") + XmlWords("two") + XmlWords("left", 2) + quarters + XmlWords("end") + lower;

        var score = ScoreReader.Load(XmlPiano([first, both], [head + both, both]));

        Assert.Equal(["one, two", null, null, "end", null], TextsOf(score.Tracks[0].Staves[0]));
        Assert.Equal(["left", null], TextsOf(score.Tracks[0].Staves[1]));
        Assert.All(TextsOf(score.Tracks[1].Staves[0]), text => Assert.Null(text));
    }

    [Fact]
    public void AMusicXmlPalmMuteLine_GivesNoText_AndATextBesideItStays()
    {
        const string line = "<direction><direction-type><words>P.M.</words></direction-type><direction-type><dashes type=\"start\"/></direction-type></direction>";

        var score = ScoreReader.Load(XmlPiano([XmlHead("") + line + XmlWords("intro") + XmlNote(4, "whole") + XmlBackup + XmlNote(4, "whole", 2)]));

        Assert.Equal(["intro"], TextsOf(score.Tracks[0].Staves[0]));
    }

    [Theory]
    [InlineData("<words>play  softly\nhere</words>", "play softly here")]
    [InlineData("<words>very</words><words font-style=\"italic\">soft</words>", "very soft")]
    public void AMusicXmlTextInPiecesOrWithBreaks_IsOneTextAtItsPlace(string words, string expected)
    {
        string lower = XmlBackup + XmlNote(4, "whole", 2);
        string direction = $"<direction><direction-type>{words}</direction-type></direction>";
        string first = XmlHead("") + string.Concat(Enumerable.Repeat(XmlNote(1, "quarter"), 4)) + direction + XmlWords("now") + lower;

        var score = ScoreReader.Load(XmlPiano([first, XmlNote(4, "whole") + lower]));

        Assert.Equal([null, null, null, $"{expected}, now", null], TextsOf(score.Tracks[0].Staves[0]));
    }

    private static List<string?> TextsOf(AlphaTab.Model.Staff staff) =>
        [.. staff.Bars.SelectMany(bar => bar.Voices[0].Beats).Select(beat => string.IsNullOrEmpty(beat.Text) ? null : beat.Text)];
}
