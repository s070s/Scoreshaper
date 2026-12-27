using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Editing.Stage2.Stage2MarkHelper;

namespace GuitarProWizard.Tests.Editing.Stage2;

/// <summary>Hi-hat states (E2-0170..E2-0173): the Hi-hat state tool steps selected hi-hat hits closed, half open, open; Guitar Pro keeps the state; undo puts the file back.</summary>
[Collection(AlphaTabCollection.Name)]
public class HiHatStateTests
{
    private const int ClosedSound = 42;
    private const int OpenSound = 46;
    private const int PedalSound = 44;
    private const int SnareSound = 38;

    private static string States(Score score) =>
        string.Join(",", score.Tracks[DrumTrack].Staves[0].Bars[0].Voices[0].Beats.Select(beat => StateText(beat.Notes[0])));

    private static string StateText(Note note) => HiHatStates.Of(note)?.ToString() ?? $"sound {MusicReader.SoundingPitch(note)}";

    private static Score KitSong() => WithStandardDrumList(Song());

    private static Note HitAt(Score score, int beat) => NoteAt(score, DrumTrack, beat);

    [Fact]
    public void Run_StepsAHit_ClosedToHalfOpenToOpenAndBackToClosed()
    {
        var score = KitSong();
        var items = Beats(DrumTrack, 0);

        var seen = new List<string>();
        for (int run = 0; run < 4; run++)
        {
            Assert.True(new HiHatStateCommand(items).Apply(score).Success);
            seen.Add(StateText(HitAt(score, 0)));
        }

        Assert.Equal(["HalfOpen", "Open", "Closed", "HalfOpen"], seen);
    }

    [Fact]
    public void HalfOpen_PlaysTheOpenNumber_AndTheOtherHitsStay()
    {
        var score = KitSong();

        Assert.True(new HiHatStateCommand(Beats(DrumTrack, 0, 1, 2)).Apply(score).Success);

        Assert.Equal("HalfOpen,sound 38,HalfOpen,sound 38", States(score));
        Assert.Equal(OpenSound, MusicReader.SoundingPitch(HitAt(score, 0)));
        Assert.Equal(SnareSound, MusicReader.SoundingPitch(HitAt(score, 1)));
    }

    [Fact]
    public void ThePedalHiHat_HasNoState_AndTheBeatIsSkippedAndNamed()
    {
        var score = WithStandardDrumList(TestSongs.FromAlphaTex("\\title \"T\" . \\track \"D\" \\instrument percussion :4 44 42 38 42 |"));
        var command = new HiHatStateCommand([Beat(0, 0, 0), Beat(0, 0, 1)]);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Contains("bar 1, beat 1", result.Message);
        Assert.Equal(PedalSound, MusicReader.SoundingPitch(NoteAt(score, 0, 0)));
        Assert.Equal("HalfOpen", StateText(NoteAt(score, 0, 1)));
    }

    [Fact]
    public void OnlyNotesThatAreNotHiHatHits_AreRefusedWithAPlainSentence()
    {
        var score = KitSong();

        var onSnare = new HiHatStateCommand(Beats(DrumTrack, 1)).Apply(score);
        var onGuitar = new HiHatStateCommand(Beats(GuitarTrack, 0)).Apply(score);

        Assert.False(onSnare.Success);
        Assert.Contains("hi-hat", onSnare.Message);
        Assert.False(onGuitar.Success);
        Assert.Contains("not on a drum track", onGuitar.Message);
    }

    [Fact]
    public void ABeatWithTwoHiHatHits_NeverGetsTwoOfTheSameState()
    {
        var score = KitSong();
        var beat = score.Tracks[DrumTrack].Staves[0].Bars[0].Voices[0].Beats[0];
        var open = new Note { PercussionArticulation = HiHatStates.IndexOf(score.Tracks[DrumTrack], HiHatState.Open), Id = beat.Notes[0].Id + 100 };
        beat.AddNote(open);
        Assert.Equal(ClosedSound, MusicReader.SoundingPitch(beat.Notes[0]));

        Assert.True(new HiHatStateCommand(Beats(DrumTrack, 0)).Apply(score).Success);
        Assert.True(new HiHatStateCommand(Beats(DrumTrack, 0)).Apply(score).Success);

        var states = beat.Notes.Select(note => (int)note.PercussionArticulation).ToList();
        Assert.Equal(states.Count, states.Distinct().Count());
    }

    [Fact]
    public void ThePlainOpenAndRidePieces_AreTheDrumsWithTheirOwnId_NotAHalfOpenOrEdgeVariant()
    {
        var score = KitSong();
        var staff = score.Tracks[DrumTrack].Staves[0];
        var drums = score.Tracks[DrumTrack].PercussionArticulations;

        Assert.Equal(HiHatState.Open, HiHatStates.Of(drums[DrumKit.IndexOf(staff, OpenSound)]));
        Assert.Equal(HiHatState.Closed, HiHatStates.Of(drums[DrumKit.IndexOf(staff, ClosedSound)]));
    }

    [Fact]
    public void AHalfOpenHit_IsKeptByAGuitarProSave_AndUndoPutsTheFileBack()
    {
        var score = KitSong();

        string applied = AssertKeptByASaveAndUndoneByUndo(score, new HiHatStateCommand(Beats(DrumTrack, 0, 2)), States);

        Assert.Equal("HalfOpen,sound 38,HalfOpen,sound 38", applied);
    }

    [Fact]
    public void ADrumListWithoutTheNextState_GetsThatDrum_AndUndoTakesItOutAgain()
    {
        var score = Song();
        int listed = score.Tracks[DrumTrack].PercussionArticulations.Count;

        string applied = AssertKeptByASaveAndUndoneByUndo(score, new HiHatStateCommand(Beats(DrumTrack, 0, 2)), States);

        Assert.Equal("HalfOpen,sound 38,HalfOpen,sound 38", applied);
        Assert.Equal(listed, score.Tracks[DrumTrack].PercussionArticulations.Count);
    }

    [Fact]
    public void AnOpenHit_IsKeptByAGuitarProSave()
    {
        var score = KitSong();
        Assert.True(new HiHatStateCommand(Beats(DrumTrack, 0)).Apply(score).Success);
        Assert.True(new HiHatStateCommand(Beats(DrumTrack, 0)).Apply(score).Success);

        Assert.Equal("Open,sound 38,Closed,sound 38", States(score));
        Assert.Equal("Open,sound 38,Closed,sound 38", States(TestSongs.RoundTrip(score)));
    }

    [Fact]
    public void TheSaveCheck_RefusesAFileThatWouldLoseTheHalfOpenState()
    {
        var score = KitSong();
        Assert.True(new HiHatStateCommand(Beats(DrumTrack, 0)).Apply(score).Success);
        using var folder = new TempFolder("hihat-lost");
        string target = Path.Combine(folder.Path, "song.gp");
        // The same hit, but open: it plays the same number, so only the half-open state is lost.
        var withoutState = KitSong();
        Assert.True(new HiHatStateCommand(Beats(DrumTrack, 0)).Apply(withoutState).Success);
        Assert.True(new HiHatStateCommand(Beats(DrumTrack, 0)).Apply(withoutState).Success);

        var saver = new SongSaver(null, null, (_, _) => TestSongs.ToGuitarProBytes(withoutState), false);

        Assert.Equal("The Guitar Pro file would lose the half-open hi-hat in bar 1, so nothing was saved.", saver.Save(score, target));
    }

    [Fact]
    public void TheTool_IsInTheDrumsGroupOfTheTechniqueMenu_WithNoKey()
    {
        var tool = EditorTools.Registry.ForId("hi-hat-state")!;

        Assert.Equal("Hi-hat state", tool.Label);
        Assert.StartsWith(EditorKeys.NoKey, tool.Key.Keys, StringComparison.Ordinal);
        var drums = TechniqueMenu.GroupsIn(EditorTools.Registry).Single(found => found.Group.IsForDrums);
        Assert.Contains(tool, drums.Tools);
    }

    [Fact]
    public void TheTool_StepsTheSelectedHit_AsOneUndoStep()
    {
        var screen = new EditorScreen(new EditorSong(KitSong(), "", SongPlace.New, [], []));
        screen.Selection.SelectNote(HitAt(screen.Score, 0));
        var tool = EditorTools.Registry.ForId("hi-hat-state")!;

        var result = tool.Run(screen, ToolValues.Defaults(tool.Fields));

        Assert.True(result.Success, result.Message);
        Assert.Equal("HalfOpen,sound 38,Closed,sound 38", States(screen.Score));
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(tool.Run(screen, ToolValues.Defaults(tool.Fields)).Success);
        Assert.Equal("Open,sound 38,Closed,sound 38", States(screen.Score));
        Assert.True(screen.Undo().Success);
        Assert.True(screen.Undo().Success);
        Assert.Equal("Closed,sound 38,Closed,sound 38", States(screen.Score));
    }

    // A snare held inside the first bar (beat 2 from beat 1) and an open hi-hat held into the second bar.
    private const string HeldHits = "\\title \"T\" . \\track \"D\" \\instrument percussion :4 38 38 42 46 | 46 38 42 38 |";

    private static Beat DrumBeat(Score score, int bar, int beat, int voice = 0) => score.Tracks[0].Staves[0].Bars[bar].Voices[voice].Beats[beat];

    private static SelectedItem Item(int bar, int beat, int voice = 0) => new(new BeatPosition(0, 0, bar, voice, beat), null);

    /// <summary>The song opened from a file in which the named beats (bar, beat, voice) are held from the hit before them.</summary>
    private static Score WithHeld(string song, params (int Bar, int Beat, int Voice)[] held)
    {
        var score = WithStandardDrumList(TestSongs.FromAlphaTex(song));
        foreach (var (bar, beat, voice) in held)
        {
            DrumBeat(score, bar, beat, voice).Notes[0].IsTieDestination = true;
        }

        var opened = TestSongs.RoundTrip(score);
        Assert.All(held, place => Assert.NotNull(DrumBeat(opened, place.Bar, place.Beat, place.Voice).Notes[0].TieOrigin));
        return opened;
    }

    private static int StruckHits(Score score) => Melanchall.DryWetMidi.Interaction.NotesManagingUtilities.GetNotes(
        Melanchall.DryWetMidi.Core.MidiFile.Read(new MemoryStream(GuitarProWizard.Core.Export.MidiWriter.ToBytes(score)))).Count;

    private static string Drum(Note note) => RimShots.IsRimShotHit(note) ? "Rim" : HiHatStates.Of(note)?.ToString() ?? "Plain";

    /// <summary>The command changes both notes of the tie (to <paramref name="expected"/>), strikes nothing new, and one undo gives the file back with its tie.</summary>
    private static void AssertHeldHitChanges(Score score, IEditCommand command, (int Bar, int Beat) first, (int Bar, int Beat) second, string expected)
    {
        var before = EditTestHelper.SavedContent(score);
        string ties = EditTestHelper.TieLinks(score);
        int struck = StruckHits(score);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        var start = DrumBeat(score, first.Bar, first.Beat).Notes[0];
        var held = DrumBeat(score, second.Bar, second.Beat).Notes[0];
        Assert.Equal((expected, expected), (Drum(start), Drum(held)));
        Assert.True(held.IsTieDestination);
        Assert.Same(start, held.TieOrigin);
        Assert.Equal(struck, StruckHits(score));
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        Assert.Equal(ties, EditTestHelper.TieLinks(score));
    }

    private static List<SelectedItem> Selected(string which, (int Bar, int Beat) first, (int Bar, int Beat) second) => which switch
    {
        "first" => [Item(first.Bar, first.Beat)],
        "second" => [Item(second.Bar, second.Beat)],
        _ => [Item(first.Bar, first.Beat), Item(second.Bar, second.Beat)],
    };

    [Theory]
    [InlineData("first")]
    [InlineData("second")]
    [InlineData("both")]
    public void AnOpenHiHatHeldIntoTheNextBar_ChangesAsOneHit(string which)
    {
        var score = WithHeld(HeldHits, (0, 1, 0), (1, 0, 0));

        AssertHeldHitChanges(score, new HiHatStateCommand(Selected(which, (0, 3), (1, 0))), (0, 3), (1, 0), "Closed");
    }

    [Theory]
    [InlineData("first")]
    [InlineData("second")]
    [InlineData("both")]
    public void ASnareHeldInsideTheBar_BecomesARimShotAsOneHit(string which)
    {
        var score = WithHeld(HeldHits, (0, 1, 0), (1, 0, 0));

        AssertHeldHitChanges(score, new RimShotCommand(Selected(which, (0, 0), (0, 1)), true), (0, 0), (0, 1), "Rim");
    }

    [Fact]
    public void AHeldHit_InTheSecondVoice_AndAfterAGraceHit_ChangesAsOneHit_AndUndoGivesTheFileBack()
    {
        const string song = "\\title \"T\" . \\track \"D\" \\instrument percussion :4 38 :8 38{gr} :4 38 38 r | :4 38 r r r | \\voice :4 38 38 r r | :4 38 r r r |";
        var score = WithHeld(song, (0, 3, 0), (0, 1, 1));
        var before = EditTestHelper.SavedContent(score);
        var command = new RimShotCommand([Item(0, 1), Item(0, 3), Item(0, 1, 1)], true);

        Assert.True(command.Apply(score).Success);

        var hits = new[] { DrumBeat(score, 0, 1), DrumBeat(score, 0, 2), DrumBeat(score, 0, 3), DrumBeat(score, 0, 0, 1), DrumBeat(score, 0, 1, 1) };
        Assert.All(hits, beat => Assert.Equal("Rim", Drum(beat.Notes[0])));
        Assert.True(DrumBeat(score, 0, 3).Notes[0].IsTieDestination);
        Assert.True(DrumBeat(score, 0, 1, 1).Notes[0].IsTieDestination);
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void AHeldHit_StaysWhole_WhenOneOfItsBeatsHasTheNewDrumAlready()
    {
        var score = WithHeld(HeldHits, (0, 1, 0), (1, 0, 0));
        var closed = new Note { PercussionArticulation = HiHatStates.IndexOf(score.Tracks[0], HiHatState.Closed), Id = 1000 };
        var held = DrumBeat(score, 1, 0).Notes[0];
        DrumBeat(score, 1, 0).AddNote(closed);

        var result = new HiHatStateCommand([Item(0, 3)]).Apply(score);

        Assert.False(result.Success);
        Assert.Equal(("Open", "Open"), (Drum(DrumBeat(score, 0, 3).Notes[0]), Drum(held)));
    }

    private static InstrumentArticulation Renumbered(InstrumentArticulation drum, int number) => new()
    {
        Id = drum.Id,
        ElementType = drum.ElementType,
        StaffLine = drum.StaffLine,
        OutputMidiNumber = number,
        NoteHeadDefault = drum.NoteHeadDefault,
        NoteHeadHalf = drum.NoteHeadHalf,
        NoteHeadWhole = drum.NoteHeadWhole,
        TechniqueSymbol = drum.TechniqueSymbol,
        TechniqueSymbolPlacement = drum.TechniqueSymbolPlacement,
    };

    [Fact]
    public void AHiHatOnOtherNumbers_StepsThroughItsStates_AndOnlyTheMissingDrumIsAdded()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"D\" \\instrument percussion :4 42 46 r r |");
        var drums = score.Tracks[0].PercussionArticulations;
        drums[0] = Renumbered(drums[0], 22);
        drums[1] = Renumbered(drums[1], 26);
        var command = new HiHatStateCommand([Beat(0, 0, 0)]);
        var numbers = new List<int>();

        for (int step = 0; step < 4; step++)
        {
            numbers.Add(MusicReader.SoundingPitch(NoteAt(score, 0, 0)));
            Assert.True(new HiHatStateCommand([Beat(0, 0, 0)]).Apply(score).Success);
        }

        Assert.Equal([22, 26, 26, 22], numbers);
        Assert.Equal(3, drums.Count);
    }

    [Fact]
    public void ANewPieceWithTheNumber92_IsNoHiHat()
    {
        var piece = new InstrumentArticulation { Id = 92, ElementType = "Splash", OutputMidiNumber = 92 };

        Assert.Null(HiHatStates.Of(piece));
        Assert.Equal(HiHatState.HalfOpen, HiHatStates.Of(HiHatStates.StandardDrum(HiHatState.HalfOpen)!));
    }

    [Fact]
    public void ASnareOnAnotherNumber_BecomesARimShotWithThatNumber_AndGoesBack()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"D\" \\instrument percussion :4 38 r r r |");
        var drums = score.Tracks[0].PercussionArticulations;
        drums[0] = Renumbered(drums[0], 40);
        var on = new RimShotCommand([Beat(0, 0, 0)], true);

        var result = on.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.True(RimShots.IsRimShotHit(NoteAt(score, 0, 0)));
        Assert.Equal(40, MusicReader.SoundingPitch(NoteAt(score, 0, 0)));
        Assert.True(new RimShotCommand([Beat(0, 0, 0)], false).Apply(score).Success);
        Assert.Equal(0, (int)NoteAt(score, 0, 0).PercussionArticulation);
    }
}
