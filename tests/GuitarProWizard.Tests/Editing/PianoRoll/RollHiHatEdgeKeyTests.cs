using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>The hi-hat edge numbers 22 and 26 of many electronic kits play the closed and open hi-hat on a drum track without them (R7-U05-002).</summary>
public class RollHiHatEdgeKeyTests
{
    private const int Step = 240;
    private const int Quarter = 960;
    private const string Drums = "\\title \"T\" . \\track \"D\" \\instrument percussion r.1 | r.1 |";
    private const string Piano = "\\title \"T\" . \\track \"P\" \\instrument piano \\tuning piano :1 r | r |";

    private static EditorScreen Open(string alphaTex) => new(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], []));

    private static Staff StaffOf(EditorScreen screen) => screen.Score.Tracks[0].Staves[0];

    private static double Ms(double ticks) => ticks * 500.0 / Quarter;

    /// <summary>A take of the keys, one at each tick, as the input hub hands them on.</summary>
    private static (EditResult Result, RollRecordTakeCommand Command, List<int> Pitches) Record(EditorScreen screen, params (int Key, long Tick)[] hits)
    {
        var translator = new HiHatEdgeKeyTranslator();
        var edges = RollDrumRows.EdgeKeysOf(StaffOf(screen));
        var recorder = new RollTakeRecorder();
        recorder.Start(RollTempoMap.Steady(120), 0, 0, Step, isDrumTake: RollDrumRows.IsDrumView(StaffOf(screen)));
        foreach (var (key, tick) in hits)
        {
            recorder.Feed(translator.Translate(MidiInputEvent.NoteOn(key, 90, Ms(tick)), edges));
            recorder.Feed(translator.Translate(MidiInputEvent.NoteOff(key, Ms(tick) + 30), edges));
        }

        var command = new RollRecordTakeCommand(0, 0, 0, recorder.Stop(Ms(4 * Quarter)), Step);
        var result = screen.Apply(command);
        var model = RollModel.Build(screen.Score, 0, 0);
        return (result, command, [.. model.NotesIn(0, model.Time.SongEnd, 0, 127).OrderBy(note => note.Start).Select(note => note.Pitch)]);
    }

    [Fact]
    public void ATakeWithEdgeHits_HasClosedAndOpenHiHat_AndNoNotice()
    {
        var (result, command, pitches) = Record(Open(Drums), (22, 0), (26, Quarter), (36, 2 * Quarter));

        Assert.True(result.Success, result.Message);
        Assert.Equal([42, 46, 36], pitches);
        Assert.Equal("", command.Notice);
    }

    [Fact]
    public void AnEdgeHitAndAClosedHit_InOneStep_AreOneHit()
    {
        var (result, _, pitches) = Record(Open(Drums), (22, 0), (42, 10));

        Assert.True(result.Success, result.Message);
        Assert.Equal([42], pitches);
    }

    [Fact]
    public void ATrackWithItsOwnDrum22_KeepsIt()
    {
        var screen = Open(Drums);
        var list = StaffOf(screen).Track.PercussionArticulations;
        list.Clear();
        foreach (int sound in new[] { 36, 42, 46, 22 })
        {
            list.Add(new InstrumentArticulation { Id = sound, OutputMidiNumber = sound });
        }

        var edges = RollDrumRows.EdgeKeysOf(StaffOf(screen));

        Assert.Equal(22, edges.DrumFor(22));
        Assert.Equal(46, edges.DrumFor(26));
    }

    [Fact]
    public void AKeyWithoutADrum_IsNamedInTheNotice()
    {
        var (result, command, _) = Record(Open(Drums), (36, 0), (20, Quarter), (20, 2 * Quarter));

        Assert.True(result.Success, result.Message);
        Assert.Equal("2 hits were left out: this track has no drum for MIDI key 20.", command.Notice);
    }

    [Fact]
    public void ManyKeysWithoutADrum_AreNamedUpToFive()
    {
        var (result, command, _) = Record(Open(Drums), (36, 0), (20, 240), (19, 480), (18, 720), (17, 960), (16, 1200), (15, 1440));

        Assert.True(result.Success, result.Message);
        Assert.Equal("6 hits were left out: this track has no drum for MIDI keys 15, 16, 17, 18, 19.", command.Notice);
    }

    [Fact]
    public void APianoTrack_KeepsKey22AsANote()
    {
        var (result, _, pitches) = Record(Open(Piano), (22, 0));

        Assert.True(result.Success, result.Message);
        Assert.Equal([22], pitches);
    }

    [Fact]
    public void AKeyLetGo_EndsTheDrumItStruck_AlsoWhenTheTrackChangedMeanwhile()
    {
        var translator = new HiHatEdgeKeyTranslator();
        var drums = RollDrumRows.EdgeKeysOf(StaffOf(Open(Drums)));

        var down = translator.Translate(MidiInputEvent.NoteOn(22, 90, 0), drums);
        var up = translator.Translate(MidiInputEvent.NoteOff(22, 10), default);

        Assert.Equal((42, 42), (down.Key, up.Key));
        Assert.Equal(22, translator.Translate(MidiInputEvent.NoteOn(22, 90, 20), default).Key);
    }

    [Fact]
    public void StepEntry_OfTheSameDrumTwiceInOneChord_IsOneDrum()
    {
        var entry = new RollMidiStepEntry { IsOn = true };

        entry.Accept(MidiInputEvent.NoteOn(42, 60, 0));
        entry.Accept(MidiInputEvent.NoteOn(42, 90, 1));
        var chord = entry.Flush();

        Assert.Equal(new PlayedKey(42, 90), Assert.Single(chord!));
    }
}
