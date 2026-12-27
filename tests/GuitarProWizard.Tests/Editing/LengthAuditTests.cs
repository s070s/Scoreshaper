using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Validation;

namespace GuitarProWizard.Tests.Editing;

/// <summary>
/// SS-ISS-LENGTH-AUDIT: every way of changing the length of a selection (toolbar length buttons, + and - on the main keys and the
/// number pad, H and Shift+H, Change durations) on one note, a run, chords, across a bar line, ties, tuplets, dots, rests, voices
/// and empty space. No note may be lost or duplicated, no tie or tuplet broken, and undo and redo must give the song back exactly.
/// Where the time goes (a longer note pushing the music on, a shorter note leaving rests) is only recorded here, as it is today.
/// </summary>
public class LengthAuditTests
{
    private const string Band = "\\title \"T\" . ";
    private const string NextBar = " | :4 7.6 7.6 7.6 7.6 |";

    private sealed record Way(string Name, bool Shortens, Func<EditorScreen, EditResult> Run);

    /// <summary>A song and the beats chosen in it (bar, beat, voice); no beat chosen means the cursor's beat. A tied origin lets go of its tie when it gets shorter.</summary>
    private sealed record Case(string Bars, (int Bar, int Beat, int Voice)[] Places, bool TiedOrigin = false, bool EmptyBeatMade = false);

    private static readonly Way[] Ways =
    [
        new("button 1/8", true, screen => new EditorToolbar(screen).SetLength(Duration.Eighth)),
        new("button 1/2", false, screen => new EditorToolbar(screen).SetLength(Duration.Half)),
        new("button 1/16", true, screen => new EditorToolbar(screen).SetLength(Duration.Sixteenth)),
        new("button 1/4", false, screen => new EditorToolbar(screen).SetLength(Duration.Quarter)),
        new("plus", true, screen => PressKey(screen, "OemPlus", true)),
        new("minus", false, screen => PressKey(screen, "OemMinus", false)),
        new("number pad plus", true, screen => PressKey(screen, "Add", false)),
        new("number pad minus", false, screen => PressKey(screen, "Subtract", false)),
        new("H", true, screen => new EditorToolbar(screen).ScaleLengths(longer: false)),
        new("Shift+H", false, screen => new EditorToolbar(screen).ScaleLengths(longer: true)),
    ];

    private static readonly Case[] Cases =
    [
        // One note, a full bar, a run, across the bar line.
        new("0.6.4 r.4 r.4 r.4 |", [(0, 0, 0)]),
        new("0.6 2.6 3.6 5.6" + NextBar, [(0, 3, 0)]),
        new("0.6 2.6 3.6 5.6" + NextBar, [(0, 0, 0), (0, 1, 0), (0, 2, 0), (0, 3, 0)]),
        new("0.6 2.6 3.6 5.6" + NextBar, [(0, 3, 0), (1, 0, 0)]),
        new("0.6.16 2.6.16 3.6.16 5.6.16 7.6.16 7.6.16 7.6.16 7.6.16 r.2 |", [(0, 0, 0), (0, 1, 0), (0, 2, 0), (0, 3, 0)]),
        new("0.6.4 2.6.4 3.6.4 5.6.4 |", [(0, 0, 0), (0, 1, 0), (0, 2, 0), (0, 3, 0)]),
        // Chords.
        new("(0.6 2.5).4 3.6 r.2" + NextBar, [(0, 0, 0)]),
        new("(0.6 2.5).8 (3.6 2.5).8 r.4 r.2 |", [(0, 0, 0), (0, 1, 0)]),
        // Ties: inside a bar, over the bar line, a chord tied over the bar line.
        new("0.6.4 3.6.4 -.6.4 5.6.4" + NextBar, [(0, 1, 0)], TiedOrigin: true),
        new("0.6.4 3.6.4 -.6.4 5.6.4" + NextBar, [(0, 2, 0)]),
        new("0.6.4 3.6.4 -.6.4 5.6.4" + NextBar, [(0, 1, 0), (0, 2, 0)], TiedOrigin: true),
        new("0.6.4 2.6.4 3.6.4 5.6.4 | :4 -.6 7.6 7.6 7.6 |", [(0, 3, 0)], TiedOrigin: true),
        new("0.6.4 2.6.4 3.6.4 5.6.4 | :4 -.6 7.6 7.6 7.6 |", [(1, 0, 0)]),
        new("0.6.4 2.6.4 3.6.4 5.6.4 | :4 -.6 7.6 7.6 7.6 |", [(0, 3, 0), (1, 0, 0)], TiedOrigin: true),
        new("0.6.4 2.6.4 3.6.4 (7.6 2.5).4 | :4 (-.6 -.5) 7.6 7.6 7.6 |", [(0, 3, 0)], TiedOrigin: true),
        // Dots.
        new("0.6.4 5.6.2{d}" + NextBar, [(0, 1, 0)]),
        new("0.6.4{d} 3.6.8 5.6.4 r.4" + NextBar, [(0, 0, 0)]),
        new("0.6.4 3.6.4{d} 5.6.8 r.4" + NextBar, [(0, 1, 0)]),
        // Tuplets: the beats of a tuplet are refused; a note beside one changes.
        new("0.6.8{tu 3} 2.6.8{tu 3} 3.6.8{tu 3} r.2 r.4" + NextBar, [(0, 0, 0)]),
        new("0.6.8{tu 3} 2.6.8{tu 3} 3.6.8{tu 3} 5.6.4 r.2" + NextBar, [(0, 3, 0)]),
        new("0.6.8{tu 3} 2.6.8{tu 3} 3.6.8{tu 3} 5.6.4 r.2" + NextBar, [(0, 0, 0), (0, 1, 0), (0, 2, 0)]),
        // Rests.
        new("0.6.4 r.4 2.6.4 r.4" + NextBar, [(0, 1, 0)]),
        new("0.6.4 r.4 r.4 2.6.4" + NextBar, [(0, 1, 0), (0, 2, 0)]),
        // Several voices.
        new("0.6 2.6 3.6 5.6 | :4 7.6 7.6 7.6 7.6 | \\voice :1 9.5 | 9.5 |", [(0, 0, 0), (0, 0, 1)]),
        new("0.6 2.6 3.6 5.6 | :4 7.6 7.6 7.6 7.6 | \\voice :2 9.5 9.5 | :1 9.5 |", [(0, 2, 0), (0, 1, 1)]),
        // Empty space (a deleted rest), a rest chosen in it, a run over it; nothing chosen (the cursor's beat).
        new("0.6.4 r.4 2.6.4 3.6.4 |", [(0, 0, 0)], EmptyBeatMade: true),
        new("0.6.4 r.4 2.6.4 3.6.4 |", [(0, 1, 0)], EmptyBeatMade: true),
        new("0.6.4 r.4 2.6.4 3.6.4 |", [(0, 0, 0), (0, 1, 0), (0, 2, 0)], EmptyBeatMade: true),
        new("0.6.4 r.4 r.4 3.6.4 |", [(0, 2, 0)], EmptyBeatMade: true),
        new("0.6.4 2.6.4 3.6.4 5.6.4" + NextBar, []),
        new("r.4 0.6.4 3.6.4 5.6.4" + NextBar, []),
    ];

    private static EditResult PressKey(EditorScreen screen, string keyName, bool shift)
    {
        var key = EditorKeys.Find(keyName, false, shift)!;
        return new EditorKeyActions(screen, new EditorToolbar(screen)).Do(key, keyName);
    }

    private static EditorScreen Open(Case audited)
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(Band + audited.Bars), "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        if (audited.EmptyBeatMade)
        {
            var rest = new SelectedItem(new BeatPosition(0, 0, 0, 0, 1), null);
            Assert.True(new DeleteSelectionCommand([rest]).Apply(screen.Score).Success);
        }

        if (audited.Places.Length > 0)
        {
            var items = audited.Places.Select(place => new SelectedItem(new BeatPosition(0, 0, place.Bar, place.Voice, place.Beat), null)).ToList();
            screen.Selection.Restore(items, items[0].Position);
        }

        return screen;
    }

    /// <summary>Every beat and note of the song as one text: length, dots, tuplet, rest or empty, string, fret and both ends of every tie.</summary>
    private static string Dump(Score score)
    {
        var lines = new List<string>();
        foreach (var bar in score.Tracks.SelectMany(track => track.Staves).SelectMany(staff => staff.Bars))
        {
            foreach (var voice in bar.Voices)
            {
                lines.Add($"bar{bar.Index} voice{voice.Index}: {string.Join(' ', voice.Beats.Select(DumpBeat))}");
            }
        }

        return string.Join('\n', lines);
    }

    private static string DumpBeat(Beat beat)
    {
        string kind = beat.IsEmpty ? "E" : beat.Notes.Count == 0 ? "r" : "n";
        string dots = new('.', (int)beat.Dots);
        string tuplet = beat.TupletNumerator > 1 || beat.TupletDenominator > 1 ? $"t{beat.TupletNumerator}/{beat.TupletDenominator}" : "";
        var notes = beat.Notes.Select(note => $"[{note.String}:{note.Fret}{(note.IsTieDestination ? "T" : "")}{(note.TieOrigin is null ? "" : "<")}{(note.TieDestination is null ? "" : ">")}]");
        return $"{kind}{(int)beat.Duration}{dots}{tuplet}{string.Concat(notes)}";
    }

    /// <summary>The notes that start a sound (not a tie end) of each voice, in order: a note lost or played twice shows here.</summary>
    private static List<string> Attacks(Score score) =>
        score.Tracks.SelectMany(track => track.Staves).SelectMany(staff => staff.Bars).SelectMany(bar => bar.Voices)
            .GroupBy(voice => (Track: voice.Bar.Staff.Track.Index, Staff: voice.Bar.Staff.Index, Voice: voice.Index))
            .Select(group => $"voice{group.Key.Voice}: " + string.Join(' ', group.SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes)
                .Where(note => !note.IsTieDestination).Select(note => $"{note.String}:{note.Fret}"))).ToList();

    private static string Label(Way way, Case audited) => $"{way.Name} on '{audited.Bars}' at {string.Join(',', audited.Places)}";

    /// <summary>Runs one way on one case; the problems found, each with its way and case (none when the change or refusal is clean).</summary>
    private static List<string> Audit(Way way, Case audited)
    {
        var screen = Open(audited);
        var score = screen.Score;
        string dumpBefore = Dump(score);
        var savedBefore = EditTestHelper.SavedContent(score);
        var attacksBefore = Attacks(score);
        var problems = new List<string>();

        var result = way.Run(screen);

        // The length that is there already is no step.
        if (!result.Success || screen.History.UndoSteps == 0)
        {
            if (Dump(score) != dumpBefore || !EditTestHelper.SavedContent(score).SequenceEqual(savedBefore))
            {
                problems.Add($"{Label(way, audited)}: refused ({result.Message}) but the song changed");
            }

            return problems;
        }

        string dumpAfter = Dump(score);
        var savedAfter = EditTestHelper.SavedContent(score);
        if (BarRules.FindLengthProblems(score).Count > 0)
        {
            problems.Add($"{Label(way, audited)}: a bar no longer adds up");
        }

        var content = new ExpectedContent(score.MasterBars.Count, score.Tracks.Count, ScoreFacts.CountNotes(score));
        string saveProblem = OutputValidator.CheckGuitarPro(GuitarProWriter.ToBytes(score), content, out _);
        if (saveProblem.Length > 0)
        {
            problems.Add($"{Label(way, audited)}: the song does not save ({saveProblem})");
        }

        bool mayRestrike = way.Shortens && audited.TiedOrigin;
        if (!mayRestrike && !attacksBefore.SequenceEqual(Attacks(score)))
        {
            problems.Add($"{Label(way, audited)}: notes lost or played twice: {string.Join(" / ", attacksBefore)} became {string.Join(" / ", Attacks(score))}");
        }

        Assert.True(screen.Undo().Success);
        if (Dump(score) != dumpBefore || !EditTestHelper.SavedContent(score).SequenceEqual(savedBefore))
        {
            problems.Add($"{Label(way, audited)}: undo does not give the song back");
        }

        Assert.True(screen.Redo().Success);
        if (Dump(score) != dumpAfter || !EditTestHelper.SavedContent(score).SequenceEqual(savedAfter))
        {
            problems.Add($"{Label(way, audited)}: redo does not repeat the change");
        }

        return problems;
    }

    [Fact]
    public void EveryWay_OnEveryCase_LosesNoNote_BreaksNoBar_AndUndoAndRedoAreExact()
    {
        var problems = Cases.SelectMany(audited => Ways.SelectMany(way => Audit(way, audited))).ToList();

        Assert.Empty(problems);
    }

    [Fact]
    public void ANoteThatGetsLongerOrStaysTheSame_KeepsItsTieToTheNextNote()
    {
        foreach (var way in Ways.Where(way => !way.Shortens))
        {
            var screen = Open(new Case("0.6.4 3.6.4 -.6.4 5.6.4" + NextBar, [(0, 1, 0)]));
            var result = way.Run(screen);
            Assert.True(result.Success || result.Message == SetLengthCommand.SameLength, way.Name);
            var origin = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[1].Notes[0];
            Assert.NotNull(origin.TieDestination);
            Assert.True(origin.TieDestination.IsTieDestination, way.Name);
        }
    }

    [Fact]
    public void ATiedNoteThatGetsLongerOrShorter_KeepsTheTieIntoIt()
    {
        foreach (var way in Ways)
        {
            var screen = Open(new Case("0.6.4 3.6.4 -.6.4 5.6.4" + NextBar, [(0, 2, 0)]));
            var result = way.Run(screen);
            Assert.True(result.Success || result.Message == SetLengthCommand.SameLength, way.Name);
            var tied = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[2].Notes[0];
            Assert.True(tied.IsTieDestination, way.Name);
            Assert.NotNull(tied.TieOrigin);
        }
    }

    [Fact]
    public void ANoteThatGetsShorter_LetsGoOfTheNextNote_BecauseARestNowSeparatesThem()
    {
        var screen = Open(new Case("0.6.4 3.6.4 -.6.4 5.6.4" + NextBar, [(0, 1, 0)]));

        Assert.True(new EditorToolbar(screen).SetLength(Duration.Eighth).Success);

        Assert.Equal("bar0 voice0: n4[1:0] n8[1:3] r8 n4[1:3] n4[1:5]", Dump(screen.Score).Split('\n')[0]);
    }

    [Fact]
    public void LongerOnAFullBar_PushesTheLastNoteOverTheBarLine_AsATiedNote_AndAddsABar()
    {
        var screen = Open(new Case("0.6 2.6 3.6 5.6" + NextBar, [(0, 3, 0)]));

        Assert.True(new EditorToolbar(screen).SetLength(Duration.Half).Success);

        Assert.Equal("bar0 voice0: n4[1:0] n4[1:2] n4[1:3] n4[1:5>]\nbar1 voice0: n4[1:5T<] n4[1:7] n4[1:7] n4[1:7]\nbar2 voice0: n4[1:7] r4 r2", Dump(screen.Score));
    }

    [Fact]
    public void ShorterOnAFullBar_KeepsEachNotesStart_AndLeavesARestAfterEach()
    {
        var screen = Open(new Case("0.6 2.6 3.6 5.6" + NextBar, [(0, 0, 0), (0, 1, 0), (0, 2, 0), (0, 3, 0)]));

        Assert.True(new EditorToolbar(screen).SetLength(Duration.Sixteenth).Success);

        Assert.Equal("bar0 voice0: n16[1:0] r8. n16[1:2] r8. n16[1:3] r8. n16[1:5] r8.", Dump(screen.Score).Split('\n')[0]);
    }

    [Fact]
    public void ABeatOfATuplet_IsRefusedByEveryWay_AndTheSongStaysAsItWas()
    {
        var tuplet = new Case("0.6.8{tu 3} 2.6.8{tu 3} 3.6.8{tu 3} 5.6.4 r.2" + NextBar, [(0, 0, 0), (0, 1, 0), (0, 2, 0)]);

        foreach (var way in Ways)
        {
            var screen = Open(tuplet);
            string before = Dump(screen.Score);

            var result = way.Run(screen);

            Assert.False(result.Success, way.Name);
            Assert.Equal(
                "Skipped 3 beats of a tuplet: bar 1, beat 1. Take the tuplet off first to change these lengths (the tuplet button again).",
                result.Message);
            Assert.Equal(before, Dump(screen.Score));
        }
    }

    [Fact]
    public void TheNumberPadDigits_TypeFrets_AndOnlyPlusAndMinusChangeLengths()
    {
        Assert.Equal(EditorAction.Fret, EditorKeys.Find("NumPad4", false, false)?.Action);
        Assert.Equal(EditorAction.LongerNote, EditorKeys.Find("Subtract", false, false)?.Action);
        Assert.Equal(EditorAction.ShorterNote, EditorKeys.Find("Add", false, false)?.Action);
    }

    [Fact]
    public void ChangeDurations_OnEveryCase_ChangesOnlyTheSoundLength_AndUndoAndRedoAreExact()
    {
        var problems = new List<string>();
        foreach (var audited in Cases.Where(audited => audited.Places.Length > 0))
        {
            var score = Open(audited).Score;
            string dumpBefore = Dump(score);
            var savedBefore = EditTestHelper.SavedContent(score);
            var items = audited.Places.Select(place => new SelectedItem(new BeatPosition(0, 0, place.Bar, place.Voice, place.Beat), null)).ToList();
            var history = new EditHistory(score);

            var result = history.Do(new ChangeDurationCommand(items, false, 240, true));

            if (Dump(score) != dumpBefore)
            {
                problems.Add($"'{audited.Bars}': the written notes changed");
            }

            if (!result.Success)
            {
                if (!EditTestHelper.SavedContent(score).SequenceEqual(savedBefore))
                {
                    problems.Add($"'{audited.Bars}': refused ({result.Message}) but the song changed");
                }

                continue;
            }

            var savedAfter = EditTestHelper.SavedContent(score);
            history.Undo();
            if (!EditTestHelper.SavedContent(score).SequenceEqual(savedBefore))
            {
                problems.Add($"'{audited.Bars}': undo does not give the song back");
            }

            history.Redo();
            if (!EditTestHelper.SavedContent(score).SequenceEqual(savedAfter))
            {
                problems.Add($"'{audited.Bars}': redo does not repeat the change");
            }
        }

        Assert.Empty(problems);
    }
}
