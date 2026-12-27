using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.Tests.Playback;

public sealed class LiveKeyPlayerTests
{
    private static readonly LiveVoice Piano = new(Channel: 2, Program: 4, IsDrums: false);

    private sealed class ListOutput : ISoundOutput
    {
        public List<int> Sent { get; } = [];

        public void Send(int message) => Sent.Add(message);
    }

    private static int Pack(int status, int first, int second) => status | (first << 8) | (second << 16);

    private static MidiInputEvent NoteOn(int key, int velocity) => new(MidiInputKind.NoteOn, 0, key, velocity, false, "Keys", 0);

    private static MidiInputEvent NoteOff(int key) => new(MidiInputKind.NoteOff, 0, key, 0, false, "Keys", 0);

    [Fact]
    public void Play_NoteOn_SendsTheInstrumentThenTheNote_AndSaysItWasHandled()
    {
        var output = new ListOutput();

        bool isHandled = new LiveKeyPlayer(output, () => false).Play(NoteOn(64, 77), Piano);

        Assert.True(isHandled);
        Assert.Equal([Pack(0xC2, 4, 0), Pack(0xB2, 7, 127), Pack(0xB2, 10, 64), Pack(0x92, 64, 77)], output.Sent);
    }

    [Fact]
    public void Play_NoteOn_WhileASongPlays_SendsOnlyTheNote()
    {
        var output = new ListOutput();

        new LiveKeyPlayer(output, () => true).Play(NoteOn(64, 77), Piano);

        Assert.Equal([Pack(0x92, 64, 77)], output.Sent);
    }

    [Fact]
    public void Play_WithoutAVoice_SendsNoNewNote_AndSaysItWasNotHandled()
    {
        var output = new ListOutput();

        bool isHandled = new LiveKeyPlayer(output, () => false).Play(NoteOn(64, 77), voice: null);

        Assert.False(isHandled);
        Assert.Empty(output.Sent);
    }

    [Fact]
    public void Play_WithoutAVoice_StillEndsAKeyThatSoundedAndAPedalThatWentDown()
    {
        var output = new ListOutput();
        var keys = new LiveKeyPlayer(output, () => false);
        keys.Play(NoteOn(64, 77), Piano);
        keys.Play(MidiInputEvent.SustainOn(1), Piano);
        output.Sent.Clear();

        bool isKeyHandled = keys.Play(NoteOff(64), voice: null);
        bool isPedalHandled = keys.Play(MidiInputEvent.SustainOff(2), voice: null);

        Assert.True(isKeyHandled);
        Assert.True(isPedalHandled);
        Assert.Equal([Pack(0x82, 64, 0), Pack(0xB2, 64, 0)], output.Sent);
    }

    [Fact]
    public void Play_ReadsWhetherASongPlaysAtEveryEvent()
    {
        var output = new ListOutput();
        bool songPlays = false;
        var keys = new LiveKeyPlayer(output, () => songPlays);

        keys.Play(NoteOn(60, 90), Piano);
        songPlays = true;
        keys.Play(NoteOn(62, 90), Piano);

        Assert.Equal([Pack(0xC2, 4, 0), Pack(0xB2, 7, 127), Pack(0xB2, 10, 64), Pack(0x92, 60, 90), Pack(0x92, 62, 90)], output.Sent);
    }

    [Fact]
    public void ReleaseAll_EndsEveryHeldKey()
    {
        var output = new ListOutput();
        var keys = new LiveKeyPlayer(output, () => true);
        keys.Play(NoteOn(60, 90), Piano);
        output.Sent.Clear();

        keys.ReleaseAll();

        Assert.Equal([Pack(0x82, 60, 0)], output.Sent);
    }


    [Fact]
    public void ReleaseAll_EndsTheKeyAndThePedal_AndALateKeyUpSendsNothing()
    {
        var output = new ListOutput();
        var keys = new LiveKeyPlayer(output, () => true);
        keys.Play(NoteOn(60, 90), Piano);
        keys.Play(new MidiInputEvent(MidiInputKind.Sustain, 0, 0, 0, true, "Keys", 0), Piano);
        output.Sent.Clear();

        keys.ReleaseAll();
        keys.Play(NoteOff(60), Piano);

        Assert.Equal([Pack(0x82, 60, 0), Pack(0xB2, 64, 0)], output.Sent);
    }
}
