using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Validation;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Interaction;
using Dry = Melanchall.DryWetMidi.Core;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Editing.Stage2;

/// <summary>
/// A jump (D.C., D.S., To Coda, Fine) is played in a MIDI file and in the Editor's playback: the bars are unfolded in the order the musician reads them, in every track
/// (a drum track too), and "play from a bar" starts at the bar and follows the jumps after it. Bar n holds four quarter notes on fret n (guitar) and four hits (drums).
/// </summary>
[Collection(AlphaTabCollection.Name)]
public class JumpPlaybackTests
{
    private const int NotesPerBar = 4;
    private const int DrumChannel = 9;
    private const int LowStringPitch = 40; // the low string of the song is E2: fret n sounds 40 + n
    private const string FiveBars =
        "\\title \"T\" \\tempo 120 . \\track \"G\" :4 1.6 1.6 1.6 1.6 | 2.6 2.6 2.6 2.6 | 3.6 3.6 3.6 3.6 | 4.6 4.6 4.6 4.6 | 5.6 5.6 5.6 5.6 | " +
        "\\track \"D\" \\instrument percussion :4 42 42 42 42 | 42 42 42 42 | 42 42 42 42 | 42 42 42 42 | 42 42 42 42 |";

    private static Score Song(params (int Bar, Direction Direction)[] directions)
    {
        var score = TestSongs.FromAlphaTex(FiveBars);
        directions.ToList().ForEach(entry => score.MasterBars[entry.Bar].AddDirection(entry.Direction));
        Assert.Equal("", JumpCheck.Problem(score));
        return score;
    }

    /// <summary>The written bars (counted from 1) in the order the MIDI writer plays them.</summary>
    private static string PlayedOrder(Score score)
    {
        MidiWriter.ToBytes(score, out var played);
        return string.Join(" ", played.Select(bar => bar.Bar.Index + 1));
    }

    public static TheoryData<string, string> Cases => new()
    {
        { "DC", "1 2 3 1 2 3 4 5" },
        { "DCFine", "1 2 3 4 1 2" },
        { "DCCoda", "1 2 3 4 1 2 5" },
        { "DS", "1 2 3 4 2 3 4 5" },
        { "DSFine", "1 2 3 4 2 3" },
        { "DSCoda", "1 2 3 4 2 3 5" },
    };

    // Written down as the musician reads it: D.C. on bar 3; D.C. al Fine on bar 4 with the Fine on bar 2; D.C. al Coda on bar 4 with To Coda on bar 2 and the Coda on bar 5;
    // D.S. on bar 4 with the Segno on bar 2; D.S. al Fine on bar 4 (Segno bar 2, Fine bar 3); D.S. al Coda on bar 4 (Segno bar 2, To Coda bar 3, Coda bar 5).
    private static Score Named(string name) => name switch
    {
        "DC" => Song((2, Direction.JumpDaCapo)),
        "DCFine" => Song((1, Direction.TargetFine), (3, Direction.JumpDaCapoAlFine)),
        "DCCoda" => Song((1, Direction.JumpDaCoda), (3, Direction.JumpDaCapoAlCoda), (4, Direction.TargetCoda)),
        "DS" => Song((1, Direction.TargetSegno), (3, Direction.JumpDalSegno)),
        "DSFine" => Song((1, Direction.TargetSegno), (2, Direction.TargetFine), (3, Direction.JumpDalSegnoAlFine)),
        _ => Song((1, Direction.TargetSegno), (2, Direction.JumpDaCoda), (3, Direction.JumpDalSegnoAlCoda), (4, Direction.TargetCoda)),
    };

    private const string OneBarOfFour = " :4 1.6 1.6 1.6 1.6 ";

    /// <summary>Repeat start on bar 1, first ending with the repeat sign on bar 2, second ending from bar 3 on.</summary>
    private static Score TwoEndings(Direction jump, int jumpBar, params (int Bar, Direction Direction)[] more)
    {
        var score = TestSongs.FromAlphaTex("\\tempo 120 . \\ro" + OneBarOfFour + "| \\ae 1 \\rc 2" + OneBarOfFour + "| \\ae 2" + OneBarOfFour + "|" + OneBarOfFour + "|" + OneBarOfFour + "|");
        score.MasterBars[jumpBar].AddDirection(jump);
        more.ToList().ForEach(entry => score.MasterBars[entry.Bar].AddDirection(entry.Direction));
        Assert.Equal("", JumpCheck.Problem(score));
        return score;
    }

    [Fact]
    public void AfterADaCapo_OnlyTheLastEndingIsPlayed()
    {
        var score = TwoEndings(Direction.JumpDaCapo, 3);

        Assert.Equal("1 2 1 3 4 1 3 4 5", PlayedOrder(score));
    }

    [Fact]
    public void AfterADalSegnoAlFine_OnlyTheLastEndingIsPlayed()
    {
        var score = TwoEndings(Direction.JumpDalSegnoAlFine, 4, (0, Direction.TargetSegno), (3, Direction.TargetFine));

        Assert.Equal("1 2 1 3 4 5 1 3 4", PlayedOrder(score));
    }

    [Fact]
    public void AfterADaCapo_OnlyTheLastOfThreeEndingsIsPlayed()
    {
        var score = TestSongs.FromAlphaTex(
            "\\tempo 120 . \\ro" + OneBarOfFour + "| \\ae 1 \\rc 2" + OneBarOfFour + "| \\ae 2 \\rc 2" + OneBarOfFour + "| \\ae 3" + OneBarOfFour + "|" + OneBarOfFour + "|");
        score.MasterBars[4].AddDirection(Direction.JumpDaCapo);

        Assert.EndsWith(" 5 1 4 5", PlayedOrder(score));
    }

    [Fact]
    public void RepeatsBehindTheJumpBar_KeepBothEndings()
    {
        var score = TestSongs.FromAlphaTex(
            "\\tempo 120 ." + OneBarOfFour + "|" + OneBarOfFour + "| \\ro" + OneBarOfFour + "| \\ae 1 \\rc 2" + OneBarOfFour + "| \\ae 2" + OneBarOfFour + "|");
        score.MasterBars[0].AddDirection(Direction.TargetSegno);
        score.MasterBars[1].AddDirection(Direction.JumpDalSegno);

        // The repeat lies behind the bar of the jump, so it is played with both its endings.
        Assert.Equal("1 2 1 2 3 4 3 5", PlayedOrder(score));
    }

    /// <summary>The program that sounds when each played bar starts.</summary>
    private static List<int> ProgramsOfPlayedBars(Score score)
    {
        byte[] midi = MidiWriter.ToBytes(score, out var played);
        var changes = Dry.MidiFile.Read(new MemoryStream(midi)).GetTimedEvents().Where(timed => timed.Event is Dry.ProgramChangeEvent).ToList();
        return [.. played.Select(bar => (int)((Dry.ProgramChangeEvent)changes.Last(change => change.Time <= bar.StartTick).Event).ProgramNumber)];
    }

    [Fact]
    public void TheSoundOfTheSecondEnding_IsHeardAfterTheDaCapo_AlthoughTheFirstEndingHasIt()
    {
        var score = TwoEndings(Direction.JumpDaCapo, 3);
        int[] programs = [27, 30, 30, 27];
        for (int bar = 0; bar < programs.Length; bar++)
        {
            score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[0].Automations.Add(new Automation { Type = AutomationType.Instrument, Value = programs[bar] });
        }

        Assert.Equal([27, 30, 27, 30, 27, 27, 30, 27, 27], ProgramsOfPlayedBars(score));
    }

    [Fact]
    public void ShortEndings_KeepTheirTimeSignaturesAfterTheDaCapo()
    {
        var score = TestSongs.FromAlphaTex(
            "\\tempo 120 . \\ro" + OneBarOfFour + "| \\ae 1 \\rc 2 \\ts 2 4 :4 1.6 1.6 | \\ae 2 :4 1.6 1.6 | \\ts 4 4" + OneBarOfFour + "|");
        score.MasterBars[3].AddDirection(Direction.JumpDaCapo);

        MidiWriter.ToBytes(score, out var played);

        Assert.Equal([3840, 1920, 3840, 1920, 3840, 3840, 1920, 3840], played.Select(bar => (int)(bar.EndTick - bar.StartTick)));
    }

    [Fact]
    public void AFermataOnTheFirstEnding_DoesNotSlowTheSongAfterTheDaCapo()
    {
        var score = TwoEndings(Direction.JumpDaCapo, 3);
        score.MasterBars[1].AddFermata(2880, new Fermata { Type = FermataType.Medium, Length = 1 });

        var tempos = Dry.MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetTempoMap().GetTempoChanges().ToList();

        // Slowed to half once, on the one time the first ending is played.
        Assert.Single(tempos, change => Math.Round(60000000.0 / change.Value.MicrosecondsPerQuarterNote) == 60);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void TheMidiFile_UnfoldsTheJump_InEveryTrack(string name, string expectedOrder)
    {
        var score = Named(name);

        Assert.Equal(expectedOrder, PlayedOrder(score));
        var notes = Dry.MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetNotes().ToList();
        int playedBars = expectedOrder.Split(' ').Length;
        Assert.Equal(playedBars * NotesPerBar, notes.Count(note => note.Channel != DrumChannel));
        Assert.Equal(playedBars * NotesPerBar, notes.Count(note => note.Channel == DrumChannel));
    }

    [Fact]
    public void TheJumpWindow_CanWriteADsAlCoda_ThatPlaysThroughTheCoda()
    {
        using var screen = new EditorScreen(new EditorSong(Song(), "", SongPlace.New, [], []));
        var tool = EditorTools.Registry.ForAction(EditorAction.Jump)!;
        var typed = new[] { ("2", "None", "Segno"), ("3", "To Coda", "None"), ("4", "D.S. al Coda", "None"), ("5", "None", "Coda") };

        foreach (var (bar, instruction, target) in typed)
        {
            var values = ToolValues.Defaults(tool.Fields).With("bar", bar).With("instruction", instruction).With("target", target);
            var result = tool.Run(screen, values);
            Assert.True(result.Success, result.Message);
        }

        Assert.Equal("1 2 3 4 2 3 5", PlayedOrder(screen.Score));
    }

    private static List<int> WrittenBars(EditorPlayback playback, int track) =>
        [.. playback.PlayedBars().Select(bar => playback.PositionAt(track, bar.StartMilliseconds + 1)!.Bar + 1)];

    [Fact]
    public void TheGuitarNotes_AreInTheUnfoldedOrder_BarByBar()
    {
        var score = Named("DSCoda");

        var frets = Dry.MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetNotes()
            .Where(note => note.Channel != DrumChannel).OrderBy(note => note.Time).Select(note => note.NoteNumber - LowStringPitch).Chunk(NotesPerBar).Select(bar => bar[0]).ToList();

        Assert.Equal([1, 2, 3, 4, 2, 3, 5], frets);
    }

    [Fact]
    public void ThePlayback_FollowsTheJump_AndPlayFromABar_StartsThereAndFollowsTheLaterJumps()
    {
        var score = Named("DS");
        var playback = new EditorPlayback(score);
        Assert.True(playback.TryPrepare(out _, out string problem), problem);

        var order = WrittenBars(playback, 0);

        Assert.Equal([1, 2, 3, 4, 2, 3, 4, 5], order);
        var secondBar = playback.StartsInMilliseconds(0, new PlayPosition(1, 0));
        Assert.Equal(2, secondBar.Count);
        Assert.True(secondBar[0] < secondBar[1]);
        // Starting at bar 3 (its first time) goes on through the D.S. bar, back to the Segno bar and on to the end.
        double start = playback.StartsInMilliseconds(0, new PlayPosition(2, 0))[0];
        var fromHere = playback.PlayedBars().Where(bar => bar.StartMilliseconds >= start - 1).Select(bar => playback.PositionAt(0, bar.StartMilliseconds + 1)!.Bar + 1);
        Assert.Equal([3, 4, 2, 3, 4, 5], fromHere);
    }
}
