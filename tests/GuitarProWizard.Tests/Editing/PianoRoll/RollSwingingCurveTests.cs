using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>A bend that goes up, down and up again and is held is no vibrato (R11-VM04-002).</summary>
public class RollSwingingCurveTests
{
    private const int Quarter = 960;
    private const int Tone = 2 * RollCurves.SemitoneWheel;
    private const string OneNote = "\\title \"T\" . :4 3.5 r r r | r.1 |";

    private static IReadOnlyList<PitchWheelPoint> Figure(int height) =>
        [new(0, 0), new(200, height), new(400, 0), new(600, height), new(Quarter, height)];

    private static EditorScreen OpenWithFigure(int height)
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(OneNote), "", SongPlace.New, [], []));
        var note = FirstNote(screen);
        NotePerformances.Set(note, new NotePerformance(PitchWheel: Figure(height)));
        screen.Selection.SelectNotes([note]);
        return screen;
    }

    private static Note FirstNote(EditorScreen screen) => ScoreFacts.AllNotes(screen.Score).First();

    private static EditResult Run(EditorScreen screen, EditorAction action)
    {
        var tool = EditorTools.Registry.ForAction(action)!;
        return tool.Run(screen, ToolValues.Defaults(tool.Fields));
    }

    [Theory]
    [InlineData(Tone)]
    [InlineData(-Tone)]
    public void ABendUpDownUpAndHeld_IsNoVibrato(int height)
    {
        Assert.NotEqual(RollCurveKind.Vibrato, RollCurves.KindOf(Figure(height)));
    }

    [Theory]
    [InlineData(Tone)]
    [InlineData(-Tone)]
    public void AddVibrato_OnTheFigure_KeepsTheHeldEndWithinTheSwing(int height)
    {
        var screen = OpenWithFigure(height);

        var added = Run(screen, EditorAction.VibratoSettings);

        Assert.True(added.Success, added.Message);
        int end = NotePerformances.Get(FirstNote(screen))!.Wheel![^1].Value;
        Assert.InRange(end, height - RollCurves.SemitoneWheel, height + RollCurves.SemitoneWheel);
    }

    [Fact]
    public void RemoveBends_OnTheFigure_LeavesAStraightNote_AndDeleteVibratoIsRefused()
    {
        var screen = OpenWithFigure(Tone);

        var deleted = Run(screen, EditorAction.DeleteVibrato);
        Assert.Equal("The selected notes have no vibrato.", deleted.Message);
        var removed = Run(screen, EditorAction.RemoveBends);

        Assert.True(removed.Success, removed.Message);
        Assert.Null(RollCurves.Of(FirstNote(screen)));
    }

    [Fact]
    public void AGuitarProSave_WritesTheFigureAsABend()
    {
        var screen = OpenWithFigure(Tone);

        // The rounding every Guitar Pro save makes before it writes the song.
        NotePerformanceRounding.Apply(screen.Score);

        var note = FirstNote(screen);
        Assert.Equal(VibratoType.None, note.Vibrato);
        Assert.NotEqual(BendType.None, note.BendType);
    }

    public static TheoryData<BendShape, VibratoFade, int> Vibratos()
    {
        var data = new TheoryData<BendShape, VibratoFade, int>();
        foreach (var shape in Enum.GetValues<BendShape>())
        {
            foreach (var fade in Enum.GetValues<VibratoFade>())
            {
                data.Add(shape, fade, 0);
                data.Add(shape, fade, Tone);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Vibratos))]
    public void TheStandardVibrato_IsStillAVibrato(BendShape shape, VibratoFade fade, int bend)
    {
        var wave = (RollVibratoSettings.Default with { Shape = shape, Fade = fade }).Wave(Quarter);
        var onBend = wave.Select(point => point with { Value = point.Value + bend }).ToList();

        Assert.Equal(RollCurveKind.Vibrato, RollCurves.KindOf(onBend));
    }
}
