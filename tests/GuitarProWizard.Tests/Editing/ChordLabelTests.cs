using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Tests.Editing;

public class ChordLabelTests
{
    private const string Song = "\\title \"C\" . :4 3.6 3.6 3.6 3.6 | 3.6 3.6 3.6 3.6 |";

    private static ChordSpec Spec(string quality, int root) => new(root, ChordQualities.Find(quality)!) { Voicing = ChordVoicing.GuitarShape };

    private static EditorScreen Open() => new(new EditorSong(TestSongs.FromAlphaTex(Song), "", SongPlace.New, [], []));

    private static Beat BeatOf(Score score, int bar, int beat) => score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[beat];

    private static string LabelOf(Beat beat) => beat.Voice.Bar.Staff.Chords!.Get(beat.ChordId!)!.Name;

    [Fact]
    public void RomanNumeral_InAMinorKey_CountsFromAndUsesTheNaturalMinorNumerals()
    {
        Assert.Equal("i", ChordLabel.Roman(Spec("Minor", 9), Key("Natural Minor", 9), false));
        Assert.Equal("III", ChordLabel.Roman(Spec("Major", 0), Key("Natural Minor", 9), false));
        Assert.Equal("VII", ChordLabel.Roman(Spec("Major", 7), Key("Natural Minor", 9), false));
        Assert.Equal("iv", ChordLabel.Roman(Spec("Minor", 2), Key("Natural Minor", 9), false));
    }

    [Fact]
    public void RomanNumeral_OfEveryRootInEveryScaleOfSevenNotes_IsReadBackAsThatRoot()
    {
        var wrong = new List<string>();
        foreach (var scale in ScaleTable.All.Where(scale => scale.Intervals.Count == 7))
        {
            for (int root = 0; root < 12; root++)
            {
                var key = new ScaleChoice(scale, 9);
                string written = ChordLabel.Roman(Spec("Major", root), key, false);
                if (ChordProgression.Parse(written, key, out _) is not [var read] || read.Root != root)
                {
                    wrong.Add($"{scale.Name} {root}: {written}");
                }
            }
        }

        Assert.Empty(wrong);
    }

    private static ScaleChoice Key(string scale, int root) => new(ScaleTable.Find(scale)!, root);

    [Fact]
    public void NameAndRomanNumeral_OfC_Am_AndG7_InCMajor()
    {
        Assert.Equal("C", ChordLabel.Name(Spec("Major", 0), false));
        Assert.Equal("Am", ChordLabel.Name(Spec("Minor", 9), false));
        Assert.Equal("G7", ChordLabel.Name(Spec("Dominant 7", 7), false));
        Assert.Equal("I", ChordLabel.Roman(Spec("Major", 0), Key("Major", 0), false));
        Assert.Equal("vi", ChordLabel.Roman(Spec("Minor", 9), Key("Major", 0), false));
        Assert.Equal("V7", ChordLabel.Roman(Spec("Dominant 7", 7), Key("Major", 0), false));
    }

    [Fact]
    public void TheDefaultLabelIsTheChordName()
    {
        Assert.Equal(ChordLabelStyle.ChordName, default);
    }

    [Fact]
    public void RomanNumerals_FollowTheKey_UseSmallLettersForMinorSounds_AndWriteAccidentalsBefore()
    {
        Assert.Equal("IV", ChordLabel.Roman(Spec("Major", 5), Key("Major", 0), false));
        Assert.Equal("bVII", ChordLabel.Roman(Spec("Major", 10), Key("Major", 0), false));
        Assert.Equal("viiø7", ChordLabel.Roman(Spec("Half-diminished 7", 11), Key("Major", 0), false));
        Assert.Equal("ii7", ChordLabel.Roman(Spec("Minor 7", 2), Key("Major", 0), false));
        Assert.Equal("Imaj7", ChordLabel.Roman(Spec("Major 7", 7), Key("Major", 7), false));
        Assert.Equal("#iv°", ChordLabel.Roman(Spec("Diminished", 6), Key("Major", 0), false));
    }

    [Fact]
    public void Names_ShowAddedTones_LeftOutTones_AndTheSlashBass_WithFlatsOnRequest()
    {
        Assert.Equal("Cadd9", ChordLabel.Name(Spec("Major", 0) with { Added = "9" }, false));
        Assert.Equal("C7(b9)", ChordLabel.Name(Spec("Dominant 7", 0) with { Added = "b9" }, false));
        Assert.Equal("C7(no5)", ChordLabel.Name(Spec("Dominant 7", 0) with { OmitFifth = true }, false));
        Assert.Equal("C9", ChordLabel.Name(Spec("Dominant 9", 0) with { Added = "9" }, false));
        Assert.Equal("C/G", ChordLabel.Name(Spec("Major", 0) with { Bass = 7 }, false));
        Assert.Equal("C/E", ChordLabel.Name(Spec("Major", 0) with { Inversion = 1 }, false));
        Assert.Equal("C/Bb", ChordLabel.Name(Spec("Major", 0) with { Bass = 10 }, true));
        Assert.Equal("Bbm7", ChordLabel.Name(Spec("Minor 7", 10), true));
        Assert.Equal("A#m7", ChordLabel.Name(Spec("Minor 7", 10), false));
    }

    [Fact]
    public void TheCommand_WritesTheLabelAboveEveryBuiltBeat_AndOneUndoStepRestoresTheSavedSong()
    {
        var screen = Open();
        var before = EditTestHelper.SavedContent(screen.Score);
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);

        var result = screen.Apply(new ChordBuilderCommand(screen.Selection.Items, Spec("Minor", 9), "Am"));

        Assert.True(result.Success, result.Message);
        Assert.All(Enumerable.Range(0, 4), beat => Assert.Equal("Am", LabelOf(BeatOf(screen.Score, 0, beat))));
        Assert.Null(BeatOf(screen.Score, 1, 0).ChordId);
        Assert.Equal(1, screen.History.UndoSteps);

        Assert.True(screen.Undo().Success);
        Assert.True(before.SequenceEqual(EditTestHelper.SavedContent(screen.Score)));
        Assert.Null(BeatOf(screen.Score, 0, 0).ChordId);
        Assert.False(screen.Score.Tracks[0].Staves[0].Chords?.Keys().Any() ?? false);
    }

    [Fact]
    public void NoLabel_LeavesTheChordsOfTheStaffAlone()
    {
        var screen = Open();
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);

        Assert.True(screen.Apply(new ChordBuilderCommand(screen.Selection.Items, Spec("Minor", 9))).Success);

        Assert.Null(BeatOf(screen.Score, 0, 0).ChordId);
        Assert.False(screen.Score.Tracks[0].Staves[0].Chords?.Keys().Any() ?? false);
    }

    [Fact]
    public void NoLabel_TakesOffTheOldNameOfARebuiltBeat_AndUndoPutsItBack()
    {
        var screen = Open();
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        Assert.True(screen.Apply(new ChordBuilderCommand(screen.Selection.Items, Spec("Major", 7), "G")).Success);

        Assert.True(screen.Apply(new ChordBuilderCommand(screen.Selection.Items, Spec("Major", 0))).Success);

        Assert.All(Enumerable.Range(0, 4), beat => Assert.Null(BeatOf(screen.Score, 0, beat).ChordId));
        Assert.True(screen.Undo().Success);
        Assert.All(Enumerable.Range(0, 4), beat => Assert.Equal("G", LabelOf(BeatOf(screen.Score, 0, beat))));
    }

    [Fact]
    public void AGuitarProSaveAndReopen_KeepsTheChordLabels()
    {
        var screen = Open();
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 1);
        Assert.True(screen.Apply(new ChordBuilderCommand(screen.Selection.Items, Spec("Dominant 7", 7), "V7")).Success);

        var reopened = ScoreReader.Load(GuitarProWriter.ToBytes(screen.Score));

        Assert.All(new[] { (0, 0), (0, 3), (1, 0), (1, 3) }, place => Assert.Equal("V7", LabelOf(BeatOf(reopened, place.Item1, place.Item2))));
    }
}
