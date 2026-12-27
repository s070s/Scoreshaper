using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Validation;

namespace GuitarProWizard.Tests.Editing;

/// <summary>
/// SS-ISS-LENGTH-LONGER and SS-ISS-LENGTH-SHORTER: the owner's rules for a selection that gets longer or shorter note values, through
/// every way (toolbar length button, + and -, H and Shift+H). Longer: notes keep their order, the later music moves on into the next
/// bars (split and tied at a bar line), bars are added at the end (other tracks get empty ones), one undo step. Shorter: each note keeps
/// its start, the freed time becomes rests of valid lengths, notes after the selection do not move, one undo step.
/// </summary>
public class LengthRulesTests
{
    private const int TicksPerWhole = 3840;
    private const string Band = "\\title \"T\" . ";
    private const string Quarters = "0.6 2.6 3.6 5.6 | :4 7.6 7.6 7.6 7.6 |";

    private sealed record Way(string Name, Func<EditorScreen, EditResult> Run);

    /// <summary>Every way that turns a quarter into a half note.</summary>
    private static readonly Way[] LongerWays =
    [
        new("button 1/2", screen => new EditorToolbar(screen).SetLength(Duration.Half)),
        new("minus", screen => PressKey(screen, "OemMinus", false)),
        new("number pad minus", screen => PressKey(screen, "Subtract", false)),
        new("Shift+H", screen => new EditorToolbar(screen).ScaleLengths(longer: true)),
    ];

    /// <summary>Every way that turns a quarter into an eighth note.</summary>
    private static readonly Way[] ShorterWays =
    [
        new("button 1/8", screen => new EditorToolbar(screen).SetLength(Duration.Eighth)),
        new("plus", screen => PressKey(screen, "OemPlus", true)),
        new("number pad plus", screen => PressKey(screen, "Add", false)),
        new("H", screen => new EditorToolbar(screen).ScaleLengths(longer: false)),
    ];

    private static EditResult PressKey(EditorScreen screen, string keyName, bool shift)
    {
        var key = EditorKeys.Find(keyName, false, shift)!;
        return new EditorKeyActions(screen, new EditorToolbar(screen)).Do(key, keyName);
    }

    /// <summary>Opens the song and chooses the beats (bar, beat, voice) of the first track.</summary>
    private static EditorScreen Open(string bars, params (int Bar, int Beat, int Voice)[] places)
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(Band + bars), "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        var items = places.Select(place => new SelectedItem(new BeatPosition(0, 0, place.Bar, place.Voice, place.Beat), null)).ToList();
        screen.Selection.Restore(items, items[0].Position);
        return screen;
    }

    private static string DumpBeat(Beat beat)
    {
        string kind = beat.Notes.Count == 0 ? "r" : "n";
        var notes = beat.Notes.Select(note => $"[{note.String}:{note.Fret}{(note.IsTieDestination ? "T" : "")}{(note.TieOrigin is null ? "" : "<")}{(note.TieDestination is null ? "" : ">")}]");
        return $"{kind}{(int)beat.Duration}{new string('.', (int)beat.Dots)}{string.Concat(notes)}";
    }

    /// <summary>One line per bar and voice of one track: length, rest or note, string, fret and tie marks of every beat.</summary>
    private static List<string> DumpTrack(Score score, int track) =>
        score.Tracks[track].Staves[0].Bars.SelectMany(bar => bar.Voices.Select(voice => $"bar{bar.Index} voice{voice.Index}: {string.Join(' ', voice.Beats.Select(DumpBeat))}")).ToList();

    private static string Bar(Score score, int bar, int voice = 0, int track = 0) => DumpTrack(score, track).Single(line => line.StartsWith($"bar{bar} voice{voice}:", StringComparison.Ordinal));

    /// <summary>The bar and tick inside the bar of every note that starts a sound (not a tie end) of the first voice of a track.</summary>
    private static List<(int Bar, int Start, string Note)> Starts(Score score, int track = 0) =>
        score.Tracks[track].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats)
            .SelectMany(beat => beat.Notes.Where(note => !note.IsTieDestination)
                .Select(note => ((int)beat.Voice.Bar.Index, (int)(beat.AbsolutePlaybackStart - beat.Voice.Bar.MasterBar.Start), $"{note.String}:{note.Fret}")))
            .ToList();

    private static void AssertUndoIsOneStep(EditorScreen screen, Func<List<string>> dump, List<string> before, int barsBefore, string way)
    {
        Assert.True(screen.Undo().Success, way);
        Assert.Equal(before, dump());
        Assert.Equal(barsBefore, screen.Score.MasterBars.Count);
        Assert.Empty(BarRules.FindLengthProblems(screen.Score));
    }

    [Fact]
    public void Longer_OnTheLastBeatOfAFullBar_MovesTheMusicOnTiesTheNoteAndAddsABarAtTheEnd_ByEveryWay()
    {
        foreach (var way in LongerWays)
        {
            var screen = Open(Quarters, (0, 3, 0));
            var before = DumpTrack(screen.Score, 0);

            Assert.True(way.Run(screen).Success, way.Name);

            Assert.Equal("bar0 voice0: n4[1:0] n4[1:2] n4[1:3] n4[1:5>]", Bar(screen.Score, 0));
            Assert.Equal("bar1 voice0: n4[1:5T<] n4[1:7] n4[1:7] n4[1:7]", Bar(screen.Score, 1));
            Assert.Equal("bar2 voice0: n4[1:7] r4 r2", Bar(screen.Score, 2));
            Assert.Equal(3, screen.Score.MasterBars.Count);
            Assert.Empty(BarRules.FindLengthProblems(screen.Score));
            AssertUndoIsOneStep(screen, () => DumpTrack(screen.Score, 0), before, 2, way.Name);
        }
    }

    [Fact]
    public void Longer_OnTheFirstBeat_PushesEveryLaterNoteOneBeatOn_AndKeepsTheirOrder()
    {
        foreach (var way in LongerWays)
        {
            var screen = Open(Quarters, (0, 0, 0));

            Assert.True(way.Run(screen).Success, way.Name);

            Assert.Equal("bar0 voice0: n2[1:0] n4[1:2] n4[1:3]", Bar(screen.Score, 0));
            Assert.Equal("bar1 voice0: n4[1:5] n4[1:7] n4[1:7] n4[1:7]", Bar(screen.Score, 1));
            Assert.Equal("bar2 voice0: n4[1:7] r4 r2", Bar(screen.Score, 2));
        }
    }

    [Fact]
    public void Longer_OnASelectionOverTwoBars_PushesBothBarsOn_AndOneUndoGivesAllBack()
    {
        foreach (var way in LongerWays)
        {
            var screen = Open(Quarters, (0, 3, 0), (1, 0, 0));
            var before = DumpTrack(screen.Score, 0);

            Assert.True(way.Run(screen).Success, way.Name);

            Assert.Equal("bar0 voice0: n4[1:0] n4[1:2] n4[1:3] n4[1:5>]", Bar(screen.Score, 0));
            Assert.Equal("bar1 voice0: n4[1:5T<] n2[1:7] n4[1:7]", Bar(screen.Score, 1));
            Assert.Equal("bar2 voice0: n4[1:7] n4[1:7] r2", Bar(screen.Score, 2));
            Assert.Empty(BarRules.FindLengthProblems(screen.Score));
            AssertUndoIsOneStep(screen, () => DumpTrack(screen.Score, 0), before, 2, way.Name);
        }
    }

    [Fact]
    public void Longer_InASongOfTwoTracks_AddsEmptyBarsToTheOtherTrack_AndMovesNothingElseInIt()
    {
        const string song = "\\track \"A\" :4 0.6 2.6 3.6 5.6 | 7.6 7.6 7.6 7.6 | \\track \"B\" :4 0.5 2.5 3.5 5.5 | 7.5 7.5 7.5 7.5 |";
        foreach (var way in LongerWays)
        {
            var screen = Open(song, (0, 3, 0));
            var otherBefore = DumpTrack(screen.Score, 1);
            var before = DumpTrack(screen.Score, 0).Concat(otherBefore).ToList();

            Assert.True(way.Run(screen).Success, way.Name);

            var other = DumpTrack(screen.Score, 1);
            Assert.Equal(3, screen.Score.Tracks[1].Staves[0].Bars.Count);
            Assert.Equal(otherBefore, other.Take(2));
            Assert.DoesNotContain("[", other[2]);
            Assert.Equal("bar2 voice0: n4[1:7] r4 r2", Bar(screen.Score, 2, track: 0));
            Assert.Empty(BarRules.FindLengthProblems(screen.Score));
            AssertUndoIsOneStep(screen, () => DumpTrack(screen.Score, 0).Concat(DumpTrack(screen.Score, 1)).ToList(), before, 2, way.Name);
        }
    }

    [Fact]
    public void Longer_OnOneVoice_MovesOnlyThatVoice()
    {
        const string song = "0.6 2.6 3.6 5.6 | :4 7.6 7.6 7.6 7.6 | \\voice :1 9.5 | :1 8.5 |";
        foreach (var way in LongerWays)
        {
            var screen = Open(song, (0, 3, 0));
            var voiceBefore = new[] { Bar(screen.Score, 0, 1), Bar(screen.Score, 1, 1) };

            Assert.True(way.Run(screen).Success, way.Name);

            Assert.Equal("bar1 voice0: n4[1:5T<] n4[1:7] n4[1:7] n4[1:7]", Bar(screen.Score, 1));
            Assert.Equal(voiceBefore, new[] { Bar(screen.Score, 0, 1), Bar(screen.Score, 1, 1) });
            Assert.DoesNotContain("[", Bar(screen.Score, 2, 1));
            Assert.Empty(BarRules.FindLengthProblems(screen.Score));
        }
    }

    [Fact]
    public void Longer_OnTheLastBarOfTheSong_AddsABarForTheNoteThatDoesNotFit()
    {
        foreach (var way in LongerWays)
        {
            var screen = Open("0.6 2.6 3.6 5.6 |", (0, 3, 0));

            Assert.True(way.Run(screen).Success, way.Name);

            Assert.Equal(2, screen.Score.MasterBars.Count);
            Assert.Equal("bar0 voice0: n4[1:0] n4[1:2] n4[1:3] n4[1:5>]", Bar(screen.Score, 0));
            Assert.Equal("bar1 voice0: n4[1:5T<] r4 r2", Bar(screen.Score, 1));
            AssertUndoIsOneStep(screen, () => DumpTrack(screen.Score, 0), ["bar0 voice0: n4[1:0] n4[1:2] n4[1:3] n4[1:5]"], 1, way.Name);
        }
    }

    [Fact]
    public void Longer_OnARestThatDoesNotFit_StaysRefused_AndTheSongStaysAsItWas()
    {
        foreach (var way in LongerWays)
        {
            var screen = Open("0.6 2.6 3.6 r | :4 7.6 7.6 7.6 7.6 |", (0, 3, 0));
            var before = DumpTrack(screen.Score, 0);

            var result = way.Run(screen);

            Assert.False(result.Success, way.Name);
            Assert.Equal(before, DumpTrack(screen.Score, 0));
        }
    }

    [Fact]
    public void Shorter_OnAllFourQuartersOfABar_KeepsEachStart_AndLeavesARestAfterEach_ByEveryWay()
    {
        foreach (var way in ShorterWays)
        {
            var screen = Open(Quarters, (0, 0, 0), (0, 1, 0), (0, 2, 0), (0, 3, 0));
            var before = DumpTrack(screen.Score, 0);
            var startsBefore = Starts(screen.Score);

            Assert.True(way.Run(screen).Success, way.Name);

            Assert.Equal("bar0 voice0: n8[1:0] r8 n8[1:2] r8 n8[1:3] r8 n8[1:5] r8", Bar(screen.Score, 0));
            Assert.Equal(startsBefore, Starts(screen.Score));
            Assert.Equal(2, screen.Score.MasterBars.Count);
            AssertUndoIsOneStep(screen, () => DumpTrack(screen.Score, 0), before, 2, way.Name);
        }
    }

    [Fact]
    public void Shorter_OnOneNote_DoesNotMoveTheNotesAfterIt_NotEvenInTheNextBars()
    {
        foreach (var way in ShorterWays)
        {
            var screen = Open(Quarters, (0, 1, 0));
            var startsBefore = Starts(screen.Score);

            Assert.True(way.Run(screen).Success, way.Name);

            Assert.Equal("bar0 voice0: n4[1:0] n8[1:2] r8 n4[1:3] n4[1:5]", Bar(screen.Score, 0));
            Assert.Equal(startsBefore, Starts(screen.Score));
            Assert.Equal("bar1 voice0: n4[1:7] n4[1:7] n4[1:7] n4[1:7]", Bar(screen.Score, 1));
        }
    }

    [Fact]
    public void Shorter_OnASelectionOverTwoBars_KeepsEveryStart_AndAddsNoBar()
    {
        foreach (var way in ShorterWays)
        {
            var screen = Open(Quarters, (0, 3, 0), (1, 0, 0));
            var before = DumpTrack(screen.Score, 0);
            var startsBefore = Starts(screen.Score);

            Assert.True(way.Run(screen).Success, way.Name);

            Assert.Equal("bar0 voice0: n4[1:0] n4[1:2] n4[1:3] n8[1:5] r8", Bar(screen.Score, 0));
            Assert.Equal("bar1 voice0: n8[1:7] r8 n4[1:7] n4[1:7] n4[1:7]", Bar(screen.Score, 1));
            Assert.Equal(startsBefore, Starts(screen.Score));
            Assert.Equal(2, screen.Score.MasterBars.Count);
            Assert.Empty(BarRules.FindLengthProblems(screen.Score));
            AssertUndoIsOneStep(screen, () => DumpTrack(screen.Score, 0), before, 2, way.Name);
        }
    }

    [Fact]
    public void Shorter_InASongOfTwoTracks_ChangesNothingInTheOtherTrack()
    {
        const string song = "\\track \"A\" :4 0.6 2.6 3.6 5.6 | 7.6 7.6 7.6 7.6 | \\track \"B\" :4 0.5 2.5 3.5 5.5 | 7.5 7.5 7.5 7.5 |";
        foreach (var way in ShorterWays)
        {
            var screen = Open(song, (0, 1, 0));
            var otherBefore = DumpTrack(screen.Score, 1);

            Assert.True(way.Run(screen).Success, way.Name);

            Assert.Equal(otherBefore, DumpTrack(screen.Score, 1));
            Assert.Equal("bar0 voice0: n4[1:0] n8[1:2] r8 n4[1:3] n4[1:5]", Bar(screen.Score, 0));
        }
    }

    [Fact]
    public void Shorter_OnOneVoice_ChangesOnlyThatVoice()
    {
        const string song = "0.6 2.6 3.6 5.6 | :4 7.6 7.6 7.6 7.6 | \\voice :1 9.5 | :1 8.5 |";
        foreach (var way in ShorterWays)
        {
            var screen = Open(song, (0, 3, 0));
            var voiceBefore = new[] { Bar(screen.Score, 0, 1), Bar(screen.Score, 1, 1) };

            Assert.True(way.Run(screen).Success, way.Name);

            Assert.Equal("bar0 voice0: n4[1:0] n4[1:2] n4[1:3] n8[1:5] r8", Bar(screen.Score, 0));
            Assert.Equal(voiceBefore, new[] { Bar(screen.Score, 0, 1), Bar(screen.Score, 1, 1) });
        }
    }

    [Fact]
    public void Shorter_OnTheLastBarOfTheSong_LeavesTheRestInThatBar_AndAddsNoBar()
    {
        foreach (var way in ShorterWays)
        {
            var screen = Open(Quarters, (1, 3, 0));

            Assert.True(way.Run(screen).Success, way.Name);

            Assert.Equal("bar1 voice0: n4[1:7] n4[1:7] n4[1:7] n8[1:7] r8", Bar(screen.Score, 1));
            Assert.Equal(2, screen.Score.MasterBars.Count);
        }
    }

    [Fact]
    public void Shorter_OnAWholeNote_FillsTheFreedTimeWithRestsOfValidLengths_AndTheNextNoteStays()
    {
        var screen = Open("0.6.1 | :4 7.6 7.6 7.6 7.6 |", (0, 0, 0));

        Assert.True(new EditorToolbar(screen).SetLength(Duration.Sixteenth).Success);

        var beats = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        Assert.Equal(Duration.Sixteenth, beats[0].Duration);
        Assert.True(beats.Skip(1).All(beat => beat.Notes.Count == 0 && beat.Dots <= 2 && (int)beat.Duration >= 1));
        Assert.Equal(TicksPerWhole, beats.Sum(beat => RhythmTicks(beat)));
        Assert.Equal("bar1 voice0: n4[1:7] n4[1:7] n4[1:7] n4[1:7]", Bar(screen.Score, 1));
        Assert.Empty(BarRules.FindLengthProblems(screen.Score));
    }

    private static int RhythmTicks(Beat beat)
    {
        int plain = TicksPerWhole / (int)beat.Duration;
        return plain * 2 - plain / (1 << (int)beat.Dots);
    }
}
