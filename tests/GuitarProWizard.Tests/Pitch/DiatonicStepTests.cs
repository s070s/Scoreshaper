using AlphaTab.Model;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Pitch;

[Collection(AlphaTabCollection.Name)]
public sealed class DiatonicStepTests
{
    private static readonly ScaleChoice CMajor = new(ScaleTable.Find("Major")!, 0);

    [Theory]
    [InlineData(-3, false, 3, "Major")]
    [InlineData(-3, true, 0, "Natural Minor")]
    [InlineData(0, false, 0, "Major")]
    public void SongKey_OfASongWithoutNotes_IsTheWrittenOne(int signature, bool isMinor, int root, string scale)
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . r.1 | r.1 |");
        foreach (var bar in score.Tracks[0].Staves[0].Bars)
        {
            bar.KeySignature = (KeySignature)signature;
            bar.KeySignatureType = isMinor ? KeySignatureType.Minor : KeySignatureType.Major;
        }

        var found = DiatonicStep.SongScaleOf(score);

        Assert.Equal(root, DiatonicStep.SongRoot(score));
        Assert.Equal(scale, found.Scale.Name);
    }

    [Fact]
    public void Step_UpOneFromEveryDegree_WrapsOverTheOctave()
    {
        // C4 D4 E4 F4 G4 A4 B4 then C5.
        int[] cMajorOctave = [60, 62, 64, 65, 67, 69, 71, 72];
        for (int degree = 0; degree < 7; degree++)
        {
            Assert.Equal(cMajorOctave[degree + 1], DiatonicStep.Step(cMajorOctave[degree], CMajor, 1, OutsideDirection.Up));
        }
    }

    [Fact]
    public void Step_DownOneFromEveryDegree_WrapsOverTheOctave()
    {
        int[] cMajorOctave = [60, 62, 64, 65, 67, 69, 71, 72];
        for (int degree = 1; degree <= 7; degree++)
        {
            Assert.Equal(cMajorOctave[degree - 1], DiatonicStep.Step(cMajorOctave[degree], CMajor, -1, OutsideDirection.Up));
        }
    }

    [Theory]
    [InlineData(60, 7, 72)]
    [InlineData(60, 8, 74)]
    [InlineData(60, -1, 59)]
    [InlineData(60, -7, 48)]
    [InlineData(64, 3, 69)]
    [InlineData(64, 0, 64)]
    public void Step_MovesSeveralDegrees(int pitch, int steps, int expected)
    {
        Assert.Equal(expected, DiatonicStep.Step(pitch, CMajor, steps, OutsideDirection.Up));
    }

    [Fact]
    public void Step_UsesTheRootOfTheScale()
    {
        // E natural minor holds the notes of G major: E F# G A B C D.
        var eMinor = new ScaleChoice(ScaleTable.Find("Natural Minor")!, 4);

        Assert.Equal(66, DiatonicStep.Step(64, eMinor, 1, OutsideDirection.Up));
        Assert.Equal(67, DiatonicStep.Step(66, eMinor, 1, OutsideDirection.Up));
        Assert.Equal(62, DiatonicStep.Step(64, eMinor, -1, OutsideDirection.Up));
    }

    [Fact]
    public void Step_InAPentatonicScaleSkipsTheMissingNotes()
    {
        // A minor pentatonic: A C D E G.
        var aMinorPentatonic = new ScaleChoice(ScaleTable.Find("Minor Pentatonic")!, 9);

        int[] expectedUp = [72, 74, 76, 79, 81];
        int[] start = [69, 72, 74, 76, 79];
        for (int index = 0; index < start.Length; index++)
        {
            Assert.Equal(expectedUp[index], DiatonicStep.Step(start[index], aMinorPentatonic, 1, OutsideDirection.Up));
        }
    }

    [Fact]
    public void Step_EveryScaleEveryRootEveryPitch_MatchesAnIndependentList()
    {
        foreach (Scale scale in ScaleTable.All)
        {
            for (int root = 0; root < 12; root++)
            {
                var choice = new ScaleChoice(scale, root);
                // The scale notes of the whole MIDI range, built from the interval list (not from Contains).
                List<int> notes = Enumerable.Range(0, 128)
                    .Where(pitch => scale.Intervals.Contains(((pitch - root) % 12 + 12) % 12))
                    .ToList();
                for (int index = 5; index < notes.Count - 5; index++)
                {
                    foreach (int steps in new[] { -5, -2, -1, 0, 1, 2, 5 })
                    {
                        Assert.Equal(notes[index + steps], DiatonicStep.Step(notes[index], choice, steps, OutsideDirection.Up));
                    }
                }
            }
        }
    }

    [Theory]
    [InlineData(61, OutsideDirection.Up, 62)]
    [InlineData(61, OutsideDirection.Down, 60)]
    [InlineData(63, OutsideDirection.Up, 64)]
    [InlineData(63, OutsideDirection.Down, 62)]
    [InlineData(66, OutsideDirection.Up, 67)]
    [InlineData(66, OutsideDirection.Down, 65)]
    [InlineData(68, OutsideDirection.Up, 69)]
    [InlineData(68, OutsideDirection.Down, 67)]
    [InlineData(70, OutsideDirection.Up, 71)]
    [InlineData(70, OutsideDirection.Down, 69)]
    public void Snap_MovesAnOutsideNoteToTheNearestScaleNoteInTheStatedDirection(int pitch, OutsideDirection direction, int expected)
    {
        Assert.Equal(expected, DiatonicStep.Snap(pitch, CMajor, direction));
    }

    [Fact]
    public void Snap_LeavesEveryScaleNoteAlone()
    {
        foreach (int pitch in new[] { 60, 62, 64, 65, 67, 69, 71, 72 })
        {
            Assert.Equal(pitch, DiatonicStep.Snap(pitch, CMajor, OutsideDirection.Up));
            Assert.Equal(pitch, DiatonicStep.Snap(pitch, CMajor, OutsideDirection.Down));
        }
    }

    [Fact]
    public void Snap_GapsOfMoreThanOneSemitone_ReachTheNearestNoteInTheDirection()
    {
        // A minor pentatonic has a gap from E (64) to G (67): F and F# are outside.
        var aMinorPentatonic = new ScaleChoice(ScaleTable.Find("Minor Pentatonic")!, 9);

        Assert.Equal(67, DiatonicStep.Snap(65, aMinorPentatonic, OutsideDirection.Up));
        Assert.Equal(64, DiatonicStep.Snap(65, aMinorPentatonic, OutsideDirection.Down));
        Assert.Equal(67, DiatonicStep.Snap(66, aMinorPentatonic, OutsideDirection.Up));
        Assert.Equal(64, DiatonicStep.Snap(66, aMinorPentatonic, OutsideDirection.Down));
    }

    [Fact]
    public void Step_OutsideNoteSnapsFirstThenCountsTheSteps()
    {
        Assert.Equal(64, DiatonicStep.Step(61, CMajor, 1, OutsideDirection.Up));
        Assert.Equal(62, DiatonicStep.Step(61, CMajor, 1, OutsideDirection.Down));
        Assert.Equal(60, DiatonicStep.Step(61, CMajor, -1, OutsideDirection.Up));
        Assert.Equal(59, DiatonicStep.Step(61, CMajor, -1, OutsideDirection.Down));
        Assert.Equal(60, DiatonicStep.Step(61, CMajor, 0, OutsideDirection.Down));
    }

    [Fact]
    public void Step_ChromaticScaleMovesOneSemitone()
    {
        var chromatic = new ScaleChoice(ScaleTable.Find("Chromatic")!, 3);

        Assert.Equal(61, DiatonicStep.Step(60, chromatic, 1, OutsideDirection.Up));
        Assert.Equal(59, DiatonicStep.Step(60, chromatic, -1, OutsideDirection.Up));
    }

    [Fact]
    public void Step_ScaleWithoutNotes_IsRefused()
    {
        var empty = new ScaleChoice(new Scale("Empty", 0), 0);

        Assert.Throws<ArgumentException>(() => DiatonicStep.Step(60, empty, 1, OutsideDirection.Up));
    }

    [Theory]
    [InlineData("\\title \"T\" . :4 3.5 0.4 2.4 3.4 | 0.3 2.3 0.2 1.2 |", 0)]
    [InlineData("\\title \"T\" . \\ks C :4 0.4 2.4 4.4 0.3 | 2.3 4.3 2.2 3.2 |", 2)]
    public void DefaultFor_ClearKey_IsTheMajorScaleOfTheKey(string alphaTex, int expectedRoot)
    {
        var found = KeyFinder.Find(TestSongs.FromAlphaTex(alphaTex));

        ScaleChoice choice = DiatonicStep.DefaultFor(found);

        Assert.Equal("Major", choice.Scale.Name);
        Assert.Equal(expectedRoot, choice.Root);
    }

    [Fact]
    public void DefaultFor_CMajorSong_ShowsMajorFirstWithTheNotesOfAMinorToo()
    {
        var found = KeyFinder.Find(TestSongs.FromAlphaTex("\\title \"T\" . :4 3.5 0.4 2.4 3.4 | 0.3 2.3 0.2 1.2 |"));

        ScaleChoice choice = DiatonicStep.DefaultFor(found);

        Assert.Equal("Major", choice.Scale.Name);
        Assert.Equal("Major", ScaleTable.All[0].Name);
        var aMinor = new ScaleChoice(ScaleTable.Find("Natural Minor")!, 9);
        for (int pitchClass = 0; pitchClass < 12; pitchClass++)
        {
            Assert.Equal(choice.Scale.Contains(choice.Root, pitchClass), aMinor.Scale.Contains(aMinor.Root, pitchClass));
        }
    }

    /// <summary>One equal eighth for each fret of the low E string, all moved up by the same number of semitones.</summary>
    private static KeyResult FoundFor(int[] frets, int moved)
    {
        string notes = string.Join(" ", frets.Select(fret => $"{fret + moved}.6"));
        return KeyFinder.Find(TestSongs.FromAlphaTex($"\\title \"T\" . :8 {notes} |"));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(9)]
    [InlineData(10)]
    [InlineData(11)]
    public void DefaultFor_TiedKeys_PreselectsTheKeyTheNotesCentreOn_AtEveryPitch(int moved)
    {
        // E G A B D, A C D E G and G Bb C D F with equal notes: G, C and Bb.
        Assert.Equal((7 + moved) % 12, DiatonicStep.DefaultFor(FoundFor([0, 3, 5, 7, 10], moved)).Root);
        Assert.Equal((0 + moved) % 12, DiatonicStep.DefaultFor(FoundFor([5, 8, 10, 12, 3], moved)).Root);
        Assert.Equal((10 + moved) % 12, DiatonicStep.DefaultFor(FoundFor([3, 6, 8, 10, 13], moved)).Root);
        // C D E G A B fits the two neighbours C and G equally: the one a fifth lower.
        Assert.Equal((0 + moved) % 12, DiatonicStep.DefaultFor(FoundFor([8, 10, 12, 3, 5, 7], moved)).Root);
    }

    [Fact]
    public void Find_ATie_StillListsEveryTiedKey()
    {
        var found = FoundFor([0, 3, 5, 7, 10], 0);

        Assert.Null(found.Key);
        Assert.Equal("C/Am | D/Bm | G/Em", found.Text);
        Assert.Equal([0, 2, 7], found.Candidates.Select(candidate => candidate.Class));
    }

    [Fact]
    public void DefaultFor_SongWithoutNotes_IsCMajor()
    {
        ScaleChoice choice = DiatonicStep.DefaultFor(KeyResult.NoNotes);

        Assert.Equal("Major", choice.Scale.Name);
        Assert.Equal(0, choice.Root);
    }
}
