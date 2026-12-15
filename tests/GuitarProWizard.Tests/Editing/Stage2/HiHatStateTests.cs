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

    /// <summary>
    /// The song with the drum list of a new drum track (Guitar Pro's standard list, which holds the half-open hi-hat) on every drum track, each hit kept
    /// on its own drum. An alphaTex song only lists the drums it uses.
    /// </summary>
    private static Score Fixed(Score score)
    {
        var donor = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" :4 5.6 |"), "", SongPlace.New, [], []));
        Assert.True(donor.Apply(new AddTrackCommand(InstrumentFamily.Drums, 0, "Donor")).Success);
        var standard = donor.Score.Tracks[1].PercussionArticulations.ToList();
        foreach (var track in score.Tracks.Where(track => track.IsPercussion))
        {
            var own = track.PercussionArticulations.ToList();
            var hits = track.Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).SelectMany(beat => beat.Notes).ToList();
            var newPlaces = hits.Select(hit => standard.FindIndex(drum => drum.Id == own[(int)hit.PercussionArticulation].Id)).ToList();
            track.PercussionArticulations.Clear();
            standard.ForEach(track.PercussionArticulations.Add);
            for (int index = 0; index < hits.Count; index++)
            {
                hits[index].PercussionArticulation = newPlaces[index];
            }
        }

        return score;
    }

    private static Score KitSong() => Fixed(Song());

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
        var score = Fixed(TestSongs.FromAlphaTex("\\title \"T\" . \\track \"D\" \\instrument percussion :4 44 42 38 42 |"));
        var command = new HiHatStateCommand([Beat(0, 0, 0), Beat(0, 0, 1)]);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Contains("bar 1 beat 1", result.Message);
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
}
