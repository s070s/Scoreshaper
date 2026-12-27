using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing.Stage3;

/// <summary>
/// SS-ED3 time signature limits: every beat count 1 to 32 over every note value 1 to 32 is kept by a Guitar Pro save, and no sounding note changes.
/// Common and cut time (the C sign) and a key on one staff are lost by a Guitar Pro save (probe rows BAR-010, BAR-012, BAR-017), so they are not built.
/// </summary>
[Collection(AlphaTabCollection.Name)]
public class Stage3TimeSignatureTests
{
    private const string Song = "\\title \"T\" . \\track \"G\" :4 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 |";
    private static readonly int[] Units = [1, 2, 4, 8, 16, 32];
    private static readonly int[] ExpectedFrets = [5, 6, 7, 8, 5, 6, 7, 8];

    /// <summary>The frets of the notes that sound (a note tied to the one before it is the same sound), in song order.</summary>
    private static List<int> SoundingFrets(Score score) =>
        score.Tracks[0].Staves[0].Bars
            .SelectMany(bar => bar.Voices[0].Beats)
            .SelectMany(beat => beat.Notes)
            .Where(note => !note.IsTieDestination)
            .Select(note => (int)note.Fret)
            .ToList();

    [Fact]
    public void EveryAllowedRatio_IsKeptByASave_AndNoSoundingNoteChanges()
    {
        foreach (int unit in Units)
        {
            for (int beats = 1; beats <= 32; beats++)
            {
                var score = TestSongs.FromAlphaTex(Song);
                if (beats == 4 && unit == 4)
                {
                    continue;
                }

                var result = new TimeSignatureCommand(0, beats, unit).Apply(score);
                Assert.True(result.Success, $"{beats}/{unit}: {result.Message}");

                var reopened = TestSongs.RoundTrip(score);
                Assert.Equal((double)beats, reopened.MasterBars[0].TimeSignatureNumerator);
                Assert.Equal((double)unit, reopened.MasterBars[0].TimeSignatureDenominator);
                Assert.Equal(ExpectedFrets, SoundingFrets(reopened));
                Assert.Equal(EditTestHelper.NoteFacts(score), EditTestHelper.NoteFacts(reopened));
            }
        }
    }

    [Fact]
    public void ARatioOutsideTheLimits_IsRefusedWithAPlainSentence()
    {
        const string sentence = "A time signature has 1 to 32 beats of 1/1, 1/2, 1/4, 1/8, 1/16 or 1/32.";

        Assert.Equal(sentence, new TimeSignatureCommand(0, 33, 4).Apply(TestSongs.FromAlphaTex(Song)).Message);
        Assert.Equal(sentence, new TimeSignatureCommand(0, 0, 4).Apply(TestSongs.FromAlphaTex(Song)).Message);
        Assert.Equal(sentence, new TimeSignatureCommand(0, 4, 64).Apply(TestSongs.FromAlphaTex(Song)).Message);
    }

    [Theory]
    [InlineData("ss")]
    [InlineData("h")]
    public void ASlideOrHammerOnThatTheNewBarsPart_IsTakenOffAndCounted(string mark)
    {
        var score = TestSongs.FromAlphaTex($"\\title \"T\" . \\track \"G\" :8 1.5 1.5 1.5 1.5 1.5 3.6{{{mark}}} 2.5 5.6 |");
        var before = EditTestHelper.SavedContent(score);
        var command = new TimeSignatureCommand(0, 3, 4);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Contains("Dropped 1 slide or hammer-on that lost its next note.", result.Message, StringComparison.Ordinal);
        var parted = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[^1].Notes[0];
        Assert.False(parted.IsHammerPullOrigin);
        Assert.Equal(SlideOutType.None, parted.SlideOutType);
        TestSongs.RoundTrip(score);
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }
}
