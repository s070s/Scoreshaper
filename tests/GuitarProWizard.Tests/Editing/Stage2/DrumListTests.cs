using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Editing.Stage2.Stage2MarkHelper;

namespace GuitarProWizard.Tests.Editing.Stage2;

/// <summary>The new kit pieces in the existing tools (E2-0509, E2-0516..E2-0519): Remap pitches, Fill drum row and the Euclidean pattern list them, the Random pattern stays melodic, Ghost note is a mark only.</summary>
[Collection(PatternStoreCollection.Name)]
public class DrumListTests
{
    private const string DrumSong = "\\title \"T\" . \\track \"Drums\" \\instrument percussion :4 36 46 38 46 |";
    private const int Crash2 = 57;
    private const int Cowbell = 56;
    private const int OpenHiHat = 46;
    private static readonly string[] NewPieces = ["Crash 2", "Ride bell", "Floor tom", "Cowbell", "Tambourine", "Hi-hat splash"];

    private static EditorScreen Open()
    {
        var screen = new EditorScreen(new EditorSong(WithStandardDrumList(TestSongs.FromAlphaTex(DrumSong)), "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        return screen;
    }

    private static List<int> Sounds(EditorScreen screen) =>
        [.. screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Where(beat => beat.Notes.Count > 0).Select(beat => MusicReader.SoundingPitch(beat.Notes[0]))];

    [Fact]
    public void RemapPitches_CanSendADrumToANewPiece_ByItsNumber_AndUndoPutsItBack()
    {
        var screen = Open();
        var tool = EditorTools.Registry.ForAction(EditorAction.RemapPitches)!;
        var values = ToolValues.Defaults(tool.Fields).With("rules", "D2>A3, C2>G#3");

        var result = tool.Run(screen, values);

        Assert.True(result.Success, result.Message);
        Assert.Equal([Cowbell, OpenHiHat, Crash2, OpenHiHat], Sounds(screen));
        Assert.True(screen.Undo().Success);
        Assert.Equal([36, OpenHiHat, 38, OpenHiHat], Sounds(screen));
        Assert.Equal([36, 38, 46], RemapDrumsCommand.FoundSounds(screen.Score, screen.Selection.Items));
    }

    [Fact]
    public void TheKitPiecesTheRemapDialogOffers_AreTheStandardKitWithTheSixNewOnes()
    {
        var words = EuclidTool.DrumSounds.Select(piece => piece.Words).ToList();

        Assert.Equal(18, words.Count);
        Assert.All(NewPieces, name => Assert.Contains(name, words));
    }

    [Fact]
    public void FillDrumRow_AndTheEuclideanPattern_ListTheNewPieces_FromOneList()
    {
        var fill = RollDrumTools.FillFields.Single(field => field.Key == "drum");
        var euclid = EuclidTool.Fields.Single(field => field.Key == "drum");

        Assert.All(NewPieces, name => Assert.Contains(name, fill.Choices!));
        Assert.All(NewPieces, name => Assert.Contains(name, euclid.Choices!));
        Assert.Equal(EuclidTool.DrumSounds.Select(piece => piece.Words), euclid.Choices!);
    }

    [Fact]
    public void TheEuclideanPattern_WritesANewPiece_AndThePlainOpenHiHat_NotTheHalfOpenOne()
    {
        var screen = Open();
        var values = ToolValues.Defaults(EuclidTool.Fields).With("drum", "Cowbell").With("hits", "4").With("steps", "4");
        Assert.True(EuclidTool.Run(screen, values).Success);
        Assert.All(Sounds(screen), sound => Assert.Equal(Cowbell, sound));

        var open = Open();
        Assert.True(EuclidTool.Run(open, ToolValues.Defaults(EuclidTool.Fields).With("drum", "Open hi-hat").With("hits", "4").With("steps", "4")).Success);
        Assert.All(open.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Select(beat => beat.Notes[0]), note => Assert.Equal(HiHatState.Open, HiHatStates.Of(note)));
    }

    [Fact]
    public void TheRandomPatternGenerator_HasNoDrumList_SoTheNewPiecesAreOnlyChosenByHand()
    {
        Assert.DoesNotContain(RandomPatternTool.Fields, field => field.Key == "drum");
        Assert.DoesNotContain(RandomPatternTool.Fields, field => (field.Choices ?? []).Contains("Cowbell"));
    }

    [Fact]
    public void GhostNote_OnADrumHit_IsAMarkOnly_TheVelocityStays()
    {
        var score = WithStandardDrumList(TestSongs.FromAlphaTex(DrumSong));
        var hit = NoteAt(score, 0, 1);
        double dynamicsBefore = (double)hit.Dynamics;
        var velocityBefore = NotePerformances.Get(hit);

        Assert.True(new GhostNoteCommand([Beat(0, 0, 1)]).Apply(score).Success);

        Assert.True(hit.IsGhost);
        Assert.Equal(dynamicsBefore, (double)hit.Dynamics);
        Assert.Equal(velocityBefore, NotePerformances.Get(hit));
    }

    [Fact]
    public void TheStandardKit_GivesTheOpenHiHatItsOwnHead_NotTheHalfOpenOne()
    {
        var screen = Open();

        var pieces = KitMap.Standard(screen.Score.Tracks[0]);
        var open = pieces.Single(piece => piece.Sound == OpenHiHat);
        var closed = pieces.Single(piece => piece.Sound == 42);

        Assert.Equal(KitHead.CircledX, open.Head);
        Assert.Equal(KitHead.X, closed.Head);
    }
}
