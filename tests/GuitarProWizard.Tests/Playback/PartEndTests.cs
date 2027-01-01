using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Midi;
using GuitarProWizard.Core.Playback;
using GuitarProWizard.Tests.Midi;
using Melanchall.DryWetMidi.Core;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Playback;

/// <summary>A part whose last bars are silent is as long as its bars say, for the notes strip, for practising and for joining (R15-U02-002).</summary>
public sealed class PartEndTests
{
    private const double SecondsTolerance = 0.001;
    private const string Rests = " | r.1 | r.1 | r.1 |";

    private static byte[] MidiOf(string bars) =>
        MidiWriter.ToBytes(TestSongs.FromAlphaTex($"\\title \"T\" \\tempo 120 \\track \"Guitar\" \\ts 4 4 {bars}"));

    // Notes only in the first of four bars of 2 s each.
    private static byte[] SilentBarsPart() => MidiOf(":4 0.6 1.6 2.6 3.6" + Rests);

    private static NotePreview PreviewOf(byte[] midi) => NotePreview.From(MidiFileReader.Read(midi));

    private static PracticeResult Practise(byte[] midi, PracticeRequest request)
    {
        Assert.True(PracticePlayback.TryMake(midi, request, out var result, out string problem), problem);
        return result!;
    }

    [Fact]
    public void TheNotesStrip_HasTheSilentBarsToo()
    {
        var preview = PreviewOf(SilentBarsPart());

        Assert.Equal(4, preview.BarCount);
        Assert.Equal(8, preview.DurationSeconds, SecondsTolerance);
        Assert.Equal(6, preview.BarStartSeconds(4), SecondsTolerance);
        Assert.Equal(8, preview.BarEndSeconds(4), SecondsTolerance);
        Assert.Equal(new BarBeat(4, 4), preview.BarBeatAt(7.9));
    }

    [Fact]
    public void ALoopCanReachTheLastSilentBar_AndThePlayGoesToThePartsEnd()
    {
        var result = Practise(SilentBarsPart(), new PracticeRequest(100, FirstBar: 1, LastBar: 4));

        Assert.Equal(4, result.Bars.Count);
        Assert.Equal(8, result.Loop!.End.TotalSeconds, SecondsTolerance);
        Assert.Equal(8000, result.EndOfMusicMilliseconds, 1);
    }

    [Fact]
    public void TheEndOfThePlay_FollowsTheSpeed()
    {
        var result = Practise(SilentBarsPart(), new PracticeRequest(50));

        Assert.Equal(16000, result.EndOfMusicMilliseconds, 1);
    }

    [Theory]
    [InlineData(":8 3.6{gr} :4 0.6 1.6 2.6 3.6 | r.1 |", 2)]
    [InlineData("\\ac :4 0.6 | :4 0.6 1.6 2.6 3.6 | r.1 |", 3)]
    public void AGraceNoteOrAPickupAtTheStart_KeepsTheRightNumberOfBars(string bars, int expected)
    {
        Assert.Equal(expected, PreviewOf(MidiOf(bars)).BarCount);
    }

    [Fact]
    public void AFileWhoseEndMarkStandsAtItsLastNote_IsAsBefore()
    {
        var notes = MidiTestFiles.Chunk(
        [
            .. MidiTestFiles.NoteEvents(0, MidiTestFiles.Quarter, 60),
            .. MidiTestFiles.NoteEvents(MidiTestFiles.Bar, MidiTestFiles.Bar + MidiTestFiles.Quarter, 62),
        ]);
        byte[] midi = MidiTestFiles.BytesOf(notes);

        var preview = PreviewOf(midi);
        var result = Practise(midi, new PracticeRequest(100));

        // The last note ends a beat into bar 2: 2.5 s at 120.
        Assert.Equal(2.5, preview.DurationSeconds, SecondsTolerance);
        Assert.Equal(2, preview.BarCount);
        Assert.Equal(0, result.EndOfMusicMilliseconds);
    }

    [Fact]
    public void ALastNoteThatRingsOnPastTheLastBar_AddsNoBar()
    {
        // The last note starts in bar 2 and ends a beat into bar 3; the file's end mark stands there.
        var notes = MidiTestFiles.Chunk(MidiTestFiles.NoteEvents(MidiTestFiles.Bar, (2 * MidiTestFiles.Bar) + MidiTestFiles.Quarter, 60));

        var preview = PreviewOf(MidiTestFiles.BytesOf(notes));

        Assert.Equal(2, preview.BarCount);
        Assert.Equal(4.5, preview.DurationSeconds, SecondsTolerance);
    }

    [Fact]
    public void Joining_StartsTheNextPartAfterTheWholeBarOfTheLastNote()
    {
        // The first part's end mark stands at the end of its last note, in the middle of bar 2.
        var first = MidiTestFiles.Chunk(
        [
            .. MidiTestFiles.NoteEvents(0, MidiTestFiles.Quarter, 60),
            .. MidiTestFiles.NoteEvents(MidiTestFiles.Bar, MidiTestFiles.Bar + MidiTestFiles.Quarter, 62),
        ]);
        var second = MidiTestFiles.Chunk(MidiTestFiles.NoteEvents(0, MidiTestFiles.Bar, 64));

        var joined = MidiFileReader.Read(MidiJoiner.Join([MidiTestFiles.BytesOf(first), MidiTestFiles.BytesOf(second)], 0));

        var starts = joined.Parts.SelectMany(part => part.Notes).Select(note => note.StartTick).Order();
        Assert.Equal([0, MidiTestFiles.Bar, 2 * MidiTestFiles.Bar], starts);
    }

    [Fact]
    public void ATrackWithoutNotes_DoesNotCutThePartShort()
    {
        var tempos = MidiTestFiles.Chunk((0, new SetTempoEvent(500_000)));
        var notes = MidiTestFiles.Chunk(
        [
            .. MidiTestFiles.NoteEvents(0, MidiTestFiles.Quarter, 60),
            (2 * MidiTestFiles.Bar, new TextEvent("end")),
        ]);

        Assert.Equal(2, PreviewOf(MidiTestFiles.BytesOf(tempos, notes)).BarCount);
    }

    [Fact]
    public void ThePlayOfTheResults_IsToldWhereTheMusicEnds()
    {
        string play = Editing.AppSource.File("ViewModels", "MainViewModel.Play.cs");

        Assert.Contains("endOfMusic: result.EndOfMusicMilliseconds", play);
    }
}
