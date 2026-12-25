using AlphaTab.Model;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Loading;

/// <summary>A .gp3, .gp4 or .gp5 chord can show only its name: the switch of the file, and no box for a chord without finger positions.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class OldChordBoxTests
{
    private static byte[] SongWithChord(int version, byte shown, bool hasNoFrets = false)
    {
        var beat = new TestBeat { ChordShown = shown, HasNoChordFrets = hasNoFrets, Notes = [new TestNote(1, 0)] };
        return new OldSongBuilder { Version = version }.Build([[beat]]);
    }

    private static Chord ChordOf(Score score) => score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Chord!;

    public static TheoryData<int, byte, bool, bool> Cases
    {
        get
        {
            var cases = new TheoryData<int, byte, bool, bool>();
            foreach (int version in new[] { 300, 406, 500, 510 })
            {
                cases.Add(version, 0, false, false);
                cases.Add(version, 1, false, true);
                cases.Add(version, 1, true, false);
            }

            return cases;
        }
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void AChordBox_IsShownAsTheFileSays_AlsoAfterASave(int version, byte shown, bool hasNoFrets, bool expected)
    {
        var score = ScoreReader.Load(SongWithChord(version, shown, hasNoFrets));

        Assert.Equal("Em", ChordOf(score).Name);
        Assert.Equal(expected, ChordOf(score).ShowDiagram);
        var saved = ScoreReader.Load(GuitarProWriter.ToBytes(score));
        Assert.Equal(expected, ChordOf(saved).ShowDiagram);
    }
}
