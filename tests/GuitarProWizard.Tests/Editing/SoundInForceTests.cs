using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Playback;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;

namespace GuitarProWizard.Tests.Editing;

/// <summary>The short previews and the live keyboard take the instrument, volume and pan in force at their place; no sound device is used.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class SoundInForceTests
{
    private const int CleanGuitar = 27;
    private const int Overdrive = 29;
    private const int Distortion = 30;
    private const string OneBar = "1.6 1.6 1.6 1.6 |";
    private const string FiveBars = ":4 " + OneBar + OneBar + OneBar + OneBar + OneBar;

    // A change of sound at bar 3 and in the middle of bar 5, "keep the sound" at bar 4, volume and pan at bar 2.
    private static Score Song()
    {
        var score = TestSongs.FromAlphaTex(FiveBars);
        var track = score.Tracks[0];
        // alphaTex marks its own sound on the first beat; the track's number below is the one that counts here.
        BeatAt(score, 0, 0).Automations.Clear();
        track.PlaybackInfo.Program = CleanGuitar;
        track.PlaybackInfo.Volume = 13;
        track.PlaybackInfo.Balance = 8;
        Add(score, 1, 0, AutomationType.Volume, 6);
        Add(score, 1, 0, AutomationType.Balance, 4);
        Add(score, 2, 0, AutomationType.Instrument, Distortion);
        Add(score, 3, 0, AutomationType.Instrument, -1);
        Add(score, 4, 2, AutomationType.Instrument, Overdrive);
        return score;
    }

    private static void Add(Score score, int bar, int beat, AutomationType type, double value) =>
        BeatAt(score, bar, beat).Automations.Add(new Automation { Type = type, Value = value, RatioPosition = 0, IsLinear = false });

    private static Beat BeatAt(Score score, int bar, int beat) => score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[beat];

    private static double TickOf(Beat beat) => beat.Voice.Bar.MasterBar.Start + beat.PlaybackStart;

    private static List<MidiEvent> EventsOf(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        return [.. MidiFile.Read(stream).GetTrackChunks().SelectMany(chunk => chunk.Events)];
    }

    private static int ProgramOf(byte[] bytes) => EventsOf(bytes).OfType<ProgramChangeEvent>().Single().ProgramNumber;

    private static int ControllerOf(byte[] bytes, int controller) =>
        EventsOf(bytes).OfType<ControlChangeEvent>().Single(change => change.ControlNumber == controller).ControlValue;

    [Theory]
    [InlineData(0, 0, CleanGuitar)]
    [InlineData(2, 0, Distortion)]
    [InlineData(3, 0, Distortion)]
    [InlineData(4, 1, Distortion)]
    [InlineData(4, 2, Overdrive)]
    public void ATypedNote_IsHeardWithTheInstrumentInForceThere(int bar, int beat, int program)
    {
        var score = Song();

        Assert.Equal(program, ProgramOf(EditorPlayback.PreviewMidi(BeatAt(score, bar, beat))!));
    }

    [Fact]
    public void APreview_HoldsTheVolumeAndPanInForce()
    {
        var score = Song();

        byte[] before = EditorPlayback.PreviewMidi(BeatAt(score, 0, 0))!;
        byte[] after = EditorPlayback.PreviewMidi(BeatAt(score, 1, 0))!;

        Assert.Equal((104, 64), (ControllerOf(before, 7), ControllerOf(before, 10)));
        Assert.Equal((48, 32), (ControllerOf(after, 7), ControllerOf(after, 10)));
    }

    [Fact]
    public void ThePianoRollAndTheLiveKeyboard_TakeTheSameSoundAsTheTypedNote()
    {
        var score = Song();
        var track = score.Tracks[0];
        var beat = BeatAt(score, 3, 1);

        byte[] drawn = EditorPlayback.PreviewPitchesMidi(track, [60], tick: TickOf(beat))!;
        var live = SoundInForce.At(track, SoundInForce.TickAt(score, 3, beat));

        Assert.Equal(ProgramOf(EditorPlayback.PreviewMidi(beat)!), ProgramOf(drawn));
        Assert.Equal((Distortion, 48, 32), (live.Program, live.Levels.ChannelVolume, live.Levels.ChannelPan));
    }

    [Fact]
    public void ASoundWithAPlaceTakesItsSound_OneWithoutKeepsTheStart()
    {
        var score = Song();
        var track = score.Tracks[0];
        var levels = TrackLevels.Of(track);

        byte[] library = EditorPlayback.PreviewRunMidi(track, [60], 480, 480, levels, TickOf(BeatAt(score, 2, 0)))!;
        byte[] scale = EditorPlayback.PreviewRunMidi(track, [60], 480, 480, levels)!;

        Assert.Equal((Distortion, 48, 32), (ProgramOf(library), ControllerOf(library, 7), ControllerOf(library, 10)));
        Assert.Equal((CleanGuitar, 104, 64), (ProgramOf(scale), ControllerOf(scale, 7), ControllerOf(scale, 10)));
    }

    [Fact]
    public void TheChordLibrary_HearsTheSoundAtTheCursor()
    {
        var screen = new EditorScreen(new EditorSong(Song(), "", SongPlace.New, [], []));
        screen.Cursor.GoToBar(2);
        var state = ChordLibraryTool.Open(screen, out string problem);
        Assert.True(state is not null, problem);

        Assert.Equal(Distortion, ProgramOf(state!.HearMidi(state.Rows[0])!));
    }

    [Fact]
    public void ADrumTrack_KeepsItsInstrument()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"D\" \\instrument percussion :4 r r r r | r r r r |");
        var track = score.Tracks[0];
        int program = (int)track.PlaybackInfo.Program;
        Add(score, 1, 0, AutomationType.Instrument, Distortion);

        Assert.Equal(program, SoundInForce.At(track, TickOf(BeatAt(score, 1, 0))).Program);
    }
}
