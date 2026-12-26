using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Editing.Stage2.Stage2MarkHelper;

namespace GuitarProWizard.Tests.Editing.Stage2;

/// <summary>Rim shot and drum roll in the menu (E2-0174, E2-0175, E2-0200, E2-0201): the rim shot is a mark on a snare hit, the side stick is a kit piece, the Drum roll line is in the right-click menu.</summary>
[Collection(AlphaTabCollection.Name)]
public class DrumArticulationTests
{
    private const int SnareSound = 38;
    private const int SideStickSound = 37;

    private static string Drums(Score score) =>
        string.Join(",", score.Tracks[DrumTrack].Staves[0].Bars[0].Voices[0].Beats.Select(beat => DrumText(beat.Notes[0])));

    private static string DrumText(Note note) => RimShots.IsRimShotHit(note) ? "rim shot" : $"sound {MusicReader.SoundingPitch(note)}";

    private static Note HitAt(Score score, int beat) => NoteAt(score, DrumTrack, beat);

    [Fact]
    public void ASnareHit_BecomesARimShot_ThatStillPlaysTheSnare_AndABeatOfOtherHitsIsLeftAlone()
    {
        var score = Song();

        Assert.True(new RimShotCommand(Beats(DrumTrack, 0, 1, 2, 3), isOn: true).Apply(score).Success);

        Assert.Equal("sound 42,rim shot,sound 42,rim shot", Drums(score));
        Assert.Equal(SnareSound, MusicReader.SoundingPitch(HitAt(score, 1)));
    }

    [Fact]
    public void ARimShot_IsKeptByAGuitarProSave_AndUndoPutsTheFileBack_EvenWhenTheDrumListLackedTheDrum()
    {
        var score = Song();
        int listed = score.Tracks[DrumTrack].PercussionArticulations.Count;

        string applied = AssertKeptByASaveAndUndoneByUndo(score, new RimShotCommand(Beats(DrumTrack, 1), isOn: true), Drums);

        Assert.Equal("sound 42,rim shot,sound 42,sound 38", applied);
        Assert.Equal(listed, score.Tracks[DrumTrack].PercussionArticulations.Count);
    }

    [Fact]
    public void RunningItOffOnARimShot_GivesThePlainSnareBack()
    {
        var score = Song();
        Assert.True(new RimShotCommand(Beats(DrumTrack, 1), isOn: true).Apply(score).Success);

        Assert.True(new RimShotCommand(Beats(DrumTrack, 1), isOn: false).Apply(score).Success);

        Assert.Equal("sound 42,sound 38,sound 42,sound 38", Drums(score));
        Assert.False(new RimShotCommand(Beats(DrumTrack, 1), isOn: false).Apply(score).Success);
    }

    [Fact]
    public void OnlyHitsThatAreNotSnare_AreRefusedWithAPlainSentence_AndAGuitarBeatIsSkipped()
    {
        var score = Song();

        var onHiHat = new RimShotCommand(Beats(DrumTrack, 0), isOn: true).Apply(score);
        var onGuitar = new RimShotCommand(Beats(GuitarTrack, 0), isOn: true).Apply(score);

        Assert.False(onHiHat.Success);
        Assert.Contains("snare", onHiHat.Message);
        Assert.False(onGuitar.Success);
        Assert.Contains("not on a drum track", onGuitar.Message);
    }

    [Fact]
    public void TheSaveCheck_RefusesAFileThatWouldLoseTheRimShot()
    {
        var score = Song();
        Assert.True(new RimShotCommand(Beats(DrumTrack, 1), isOn: true).Apply(score).Success);
        using var folder = new TempFolder("rimshot-lost");
        string target = Path.Combine(folder.Path, "song.gp");
        var saver = new SongSaver(null, null, (_, _) => TestSongs.ToGuitarProBytes(Song()), false);

        Assert.Equal("The Guitar Pro file would lose the rim shot in bar 1, so nothing was saved.", saver.Save(score, target));
    }

    [Fact]
    public void TheSnarePiece_StillEntersThePlainSnare_WhenTheListHoldsTheRimShotToo()
    {
        var score = Song();
        Assert.True(new RimShotCommand(Beats(DrumTrack, 1), isOn: true).Apply(score).Success);
        var staff = score.Tracks[DrumTrack].Staves[0];

        int place = DrumKit.IndexOf(staff, SnareSound);

        Assert.True(RimShots.IsSnare(score.Tracks[DrumTrack].PercussionArticulations[place]));
    }

    [Fact]
    public void TheSideStick_IsAPieceOfTheKit_AndTheRimShotIsATool()
    {
        var screen = new EditorScreen(new EditorSong(Song(), "", SongPlace.New, [], []));
        Assert.True(screen.Apply(new AddTrackCommand(InstrumentFamily.Drums, 0, "More drums")).Success);

        var pieces = DrumKit.PiecesOf(screen.Score.Tracks[^1].Staves[0]);

        Assert.Contains(pieces, piece => piece.Sound == SideStickSound && piece.Name == "Side stick");
        var tool = EditorTools.Registry.ForId("rim-shot")!;
        Assert.StartsWith(EditorKeys.NoKey, tool.Key.Keys, StringComparison.Ordinal);
        Assert.Contains(tool, TechniqueMenu.GroupsIn(EditorTools.Registry).Single(found => found.Group.IsForDrums).Tools);
    }

    [Fact]
    public void TheTool_TogglesTheSelectedSnareHit_AsOneUndoStep()
    {
        var screen = new EditorScreen(new EditorSong(Song(), "", SongPlace.New, [], []));
        screen.Selection.SelectNote(HitAt(screen.Score, 1));
        var tool = EditorTools.Registry.ForId("rim-shot")!;

        var on = tool.Run(screen, ToolValues.Defaults(tool.Fields));
        var off = tool.Run(screen, ToolValues.Defaults(tool.Fields));

        Assert.True(on.Success, on.Message);
        Assert.True(off.Success, off.Message);
        Assert.Equal(2, screen.History.UndoSteps);
        Assert.Equal("sound 42,sound 38,sound 42,sound 38", Drums(screen.Score));
        Assert.True(screen.Undo().Success);
        Assert.Equal("sound 42,rim shot,sound 42,sound 38", Drums(screen.Score));
    }

    [Fact]
    public void TheDrumRollLine_IsInTheRightClickMenu_OnADrumHit_AndRollsTheHit()
    {
        using var folder = new TempFolder("drumroll-menu");
        var screen = new EditorScreen(new EditorSong(Song(), "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        var toolbar = new EditorToolbar(screen);
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values);
        var menu = new EditorMenu(screen, toolbar, new EditorKeyActions(screen, toolbar), null, runner);
        screen.Cursor.GoToBar(0, DrumTrack);

        var technique = menu.Items(MenuTarget.Note).Single(item => item.Label == TechniqueMenu.Title);
        var drumGroup = technique.Children!.Single(group => group.Label == "Drums");

        Assert.Contains(drumGroup.Children!, line => line.Label == "Drum roll…" && line.IsEnabled);
        Assert.Contains(drumGroup.Children!, line => line.Label == "Rim shot" && line.IsEnabled);
    }

    [Fact]
    public void ADrumRoll_IsKeptByAGuitarProSave_AndUndoPutsTheFileBack()
    {
        var score = Song();

        string applied = AssertKeptByASaveAndUndoneByUndo(score, new DrumRollCommand(Beats(DrumTrack, 1), Duration.Sixteenth, isOn: true),
            song => string.Join(",", song.Tracks[DrumTrack].Staves[0].Bars[0].Voices[0].Beats.Select(beat => beat.TremoloPicking is { } roll ? $"{roll.Marks}" : "-")));

        Assert.Equal("-,2,-,-", applied);
    }

    [Fact]
    public void ASnareWrittenTwice_BecomesTwoRimShots_AndGoesBack()
    {
        var score = WithStandardDrumList(TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" :4 5.6 r r r | \\track \"D\" \\instrument percussion :4 (38 38) r r r |"));
        var notes = score.Tracks[DrumTrack].Staves[0].Bars[0].Voices[0].Beats[0].Notes;
        var command = new RimShotCommand(Beats(DrumTrack, 0), isOn: true);

        Assert.True(command.Apply(score).Success);
        Assert.Equal([true, true], notes.Select(RimShots.IsRimShotHit));
        Assert.True(new RimShotCommand(Beats(DrumTrack, 0), isOn: false).Apply(score).Success);
        Assert.Equal([false, false], notes.Select(RimShots.IsRimShotHit));
    }

    [Fact]
    public void AClosedHiHatWrittenTwice_BecomesHalfOpenTwice_AndUndoGivesItBack()
    {
        var score = WithStandardDrumList(TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" :4 5.6 r r r | \\track \"D\" \\instrument percussion :4 (42 42) r r r |"));
        var notes = score.Tracks[DrumTrack].Staves[0].Bars[0].Voices[0].Beats[0].Notes;
        var command = new HiHatStateCommand(Beats(DrumTrack, 0));

        Assert.True(command.Apply(score).Success);
        Assert.Equal([HiHatState.HalfOpen, HiHatState.HalfOpen], notes.Select(note => HiHatStates.Of(note)!.Value));
        command.Undo(score);
        Assert.Equal([HiHatState.Closed, HiHatState.Closed], notes.Select(note => HiHatStates.Of(note)!.Value));
    }
}
