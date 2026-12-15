using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing.Stage2;

/// <summary>
/// A Guitar Pro file keeps no text or chord name on an empty beat (the placeholder of a bar with nothing in it; alphaTab writes no
/// voice for it): the save is not refused, the one warning names the bars instead.
/// </summary>
[Collection(AlphaTabCollection.Name)]
public class Stage2EmptyBeatMarksTests
{
    private const string ChordId = "chord-am";

    private static Voice VoiceOf(Score score, int bar) => score.Tracks[0].Staves[0].Bars[bar].Voices[0];

    private static Beat FirstBeat(Score score, int bar) => VoiceOf(score, bar).Beats[0];

    /// <summary>A song of a bar with notes, <paramref name="emptyBars"/> bars with nothing in them (an empty voice, one empty beat) and a last bar with notes.</summary>
    private static Score SongWithEmptyBars(int emptyBars)
    {
        string notes = ":4 3.6 3.6 3.6 3.6 |";
        var score = TestSongs.FromAlphaTex("\\title \"Test\" . " + notes + string.Concat(Enumerable.Repeat(" |", emptyBars)) + " " + notes);
        for (int bar = 1; bar <= emptyBars; bar++)
        {
            Assert.True(VoiceOf(score, bar).IsEmpty, $"bar {bar + 1} is not an empty bar");
        }

        return score;
    }

    private static void AddChordNamedAm(Score score, int[] strings)
    {
        var staff = score.Tracks[0].Staves[0];
        staff.AddChord(ChordId, new Chord { Name = "Am", Staff = staff, Strings = [.. strings] });
    }

    private static (string Problem, string Warning) Save(Score score)
    {
        using var folder = new TempFolder("empty-beat");
        string problem = new SongSaver(isDemo: false).Save(score, Path.Combine(folder.Path, "song.gp"), null, out string warning);
        return (problem, warning);
    }

    [Fact]
    public void TextOnAnEmptyBeat_IsNotRefused_AndTheWarningNamesTheBar()
    {
        var score = SongWithEmptyBars(1);
        FirstBeat(score, 1).Text = "Tabbed by someone";

        var (problem, warning) = Save(score);

        Assert.True(problem.Length == 0, problem);
        Assert.Contains("Text on an empty beat is left out (bar 2)", warning, StringComparison.Ordinal);
        Assert.Equal("Tabbed by someone", FirstBeat(score, 1).Text);
    }

    [Fact]
    public void ChordNameOnAnEmptyBeat_IsNotRefused_AndTheWarningNamesTheBars()
    {
        var score = SongWithEmptyBars(7);
        AddChordNamedAm(score, [0, 1, 2, 2, 0, -1]);
        for (int bar = 1; bar <= 7; bar++)
        {
            FirstBeat(score, bar).ChordId = ChordId;
        }

        var (problem, warning) = Save(score);

        Assert.True(problem.Length == 0, problem);
        Assert.Contains("A chord name on an empty beat or with an empty chord box is left out (bars 2, 3, 4, 5, 6 and 2 more)", warning, StringComparison.Ordinal);
    }

    [Fact]
    public void ChordNameOnAChordBoxWithNoFret_IsNotRefused()
    {
        var score = TestSongs.FromBarFrets(3, 5, 7);
        AddChordNamedAm(score, [-1, -1, -1, -1, -1, -1]);
        FirstBeat(score, 1).ChordId = ChordId;

        var (problem, _) = Save(score);

        Assert.True(problem.Length == 0, problem);
    }

    [Fact]
    public void TextOnANormalBeat_IsStillKept_WithNoWarning()
    {
        var score = TestSongs.FromBarFrets(3, 5, 7);
        FirstBeat(score, 1).Text = "rit.";

        var (problem, warning) = Save(score);

        Assert.True(problem.Length == 0, problem);
        Assert.Equal("", warning);
    }

    [Fact]
    public void TextLostOnANormalBeat_IsStillRefused()
    {
        var score = TestSongs.FromBarFrets(3, 5, 7);
        FirstBeat(score, 1).Text = "rit.";
        using var folder = new TempFolder("empty-beat-refused");
        var withoutText = TestSongs.FromBarFrets(3, 5, 7);

        var saver = new SongSaver(null, null, (_, _) => TestSongs.ToGuitarProBytes(withoutText), false);

        Assert.Equal("The Guitar Pro file would lose the free text in bar 2, so nothing was saved.", saver.Save(score, Path.Combine(folder.Path, "song.gp")));
    }
}
