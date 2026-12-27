using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Which notes the technique marks and the roll's tools work on: every selected note for the marks, the active voice for the roll's tools.</summary>
public sealed class MarkToolPickingTests
{
    private const string Title = "\\title \"Pick\" . ";

    // Two voices on track A, one on track B; the first bar of each starts with two notes in a row on one string.
    private const string TwoVoicesTwoTracks =
        Title + "\\track \"A\" :4 5.5 7.5 r r | r.1 | \\voice :4 3.4 5.4 r r | r.1 | \\track \"B\" :4 5.5 7.5 r r | r.1 |";

    private const string GuitarAndDrums = Title + "\\track \"A\" :4 5.5 r r r | \\track \"D\" \\instrument percussion :4 36 r r r |";
    private const string Drums = Title + "\\track \"D\" \\instrument percussion :4 36 r r r |";
    private const string TiedNote = Title + "\\track \"A\" :4 5.5 -.5 7.5 r |";

    private static EditorScreen Open(string alphaTex) =>
        new(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], []));

    private static EditResult Run(EditorScreen screen, string toolId)
    {
        var tool = EditorTools.Registry.ForId(toolId)!;
        return tool.Run(screen, ToolValues.Defaults(tool.Fields));
    }

    private static Note NoteAt(EditorScreen screen, int track, int voice, int beat) =>
        screen.Score.Tracks[track].Staves[0].Bars[0].Voices[voice].Beats[beat].Notes[0];

    private static bool Has(Note note, string toolId) => toolId switch
    {
        "hammer-pull-off" => note.IsHammerPullOrigin,
        "palm-mute" => note.IsPalmMute,
        "let-ring" => note.IsLetRing,
        "dead-note" => note.IsDead,
        "ghost-note" => note.IsGhost,
        "natural-harmonic" or "other-harmonics" => note.HarmonicType != HarmonicType.None,
        "roll-tapping" => note.Beat.Tap,
        "pick-stroke" => note.Beat.PickStroke != PickStroke.None,
        "slap-and-pop" => note.Beat.Slap,
        "roll-tremolo-picking" => note.Beat.TremoloPicking is not null,
        _ => NotePerformances.Get(note)?.Wheel.Count > 0,
    };

    [Theory]
    [InlineData("hammer-pull-off")]
    [InlineData("palm-mute")]
    [InlineData("let-ring")]
    [InlineData("dead-note")]
    [InlineData("ghost-note")]
    [InlineData("natural-harmonic")]
    [InlineData("other-harmonics")]
    [InlineData("roll-tapping")]
    [InlineData("pick-stroke")]
    [InlineData("slap-and-pop")]
    [InlineData("roll-tremolo-picking")]
    [InlineData("vibrato-settings")]
    public void AMarkTool_MarksEverySelectedVoiceAndTrack_AsOneUndoStep(string toolId)
    {
        var screen = Open(TwoVoicesTwoTracks);
        screen.Selection.SelectBars(screen.Score, 0, 1, 0, 0);
        var saved = EditTestHelper.SavedContent(screen.Score);

        var result = Run(screen, toolId);

        Assert.True(result.Success, result.Message);
        Assert.True(Has(NoteAt(screen, 0, 0, 0), toolId), "voice 1");
        Assert.True(Has(NoteAt(screen, 0, 1, 0), toolId), "voice 2");
        Assert.True(Has(NoteAt(screen, 1, 0, 0), toolId), "second track");
        // The last note of a run on one string takes no hammer-on.
        Assert.Equal(toolId != "hammer-pull-off", Has(NoteAt(screen, 0, 1, 1), toolId));
        Assert.Equal(1, screen.History.UndoSteps);
        screen.Undo();
        Assert.Equal(saved, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void PalmMute_OnOneSelectedNoteOfVoiceTwo_MarksItAndLeavesVoiceOne()
    {
        var screen = Open(TwoVoicesTwoTracks);
        screen.Selection.SelectNote(NoteAt(screen, 0, 1, 0));

        var result = Run(screen, "palm-mute");

        Assert.True(result.Success, result.Message);
        Assert.True(NoteAt(screen, 0, 1, 0).IsPalmMute);
        Assert.False(NoteAt(screen, 0, 0, 0).IsPalmMute);
    }

    [Fact]
    public void PalmMute_OnTheSecondPieceOfATie_MarksTheFirstNoteOfTheTie()
    {
        var screen = Open(TiedNote);
        screen.Selection.SelectNote(NoteAt(screen, 0, 0, 1));

        var result = Run(screen, "palm-mute");

        Assert.True(result.Success, result.Message);
        Assert.True(NoteAt(screen, 0, 0, 0).IsPalmMute);
    }

    [Fact]
    public void HammerOn_OnATiedNote_WorksFromTheLastPieceOfTheTie()
    {
        var screen = Open(TiedNote);
        screen.Selection.SelectNote(NoteAt(screen, 0, 0, 0));

        var result = Run(screen, "hammer-pull-off");

        Assert.True(result.Success, result.Message);
        Assert.True(NoteAt(screen, 0, 0, 1).IsHammerPullOrigin);
    }

    [Fact]
    public void PalmMute_WithGuitarAndDrumsSelected_MarksTheGuitarAndNamesTheDrums()
    {
        var screen = Open(GuitarAndDrums);
        screen.Selection.SelectBars(screen.Score, 0, 1, 0, 0);

        var result = Run(screen, "palm-mute");

        Assert.True(result.Success, result.Message);
        Assert.True(NoteAt(screen, 0, 0, 0).IsPalmMute);
        Assert.Contains("on a drum track", result.Message);
    }

    [Theory]
    [InlineData("palm-mute")]
    [InlineData("roll-tremolo-picking")]
    public void AGuitarMark_WithOnlyDrumsSelected_IsRefused(string toolId)
    {
        var screen = Open(Drums);
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);

        var result = Run(screen, toolId);

        Assert.False(result.Success);
        Assert.Equal(RollMarkTools.DrumRefusal, result.Message);
    }

    [Theory]
    [InlineData("duplicate-after")]
    [InlineData("set-pitch")]
    [InlineData("set-length")]
    [InlineData("change-string-up")]
    [InlineData("set-fret")]
    [InlineData("chop-notes")]
    public void ARollTool_WithVoiceTwoActive_ChangesVoiceTwoOnly(string toolId)
    {
        var screen = Open(Title + "\\track \"A\" :4 5.5 r r r | r.1 | \\voice :4 8.4 r r r | r.1 |");
        Assert.True(screen.Cursor.SetVoice(2).Success);
        screen.Selection.SelectNote(NoteAt(screen, 0, 1, 0));
        var saved = EditTestHelper.SavedContent(screen.Score);
        var voiceOne = VoiceFacts(screen, 0);
        var voiceTwo = VoiceFacts(screen, 1);

        var result = Run(screen, toolId);

        Assert.True(result.Success, result.Message);
        Assert.Equal(voiceOne, VoiceFacts(screen, 0));
        Assert.NotEqual(voiceTwo, VoiceFacts(screen, 1));
        screen.Undo();
        Assert.Equal(saved, EditTestHelper.SavedContent(screen.Score));
    }

    private static string VoiceFacts(EditorScreen screen, int voice) =>
        string.Join(" ", screen.Score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[voice].Beats).Select(beat =>
            $"{beat.Duration}:{string.Join(",", beat.Notes.Select(note => $"{note.Fret}.{note.String}"))}"));
    // A chord of one held note (string 6 as alphaTex counts) and one struck note after a single note that is tied into it.
    private const string HeldAndStruck = Title + "\\track \"A\" :4 5.5 (-.5 7.4) r r |";

    [Theory]
    [InlineData("roll-tapping", "", "", "")]
    [InlineData("slap-and-pop", "type", "Slap", "No slap or pop")]
    [InlineData("slap-and-pop", "type", "Pop", "No slap or pop")]
    [InlineData("pick-stroke", "type", "Down stroke", "No pick stroke")]
    [InlineData("roll-tremolo-picking", "speed", "1/16", "No tremolo picking")]
    public void AMarkOfTheBeat_OnAHeldNote_GoesOnItsOwnBeat_AndComesOffAgain(string toolId, string key, string on, string off)
    {
        AssertBeatMarkOnTheSecondBeat(toolId, key, on, off, selectsTheWholeBeat: false);
        AssertBeatMarkOnTheSecondBeat(toolId, key, on, off, selectsTheWholeBeat: true);
    }

    private static void AssertBeatMarkOnTheSecondBeat(string toolId, string key, string on, string off, bool selectsTheWholeBeat)
    {
        var screen = Open(HeldAndStruck);
        var beats = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        var held = beats[1].Notes.Single(note => note.IsTieDestination);
        if (selectsTheWholeBeat)
        {
            screen.Selection.SelectBeat(beats[1]);
        }
        else
        {
            screen.Selection.SelectNote(held);
        }

        var saved = EditTestHelper.SavedContent(screen.Score);
        var tool = EditorTools.Registry.ForId(toolId)!;
        ToolValues Chosen(string words) => new(new Dictionary<string, string> { [key] = words });

        var set = tool.Run(screen, Chosen(on));

        Assert.True(set.Success, set.Message);
        Assert.True(HasBeatMark(beats[1], toolId, on));
        Assert.False(HasBeatMark(beats[0], toolId, on));
        var removed = tool.Run(screen, Chosen(off));
        Assert.True(removed.Success, removed.Message);
        Assert.False(HasBeatMark(beats[1], toolId, on));
        screen.Undo();
        screen.Undo();
        Assert.Equal(saved, EditTestHelper.SavedContent(screen.Score));
    }

    private static bool HasBeatMark(Beat beat, string toolId, string words) => toolId switch
    {
        "roll-tapping" => beat.Tap,
        "slap-and-pop" => words == "Pop" ? beat.Pop : beat.Slap,
        "pick-stroke" => beat.PickStroke == PickStroke.Down,
        _ => beat.TremoloPicking is not null,
    };

}
