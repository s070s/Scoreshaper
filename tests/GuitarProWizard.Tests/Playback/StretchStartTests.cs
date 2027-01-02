using AlphaTab.Model;
using GuitarProWizard.App.Sound;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Playback;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Playback;

/// <summary>
/// A note that is written on the first beat of a loop, a Play or an export but sounds a little early is heard at its start; one that is written after the end
/// is not. No sound device: the player sends into a list, and the export's messages are read.
/// </summary>
[Collection(AlphaTabCollection.Name)]
public sealed class StretchStartTests
{
    private const string Drums = "\\tempo 120 . \\track \"D\" \\instrument percussion :4 36 42 42 42 | 36 42 42 42 | 36 42 42 42 |";
    private const string Held = "\\tempo 120 . \\track \"G\" :1 3.6 | -.6 | 5.6 |";
    private const int Kick = 36;
    private const int Keyswitch = 24;
    private const int HeldPitch = 43;
    private const int Early = -30;
    private const double BarMilliseconds = 2000;

    private sealed class Clock : IPlaybackClock
    {
        public double Milliseconds { get; set; }
    }

    private sealed class Keys : ISoundOutput
    {
        public List<int> Struck { get; } = [];

        public void Send(int message)
        {
            if ((message & 0xF0) == SoundEvent.NoteOnKind && (message >> 16) != 0)
            {
                Struck.Add((message >> 8) & 0x7F);
            }
        }
    }

    private static Score Song(string alphaTex = Drums) => TestSongs.FromAlphaTex(alphaTex);

    private static Note FirstNote(Score score, int bar) => score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[0].Notes[0];

    private static Score PushedSong()
    {
        var score = Song();
        NotePerformances.Set(FirstNote(score, 1), new NotePerformance(OffsetTicks: Early));
        NotePerformances.Set(FirstNote(score, 2), new NotePerformance(OffsetTicks: Early));
        return score;
    }

    private static EditorScreen Open(Score score) => new(new EditorSong(score, "", SongPlace.New, [], []));

    private static void SelectBarTwo(EditorScreen screen) => screen.Selection.SelectBars(screen.Score, 0, 0, 1, 1);

    /// <summary>The keys the player strikes in two rounds of the loop over bar 2.</summary>
    private static List<int> TwoRoundsOfBarTwo(Score score)
    {
        using var screen = Open(score);
        SelectBarTwo(screen);
        Assert.True(screen.LoopTheseBars().Success);
        using var transport = new EditorTransport(screen) { Loops = true };
        var (start, problem) = transport.BeginTicks(transport.LoopToPlay()!, loops: true, fromRangeStart: true);
        Assert.True(start is not null, problem);
        var clock = new Clock();
        var keys = new Keys();
        var engine = new PlaybackEngine(keys, clock);
        engine.SetLoop(start!.Loop!.Value.Start, start.Loop.Value.End);
        engine.Play(start.Sound, start.Milliseconds);
        for (double time = 0; time < (2 * BarMilliseconds) - 100; time++)
        {
            clock.Milliseconds = time;
            engine.Pump();
        }

        return keys.Struck;
    }

    private static List<(double Milliseconds, int Key)> Struck(PlayStart start) =>
        [.. AudioRender.MessagesOf(start)
            .Where(message => (message.Packed & 0xF0) == SoundEvent.NoteOnKind && (message.Packed >> 16) != 0)
            .Select(message => (message.Milliseconds, (message.Packed >> 8) & 0x7F))];

    private static PlayStart Started((PlayStart? Start, string Problem) begun)
    {
        Assert.True(begun.Start is not null, begun.Problem);
        return begun.Start!;
    }

    [Fact]
    public void ALoopOfBarTwo_StrikesItsKickOncePerRound_AndNeverTheKickOfBarThree()
    {
        var struck = TwoRoundsOfBarTwo(PushedSong());

        Assert.Equal(2, struck.Count(key => key == Kick));
    }

    [Fact]
    public void AnExportOfBarTwo_BeginsWithItsKick_AndHoldsOneKick()
    {
        using var screen = Open(PushedSong());
        SelectBarTwo(screen);
        using var transport = new EditorTransport(screen);

        var struck = Struck(Started(transport.ExportStart(selectedBarsOnly: true)));

        Assert.Equal((0.0, Kick), struck[0]);
        Assert.Single(struck, note => note.Key == Kick);
    }

    [Fact]
    public void PlaySelectionOfBarTwo_BeginsWithItsKick_AndHoldsOneKick()
    {
        using var screen = Open(PushedSong());
        SelectBarTwo(screen);
        using var transport = new EditorTransport(screen);

        var struck = Struck(Started(transport.Begin(selectionOnly: true)));

        Assert.Equal((0.0, Kick), struck[0]);
        Assert.Single(struck, note => note.Key == Kick);
    }

    [Fact]
    public void PlayFromBarTwo_BeginsWithItsKick()
    {
        using var screen = Open(PushedSong());
        screen.Cursor.GoToBar(1);
        using var transport = new EditorTransport(screen);

        var struck = Struck(Started(transport.Begin()));

        Assert.Equal((0.0, Kick), struck[0]);
    }

    [Fact]
    public void TheSoundAsItPlaysNow_KeepsTheEarlyKickAtTheStart_WhilePlaying()
    {
        using var screen = Open(PushedSong());
        screen.Cursor.GoToBar(1);
        using var transport = new EditorTransport(screen);
        var start = Started(transport.Begin());

        Assert.Equal(start.Sound.Events, transport.SoundNow().Events);
    }

    [Fact]
    public void AKeyswitchOfTheFirstNote_StaysInTheLoop_AndComesFirst()
    {
        var score = Song();
        NotePerformances.Set(FirstNote(score, 1), new NotePerformance(Keyswitch: Keyswitch));

        var struck = TwoRoundsOfBarTwo(score);

        Assert.Equal([Keyswitch, Kick], struck.Take(2));
        Assert.Equal(2, struck.Count(key => key == Keyswitch));
    }

    [Fact]
    public void ANoteHeldIntoBarTwo_IsStruckAtTheStartOfItsExport()
    {
        using var screen = Open(Song(Held));
        SelectBarTwo(screen);
        using var transport = new EditorTransport(screen);

        var struck = Struck(Started(transport.ExportStart(selectedBarsOnly: true)));

        Assert.Equal([(0.0, HeldPitch)], struck);
    }

    [Fact]
    public void ANoteHeldIntoBarTwo_IsStruckInEachRoundOfItsLoop_ButNotByPlayFromTheBar()
    {
        Assert.Equal([HeldPitch, HeldPitch], TwoRoundsOfBarTwo(Song(Held)));
        using var screen = Open(Song(Held));
        screen.Cursor.GoToBar(1);
        using var transport = new EditorTransport(screen);

        var struck = Struck(Started(transport.Begin()));

        Assert.DoesNotContain(struck, note => note.Key == HeldPitch);
    }

    [Theory]
    // Held for a half note into the stretch, for exactly a sixteenth, for less, a note that only rings on, and a cymbal.
    [InlineData("\\track \"G\" :1 3.6 | :2 -.6 5.6 |", true)]
    [InlineData("\\track \"G\" :1 3.6 | :16 -.6 5.6 :8 5.6 :4 5.6 :2 5.6 |", true)]
    [InlineData("\\track \"G\" :1 3.6 | :32 -.6 5.6 :16 5.6 :8 5.6 :4 5.6 :2 5.6 |", false)]
    [InlineData("\\track \"G\" :2 0.5 3.6{lr} | :2 r 5.6 |", false)]
    [InlineData("\\track \"D\" \\instrument percussion :1 49 | :2 49{t} 36 |", false)]
    public void OnlyANoteHeldLongEnoughIntoBarTwo_IsStruckAtItsStart(string bars, bool isStruck)
    {
        using var screen = Open(Song("\\tempo 120 . " + bars));
        SelectBarTwo(screen);
        using var transport = new EditorTransport(screen);

        var struck = Struck(Started(transport.ExportStart(selectedBarsOnly: true)));

        Assert.Equal(isStruck, struck[0].Milliseconds == 0);
    }

    [Fact]
    public void ANoteStruckAtTheStartOfTheLoop_EndsAtItsWrittenEnd()
    {
        using var screen = Open(Song("\\tempo 120 . \\track \"G\" :1 3.6 | :2 -.6 5.6 |"));
        SelectBarTwo(screen);
        using var transport = new EditorTransport(screen);

        var messages = AudioRender.MessagesOf(Started(transport.ExportStart(selectedBarsOnly: true)));

        var end = messages.First(message => (message.Packed & 0xF0) == SoundEvent.NoteOffKind && ((message.Packed >> 8) & 0x7F) == HeldPitch);
        Assert.Equal(BarMilliseconds / 2, end.Milliseconds, 2.0);
    }

    [Fact]
    public void ALoopOfABarThatIsRepeated_StrikesItsHeldNoteOncePerRound()
    {
        var score = Song("\\tempo 120 . \\track \"G\" :1 3.6 | \\ro \\rc 2 -.6 | 5.6 |");

        Assert.Equal([HeldPitch, HeldPitch], TwoRoundsOfBarTwo(score));
    }

    [Fact]
    public void ATrackWithOnlyANoteHeldIntoTheExport_GetsItsOwnFile()
    {
        using var screen = Open(Song("\\tempo 120 . \\track \"G\" :1 3.6 | -.6 | \\track \"H\" :1 r | r |"));
        SelectBarTwo(screen);
        using var transport = new EditorTransport(screen);

        var start = Started(transport.ExportStart(selectedBarsOnly: true));

        Assert.Single(AudioRender.ChunksWithNotes(start));
        Assert.True(AudioRender.HasNotes(start, isOneTrack: true));
    }

    [Fact]
    public void ASongWithoutExactValues_PlaysTheSameSound()
    {
        using var screen = Open(Song());
        SelectBarTwo(screen);
        using var transport = new EditorTransport(screen);
        var plain = transport.SoundNow();

        var start = Started(transport.ExportStart(selectedBarsOnly: true));

        Assert.Equal(plain.Events, start.Sound.Events);
    }
}
