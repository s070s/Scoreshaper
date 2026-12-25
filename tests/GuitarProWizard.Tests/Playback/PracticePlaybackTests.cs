using System.Globalization;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Midi;
using GuitarProWizard.Core.Playback;
using GuitarProWizard.Core.Tracks;
using Melanchall.DryWetMidi.Common;
using Dry = Melanchall.DryWetMidi.Core;

namespace GuitarProWizard.Tests.Playback;

// BR-001: the practice MIDI is made from MIDI only (a Guitar Pro part is converted to MIDI first, as Play does) and is
// never saved as Guitar Pro, so OutputValidator.CheckGuitarPro has no round trip to check here; these tests prove the
// pitch and the order of every note, part by part, instead.
public sealed class PracticePlaybackTests : IDisposable
{
    private const double SecondsTolerance = 0.001;

    private readonly TempFolder temp = new("practice");

    public void Dispose() => temp.Dispose();

    private static string Bars(int barCount, int beatsPerBar, string length) =>
        string.Join(" | ", Enumerable.Range(0, barCount).Select(_ => $":{length} " + string.Join(" ", Enumerable.Range(0, beatsPerBar).Select(fret => $"{fret}.6"))));

    private static byte[] MidiOf(string alphaTex) => MidiWriter.ToBytes(TestSongs.FromAlphaTex(alphaTex));

    private static byte[] FourFourSong() => MidiOf($"\\title \"T\" \\tempo 120 \\track \"Guitar\" \\ts 4 4 {Bars(3, 4, "4")} |");

    // Bars 1-2 in 4/4 at 120, bars 3-4 in 3/4 at 60: bar 3 starts at 4 s, bar 4 at 7 s, the part ends at 10 s.
    private static byte[] ChangingSong() => MidiOf(
        $"\\title \"T\" \\tempo 120 \\track \"Guitar\" \\ts 4 4 {Bars(2, 4, "4")} | \\tempo 60 \\ts 3 4 {Bars(2, 3, "4")} |");

    private static PracticeResult Make(byte[] midi, PracticeRequest request)
    {
        Assert.True(PracticePlayback.TryMake(midi, request, out var result, out string problem), problem);
        return result!;
    }

    private static List<List<int>> PitchesPerMelodicPart(MidiSong song) =>
        song.Parts.Where(part => !part.IsDrums).Select(part => part.Notes.Select(note => note.Pitch).ToList()).ToList();

    private static List<long> StartTicksOfMelodicNotes(MidiSong song) =>
        song.Parts.Where(part => !part.IsDrums).SelectMany(part => part.Notes).Select(note => note.StartTick).ToList();

    [Theory]
    [InlineData(70)]
    [InlineData(85)]
    public void Speed_ScalesTheTimesAndKeepsTicksAndPitches(int percent)
    {
        byte[] original = FourFourSong();
        var originalSong = MidiFileReader.Read(original);

        var practice = MidiFileReader.Read(Make(original, new PracticeRequest(percent)).Midi);

        Assert.Equal(StartTicksOfMelodicNotes(originalSong), StartTicksOfMelodicNotes(practice));
        Assert.Equal(PitchesPerMelodicPart(originalSong), PitchesPerMelodicPart(practice));
        var originalClock = new TempoClock(originalSong);
        var practiceClock = new TempoClock(practice);
        foreach (long tick in StartTicksOfMelodicNotes(originalSong))
        {
            Assert.Equal(originalClock.SecondsAt(tick) * 100 / percent, practiceClock.SecondsAt(tick), SecondsTolerance);
        }

        // Bar 2 of 4/4 at 120 starts at 2 s; at the chosen speed it starts later.
        long barTwoTick = originalClock.TickAtBar(2);
        Assert.Equal(2.0 * 100 / percent, practiceClock.SecondsAt(barTwoTick), SecondsTolerance);
    }

    [Fact]
    public void Speed100_KeepsTheTempoAndEveryNote()
    {
        byte[] original = FourFourSong();
        var originalSong = MidiFileReader.Read(original);

        var practice = MidiFileReader.Read(Make(original, new PracticeRequest()).Midi);

        Assert.Equal(originalSong.Tempos, practice.Tempos);
        Assert.Equal(PitchesPerMelodicPart(originalSong), PitchesPerMelodicPart(practice));
        Assert.Equal(StartTicksOfMelodicNotes(originalSong), StartTicksOfMelodicNotes(practice));
    }

    [Fact]
    public void Speed_ScalesEveryTempoChange()
    {
        var practice = MidiFileReader.Read(Make(ChangingSong(), new PracticeRequest(70)).Midi);

        Assert.Equal([84.0, 42.0], practice.Tempos.Select(tempo => Math.Round(tempo.BeatsPerMinute, 1)));
    }

    [Theory]
    [InlineData(4, 4, 2.0)]
    [InlineData(3, 4, 1.5)]
    [InlineData(6, 8, 1.5)]
    [InlineData(7, 8, 1.75)]
    public void CountIn_IsOneBarOfClicksAndShiftsEveryNoteByExactlyThatBar(int beats, int denominator, double barSeconds)
    {
        byte[] original = MidiOf($"\\title \"T\" \\tempo 120 \\track \"Guitar\" \\ts {beats} {denominator} {Bars(2, beats, denominator.ToString(CultureInfo.InvariantCulture))} |");
        var originalSong = MidiFileReader.Read(original);

        var result = Make(original, new PracticeRequest(CountIn: true));

        var practice = MidiFileReader.Read(result.Midi);
        long barTicks = originalSong.TicksPerQuarter * 4 / denominator * beats;
        Assert.Equal(barSeconds, result.CountInLength.TotalSeconds, SecondsTolerance);
        Assert.Equal(StartTicksOfMelodicNotes(originalSong).Select(tick => tick + barTicks), StartTicksOfMelodicNotes(practice));
        Assert.Equal(PitchesPerMelodicPart(originalSong), PitchesPerMelodicPart(practice));
        var clicks = practice.Parts.Single(part => part.IsDrums).Notes;
        Assert.Equal(beats, clicks.Count);
        Assert.Equal(ClickTrack.FirstBeatKey, clicks[0].Pitch);
        Assert.All(clicks.Skip(1), click => Assert.Equal(ClickTrack.BeatKey, click.Pitch));
        Assert.All(clicks, click => Assert.True(click.StartTick < barTicks && click.EndTick <= barTicks));
        Assert.Equal(barTicks / beats, clicks[1].StartTick - clicks[0].StartTick);
    }

    [Theory]
    [InlineData("\\ts 1 4 :4 0.6 | \\ts 4 4 :4 0.6 1.6 2.6 3.6 |", 4, 2.0)]
    [InlineData("\\ts 2 4 :4 0.6 1.6 | \\ts 4 4 :4 0.6 1.6 2.6 3.6 |", 4, 2.0)]
    [InlineData("\\ts 3 4 :4 0.6 1.6 2.6 | \\ts 4 4 :4 0.6 1.6 2.6 3.6 |", 3, 1.5)]
    [InlineData("\\ts 2 4 :4 0.6 1.6 | 0.6 1.6 |", 2, 1.0)]
    [InlineData("\\ts 4 4 :4 0.6 1.6 2.6 3.6 | \\ts 8 4 :4 0.6 1.6 2.6 3.6 0.6 1.6 2.6 3.6 |", 4, 2.0)]
    [InlineData("\\ac :4 0.6 | 0.6 1.6 2.6 3.6 |", 4, 2.0)]
    public void CountIn_AShortFirstBar_IsCountedAsAFullBarOfTheSecond(string bars, int clickCount, double seconds)
    {
        var result = Make(MidiOf($"\\title \"T\" \\tempo 120 \\track \"Guitar\" {bars}"), new PracticeRequest(CountIn: true));

        Assert.Equal(clickCount, DrumClicks(result).Count);
        Assert.Equal(seconds, result.CountInLength.TotalSeconds, SecondsTolerance);
    }

    [Theory]
    [InlineData(100)]
    [InlineData(50)]
    public void CountIn_ClicksAreTheMetronomesAtTheChosenVolume(int volumePercent)
    {
        var result = Make(FourFourSong(), new PracticeRequest(CountIn: true, ClickVolumePercent: volumePercent));

        var clicks = DrumClicks(result);
        Assert.Equal(4, clicks.Count);
        // The player keeps the drum channel at full, so the clicks have the metronome's own loudness.
        int accent = ClickTrack.VelocityAt(ClickTrack.FirstBeatVelocity, volumePercent);
        int beat = ClickTrack.VelocityAt(ClickTrack.BeatVelocity, volumePercent);
        Assert.Equal((ClickTrack.FirstBeatKey, accent), clicks[0]);
        Assert.All(clicks.Skip(1), click => Assert.Equal((ClickTrack.BeatKey, beat), click));
    }

    [Fact]
    public void CountIn_TwoBars_ClicksTwoBarsInTheChosenSound_AndShiftsTheMusicByBoth()
    {
        byte[] original = FourFourSong();
        var originalSong = MidiFileReader.Read(original);

        var result = Make(original, new PracticeRequest(CountIn: true, Sound: ClickSound.WoodBlock, CountInBars: ClickSounds.TwoBars));

        var practice = MidiFileReader.Read(result.Midi);
        long barTicks = originalSong.TicksPerQuarter * 4;
        var clicks = DrumClicks(result);
        Assert.Equal(4.0, result.CountInLength.TotalSeconds, SecondsTolerance);
        Assert.Equal(StartTicksOfMelodicNotes(originalSong).Select(tick => tick + (2 * barTicks)), StartTicksOfMelodicNotes(practice));
        Assert.Equal(8, clicks.Count);
        Assert.All(clicks, click => Assert.Equal(ClickSounds.ClavesKey, click.Pitch));
        Assert.Equal(2, clicks.Count(click => click.Velocity == clicks[0].Velocity));
        Assert.True(clicks[0].Velocity > clicks[1].Velocity);
    }

    [Fact]
    public void CountIn_TwoBars_InTheClickSound_HighClickOnTheFirstBeatOfEachBar()
    {
        var result = Make(FourFourSong(), new PracticeRequest(CountIn: true, CountInBars: ClickSounds.TwoBars));

        var clicks = DrumClicks(result);
        Assert.Equal(
            [ClickTrack.FirstBeatKey, ClickTrack.BeatKey, ClickTrack.BeatKey, ClickTrack.BeatKey, ClickTrack.FirstBeatKey, ClickTrack.BeatKey, ClickTrack.BeatKey, ClickTrack.BeatKey],
            clicks.Select(click => click.Pitch));
    }

    [Fact]
    public void CountIn_BeforeALaterLoop_HasThatBarsSignatureAndTempo()
    {
        var result = Make(ChangingSong(), new PracticeRequest(CountIn: true, FirstBar: 3, LastBar: 4));

        // Three beats of one second (3/4 at 60), then the song from its start at its own tempo.
        Assert.Equal(3.0, result.CountInLength.TotalSeconds, SecondsTolerance);
        Assert.Equal([ClickTrack.FirstBeatKey, ClickTrack.BeatKey, ClickTrack.BeatKey], DrumClicks(result).Select(click => click.Pitch));
        Assert.Equal(7.0, result.Loop!.Start.TotalSeconds, SecondsTolerance);
        Assert.Equal(13.0, result.Loop.End.TotalSeconds, SecondsTolerance);
    }

    [Fact]
    public void CountIn_AtVolumeZero_HasNoClicksButStillShiftsTheMusic()
    {
        var result = Make(FourFourSong(), new PracticeRequest(CountIn: true, ClickVolumePercent: 0));

        Assert.DoesNotContain(MidiFileReader.Read(result.Midi).Parts, part => part.IsDrums);
        Assert.Equal(2.0, result.CountInLength.TotalSeconds, SecondsTolerance);
    }

    [Fact]
    public void CountIn_KeepsItsLoudnessWhenTheSongTurnsTheDrumChannelDown()
    {
        var file = Dry.MidiFile.Read(new MemoryStream(FourFourSong()));
        file.Chunks.OfType<Dry.TrackChunk>().First().Events.Insert(0, new Dry.ControlChangeEvent((SevenBitNumber)7, (SevenBitNumber)50) { Channel = (FourBitNumber)9 });
        using var stream = new MemoryStream();
        file.Write(stream);

        var result = Make(stream.ToArray(), new PracticeRequest(CountIn: true));

        // What the player sends: the drum channel stays at full and the clicks keep their own loudness.
        var sent = GuitarProWizard.App.Sound.AudioRender.MessagesOf(new GuitarProWizard.Core.Editing.PlayStart(SoundTimeline.From(result.Midi), 0, []))
            .Select(message => (Kind: message.Packed & 0xFF, Data1: (message.Packed >> 8) & 0x7F, Data2: (message.Packed >> 16) & 0x7F)).ToList();
        var clicks = sent.Where(message => message.Kind == 0x99).ToList();
        Assert.Equal(ClickTrack.FirstBeatVelocity, clicks[0].Data2);
        Assert.Equal(ClickTrack.BeatVelocity, clicks[1].Data2);
        Assert.All(sent.Where(message => message.Kind == 0xB9 && message.Data1 == 7), message => Assert.Equal(127, message.Data2));
    }

    private static List<(int Pitch, int Velocity)> DrumClicks(PracticeResult result)
    {
        var file = Dry.MidiFile.Read(new MemoryStream(result.Midi));
        return [.. file.Chunks.OfType<Dry.TrackChunk>().SelectMany(chunk => chunk.Events).OfType<Dry.NoteOnEvent>()
            .Where(note => (int)note.Channel == 9).Select(note => ((int)note.NoteNumber, (int)note.Velocity))];
    }

    [Theory]
    [InlineData(70)]
    [InlineData(85)]
    public void CountIn_FollowsTheChosenSpeed(int percent)
    {
        var result = Make(FourFourSong(), new PracticeRequest(percent, CountIn: true));

        Assert.Equal(2.0 * 100 / percent, result.CountInLength.TotalSeconds, SecondsTolerance);
    }

    [Fact]
    public void WithoutCountIn_ThereAreNoClicksAndNoShift()
    {
        var result = Make(FourFourSong(), new PracticeRequest());

        Assert.Equal(TimeSpan.Zero, result.CountInLength);
        Assert.DoesNotContain(MidiFileReader.Read(result.Midi).Parts, part => part.IsDrums);
    }

    [Theory]
    [InlineData(100, false)]
    [InlineData(85, true)]
    [InlineData(70, false)]
    public void Loop_ReturnsTheStartAndEndOfTheBarsAcrossATempoAndSignatureChange(int percent, bool countIn)
    {
        byte[] original = ChangingSong();

        // Bars 2 to 3: from 2 s (bar 2, 4/4 at 120) to 7 s (end of bar 3, 3/4 at 60).
        var result = Make(original, new PracticeRequest(percent, countIn, 2, 3));

        double countInSeconds = countIn ? 2.0 : 0;
        Assert.Equal((countInSeconds + 2.0) * 100 / percent, result.Loop!.Start.TotalSeconds, SecondsTolerance);
        Assert.Equal((countInSeconds + 7.0) * 100 / percent, result.Loop.End.TotalSeconds, SecondsTolerance);
        Assert.Equal(countIn ? 2.0 * 100 / percent : 0, result.CountInLength.TotalSeconds, SecondsTolerance);
    }

    [Fact]
    public void Loop_StartsOnTheFirstBeatOfItsFirstBar()
    {
        byte[] original = ChangingSong();
        var originalClock = new TempoClock(MidiFileReader.Read(original));
        var practice = MidiFileReader.Read(Make(original, new PracticeRequest(85, true, 3, 4)).Midi);
        var practiceClock = new TempoClock(practice);
        var result = Make(original, new PracticeRequest(85, true, 3, 4));
        long countInTicks = originalClock.FirstBeatTicks * 3; // the count-in has the three beats of bar 3, where the loop begins

        long startTick = practiceClock.TickAt(result.Loop!.Start.TotalSeconds) - countInTicks;
        long endTick = practiceClock.TickAt(result.Loop.End.TotalSeconds) - countInTicks;

        Assert.Equal(new BarBeat(3, 1), originalClock.BarBeatAtTick(startTick));
        Assert.Equal(originalClock.TickAtBar(5), endTick);
        // The count-in is 3 s (three beats at 60); bar 3 lies 4 s into the music.
        Assert.Equal((3.0 + 4.0) * 100 / 85, result.Loop.Start.TotalSeconds, SecondsTolerance);
        Assert.Equal((3.0 + 10.0) * 100 / 85, result.Loop.End.TotalSeconds, SecondsTolerance);
    }

    [Fact]
    public void Loop_OfTheWholePartEndsAtTheEndOfItsLastBar()
    {
        var result = Make(FourFourSong(), new PracticeRequest(100, false, 1, 3));

        Assert.Equal(TimeSpan.Zero, result.Loop!.Start);
        Assert.Equal(6.0, result.Loop.End.TotalSeconds, SecondsTolerance);
    }

    [Fact]
    public void NoLoopRequested_GivesNoLoop() => Assert.Null(Make(FourFourSong(), new PracticeRequest(70)).Loop);

    [Theory]
    [InlineData(45, 0, 0)]
    [InlineData(100, 0, 2)]
    [InlineData(100, 3, 2)]
    [InlineData(100, 1, 4)]
    [InlineData(100, 4, 4)]
    public void ImpossibleRequests_AreRefusedWithAPlainSentence_AndChangeNothing(int percent, int firstBar, int lastBar)
    {
        byte[] original = FourFourSong();
        byte[] copy = [.. original];
        var request = firstBar == 0 && lastBar == 0 ? new PracticeRequest(percent) : new PracticeRequest(percent, true, firstBar, lastBar);

        bool made = PracticePlayback.TryMake(original, request, out var result, out string problem);

        Assert.False(made);
        Assert.Null(result);
        Assert.EndsWith(".", problem);
        Assert.Equal(copy, original);
    }

    [Fact]
    public void OnlyOneBarNumber_IsRefused()
    {
        Assert.False(PracticePlayback.TryMake(FourFourSong(), new PracticeRequest(100, false, 2, null), out var result, out string problem));
        Assert.Null(result);
        Assert.Contains("first and the last bar", problem);
    }

    [Fact]
    public void APartWithoutNotes_IsRefused()
    {
        byte[] silent = MidiOf("\\title \"T\" \\tempo 120 \\track \"Guitar\" :4 r r r r |");

        Assert.False(PracticePlayback.TryMake(silent, new PracticeRequest(70), out var result, out string problem));
        Assert.Null(result);
        Assert.Contains("no notes", problem);
    }

    [Fact]
    public void TryPrepare_MakesThePracticeMidiInMemory_AndWritesNothing()
    {
        string midiPath = Path.Combine(temp.Path, "Song.mid");
        File.WriteAllBytes(midiPath, FourFourSong());

        Assert.True(PracticePlayback.TryPrepare([midiPath], new PracticeRequest(85, true, 2, 3), out var result, out string problem), problem);

        Assert.NotEmpty(result!.Midi);
        Assert.Equal(midiPath, Assert.Single(Directory.GetFileSystemEntries(temp.Path)));
    }

    [Fact]
    public void TryPrepare_FromAGuitarProFile_KeepsEveryPitchOfTheMidiMadeFromIt()
    {
        string guitarProPath = Path.Combine(temp.Path, "Song.gp");
        File.WriteAllBytes(guitarProPath, TestSongs.ToGuitarProBytes(TestSongs.FromAlphaTex($"\\title \"T\" \\tempo 120 \\track \"Guitar\" {Bars(2, 4, "4")} |")));
        var plain = MidiFileReader.Read(MidiWriter.ToBytes(ScoreReader.LoadFile(guitarProPath)));

        Assert.True(PracticePlayback.TryPrepare([guitarProPath], new PracticeRequest(70, true), out var result, out string problem), problem);

        Assert.Equal(PitchesPerMelodicPart(plain), PitchesPerMelodicPart(MidiFileReader.Read(result!.Midi)));
    }

    [Fact]
    public void TryPrepare_WhenRefused_WritesNothing()
    {
        string midiPath = Path.Combine(temp.Path, "Song.mid");
        File.WriteAllBytes(midiPath, FourFourSong());

        Assert.False(PracticePlayback.TryPrepare([midiPath], new PracticeRequest(45), out var result, out string problem));

        Assert.Null(result);
        Assert.NotEqual("", problem);
    }
}
