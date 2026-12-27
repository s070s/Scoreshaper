using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;
using Note = AlphaTab.Model.Note;

namespace GuitarProWizard.Tests.Editing;

/// <summary>The Technique list of the Details panel and the Technique choices of Select by criteria know the marks of the Technique menu.</summary>
[Collection(AlphaTabCollection.Name)]
public class TechniqueListTests
{
    private const string Chords = "\\title \"T\" . \\track \"Guitar\" :4 (5.6 7.5) (7.6 9.5) 5.6 5.6 |";
    private const string Single = "\\title \"T\" . \\track \"Guitar\" :4 5.6 5.6 5.6 5.6 |";

    private static (EditorScreen Screen, EditorSidePanel Panel) Open(string alphaTex)
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        return (screen, new EditorSidePanel(screen, new EditorToolbar(screen)));
    }

    private static Func<string, EditResult> RunnerFor(EditorScreen screen)
    {
        var store = new ToolSettingsStore(Path.Combine(Path.GetTempPath(), "technique-list-" + Guid.NewGuid().ToString("N")));
        var runner = new ToolRunner(store, request => request.Values);
        return toolId => runner.Run(EditorTools.Registry.ForId(toolId)!, screen);
    }

    private static bool IsOn(EditorSidePanel panel, string name) => panel.TechniqueMarks().Any(mark => mark.IsOn && mark.Name == name);

    [Theory]
    [InlineData("Palm mute", "Palm mute")]
    [InlineData("Let ring", "Let ring")]
    [InlineData("Dead note", "Dead note")]
    [InlineData("Ghost note", "Ghost note")]
    [InlineData("Hammer-on or pull-off", "Hammer-on or pull-off")]
    [InlineData("Slide", "Slide")]
    [InlineData("Bend", "Bend")]
    [InlineData("Vibrato", "Vibrato")]
    [InlineData("Whammy bar", "Whammy bar")]
    [InlineData("Harmonic", "Natural harmonic")]
    [InlineData("Trill", "Trill")]
    [InlineData("Tremolo picking", "Tremolo picking")]
    [InlineData("Tapping", "Tapping")]
    [InlineData("Slap", "Slap")]
    [InlineData("Pop", "Pop")]
    [InlineData("Pick stroke", "Pick stroke")]
    [InlineData("Strum", "Strum")]
    [InlineData("Wah-wah", "Wah-wah")]
    [InlineData("Golpe", "Golpe")]
    [InlineData("Rasgueado", "Rasgueado")]
    public void EveryMarkOfTheList_IsSwitchedOnAndOff_OneUndoStepEach(string line, string nameWhenOn)
    {
        var (screen, panel) = Open(Chords);
        var before = EditTestHelper.SavedContent(screen.Score);

        var on = panel.ToggleTechnique(line, RunnerFor(screen));

        Assert.True(on.Success, on.Message);
        Assert.True(IsOn(panel, nameWhenOn));
        Assert.Contains(nameWhenOn, panel.TechniqueSummary());
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Selection.IsEmpty);

        var off = panel.ToggleTechnique(nameWhenOn);

        Assert.True(off.Success, off.Message);
        Assert.False(IsOn(panel, nameWhenOn));
        Assert.Equal(2, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void AFadeFromAFile_IsListedAndTakenOff_AndUndoPutsItBack()
    {
        var (screen, panel) = Open(Single);
        TechniqueMarkSetter.Set(screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0], "Fade");
        var before = EditTestHelper.SavedContent(screen.Score);
        Assert.Equal("Fade", panel.TechniqueSummary());

        var off = panel.ToggleTechnique("Fade");

        Assert.True(off.Success, off.Message);
        Assert.Equal("None", panel.TechniqueSummary());
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void AccentsAndStaccato_AreNotInTheList_AndADrumTrackListsOnlyWhatSuitsIt()
    {
        var (screen, panel) = Open(Single);
        TechniqueMarkSetter.Set(screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0], "Accent");

        Assert.Equal("None", panel.TechniqueSummary());

        var (_, drums) = Open("\\title \"D\" . \\track \"Drums\" \\instrument percussion :4 36 42 38 42 |");

        Assert.Equal(["Ghost note"], drums.TechniqueMarks().Select(mark => mark.Name));
    }

    [Theory]
    [InlineData("Bend")]
    [InlineData("Hammer-on or pull-off")]
    [InlineData("Slide")]
    [InlineData("Vibrato")]
    [InlineData("Whammy bar")]
    [InlineData("Palm mute")]
    [InlineData("Let ring")]
    [InlineData("Dead")]
    [InlineData("Ghost")]
    [InlineData("Harmonic")]
    [InlineData("Wah-wah")]
    [InlineData("Accent")]
    [InlineData("Heavy accent")]
    [InlineData("Staccato")]
    [InlineData("Tenuto")]
    [InlineData("Tapping")]
    [InlineData("Tremolo picking")]
    [InlineData("Slap")]
    [InlineData("Pop")]
    [InlineData("Pick stroke")]
    [InlineData("Strum")]
    [InlineData("Golpe")]
    [InlineData("Rasgueado")]
    [InlineData("Trill")]
    [InlineData("Left-hand tap")]
    [InlineData("Fade")]
    [InlineData("Ornament")]
    public void SelectByCriteria_FindsExactlyTheNoteThatHasTheMark(string technique)
    {
        var (screen, _) = Open(Single);
        var marked = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[1].Notes[0];
        TechniqueMarkSetter.Set(marked, technique);

        var found = Find(screen, technique);

        Assert.Equal(1, Assert.Single(found).Position.Beat);
    }

    [Theory]
    [InlineData("Accent")]
    [InlineData("Heavy accent")]
    [InlineData("Tenuto")]
    public void AccentAsATechnique_StillFindsAllThreeKinds(string kind)
    {
        var (screen, _) = Open(Single);
        TechniqueMarkSetter.Set(screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[2].Notes[0], kind);

        Assert.Equal(2, Assert.Single(Find(screen, "Accent")).Position.Beat);
    }

    private static List<SelectedItem> Find(EditorScreen screen, string technique)
    {
        var values = ToolValues.Defaults(SelectBy.Fields).With("technique", technique);
        return [.. SelectBy.Find(screen.Score, screen.Selection, 0, SelectBy.ReadCriteria(values), PitchSelectScope.ActiveTrack)];
    }
}

/// <summary>Puts one mark on a note as a file would bring it; the names are the choices of Select by criteria.</summary>
internal static class TechniqueMarkSetter
{
    public static void Set(Note note, string mark)
    {
        var beat = note.Beat;
        switch (mark)
        {
            case "Bend":
                note.AddBendPoint(new BendPoint(0, 0));
                note.AddBendPoint(new BendPoint(60, 4));
                note.BendType = BendType.Bend;
                break;
            case "Hammer-on or pull-off": note.IsHammerPullOrigin = true; break;
            case "Slide": note.SlideOutType = SlideOutType.OutDown; break;
            case "Vibrato": note.Vibrato = VibratoType.Slight; break;
            case "Whammy bar": beat.WhammyBarType = WhammyType.Dive; break;
            case "Palm mute": note.IsPalmMute = true; break;
            case "Let ring": note.IsLetRing = true; break;
            case "Dead": note.IsDead = true; break;
            case "Ghost": note.IsGhost = true; break;
            case "Harmonic": note.HarmonicType = HarmonicType.Natural; break;
            case "Wah-wah": beat.WahPedal = WahPedal.Open; break;
            case "Accent": note.Accentuated = AccentuationType.Normal; break;
            case "Heavy accent": note.Accentuated = AccentuationType.Heavy; break;
            case "Tenuto": note.Accentuated = AccentuationType.Tenuto; break;
            case "Staccato": note.IsStaccato = true; break;
            case "Tapping": beat.Tap = true; break;
            case "Tremolo picking": beat.TremoloPicking = new TremoloPickingEffect { Marks = 2 }; break;
            case "Slap": beat.Slap = true; break;
            case "Pop": beat.Pop = true; break;
            case "Pick stroke": beat.PickStroke = PickStroke.Down; break;
            case "Strum": beat.BrushType = BrushType.BrushDown; break;
            case "Golpe": beat.Golpe = GolpeType.Thumb; break;
            case "Rasgueado": beat.Rasgueado = Rasgueado.Mi; break;
            case "Trill": note.TrillValue = note.RealValue + 2; break;
            case "Left-hand tap": note.IsLeftHandTapped = true; break;
            case "Fade": beat.Fade = FadeType.FadeIn; break;
            case "Ornament": note.Ornament = NoteOrnament.Turn; break;
            default: throw new ArgumentException($"No mark is named {mark}.", nameof(mark));
        }
    }
}
