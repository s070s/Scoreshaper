using System.Globalization;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A paste of two voices makes the voices the target bars do not have, in the same undo step.</summary>
public sealed class PasteVoicesTests
{
    private const string Header = "\\title \"T\" . ";

    // Bar 1 has two voices; bar 2 has voice 1 only.
    private const string OneTwoVoiceBar = Header + ":4 0.6 2.6 3.6 5.6 | r r r r | \\voice :2 0.5 2.5 |";

    private static IEnumerable<SelectedItem> Beats(int bar, int voice, int count, int track = 0) =>
        Enumerable.Range(0, count).Select(beat => new SelectedItem(new BeatPosition(track, 0, bar, voice, beat), null));

    private static List<SelectedItem> TwoVoiceBar(int bar = 0) => [.. Beats(bar, 0, 4), .. Beats(bar, 1, 2)];

    /// <summary>The frets of each beat of a voice with the beat's length, "r" for a rest; "" for a voice the bar does not use.</summary>
    private static string Voice(Score score, int bar, int voice, int track = 0)
    {
        var voices = score.Tracks[track].Staves[0].Bars[bar].Voices;
        return voices.Count <= voice || voices[voice].IsEmpty
            ? ""
            : string.Join(" ", voices[voice].Beats.Select(beat => $"{(beat.Notes.Count == 0 ? "r" : ((int)beat.Notes[0].Fret).ToString(CultureInfo.InvariantCulture))}/{(int)beat.Duration}"));
    }

    private static Score Paste(string song, List<SelectedItem> items, BeatPosition cursor)
    {
        var copied = ClipboardContent.Copy(TestSongs.FromAlphaTex(song), items, out string problem);
        Assert.Equal("", problem);
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(song), new PasteCommand(copied!, cursor));
        EditTestHelper.AssertSavesAsMidi(TestSongs.FromAlphaTex(song), new PasteCommand(copied!, cursor));

        var score = TestSongs.FromAlphaTex(song);
        var history = new EditHistory(score);
        var result = history.Do(new PasteCommand(copied!, cursor));
        Assert.True(result.Success, result.Message);
        Assert.Equal(1, history.UndoSteps);
        return score;
    }

    [Fact]
    public void Paste_ATwoVoiceBarIntoABarWithOneVoice_MakesTheSecondVoice()
    {
        var score = Paste(OneTwoVoiceBar, TwoVoiceBar(), new BeatPosition(0, 0, 1, 0, 0));

        var reopened = TestSongs.RoundTrip(score);
        Assert.Equal("0/4 2/4 3/4 5/4", Voice(reopened, 1, 0));
        Assert.Equal("0/2 2/2", Voice(reopened, 1, 1));
    }

    [Fact]
    public void Paste_TwoVoiceBarsPastTheEnd_AddsTheBarsAndTheirVoices()
    {
        const string song = Header + ":4 0.6 2.6 3.6 5.6 | 7.6 7.6 7.6 7.6 | \\voice :2 0.5 2.5 | 3.5 3.5 |";

        var score = Paste(song, [.. TwoVoiceBar(0), .. TwoVoiceBar(1)], new BeatPosition(0, 0, 1, 0, 0));

        Assert.Equal(3, score.MasterBars.Count);
        Assert.Equal("0/4 2/4 3/4 5/4", Voice(score, 1, 0));
        Assert.Equal("0/2 2/2", Voice(score, 1, 1));
        Assert.Equal("7/4 7/4 7/4 7/4", Voice(score, 2, 0));
        Assert.Equal("3/2 3/2", Voice(score, 2, 1));
    }

    [Fact]
    public void Paste_ATwoVoiceBarIntoAnotherTrack_MakesTheVoiceThere()
    {
        const string song = Header + "\\track \"A\" :4 0.6 2.6 3.6 5.6 | r r r r | \\voice :2 0.5 2.5 | \\track \"B\" :4 r r r r | r r r r |";

        var score = Paste(song, TwoVoiceBar(), new BeatPosition(1, 0, 1, 0, 0));

        Assert.Equal("0/4 2/4 3/4 5/4", Voice(score, 1, 0, track: 1));
        Assert.Equal("0/2 2/2", Voice(score, 1, 1, track: 1));
    }

    [Fact]
    public void Paste_ATwoVoiceHalfBarAtBeatThree_SplitsTheRestOfTheNewVoice()
    {
        List<SelectedItem> firstHalf = [.. Beats(0, 0, 2), .. Beats(0, 1, 1)];

        var score = Paste(OneTwoVoiceBar, firstHalf, new BeatPosition(0, 0, 1, 0, 2));

        Assert.Equal("r/4 r/4 0/4 2/4", Voice(score, 1, 0));
        Assert.Equal("r/2 0/2", Voice(score, 1, 1));
        Assert.Equal("r/2 0/2", Voice(TestSongs.RoundTrip(score), 1, 1));
    }

    [Fact]
    public void Paste_IntoABarWhoseVoiceOneIsOneEmptyQuarter_Works()
    {
        var copied = ClipboardContent.Copy(TestSongs.FromAlphaTex(OneTwoVoiceBar), TwoVoiceBar(), out _);
        var score = TestSongs.FromAlphaTex(OneTwoVoiceBar);
        var voice = score.Tracks[0].Staves[0].Bars[1].Voices[0];
        while (voice.Beats.Count > 1)
        {
            voice.Beats.RemoveAt(voice.Beats.Count - 1);
        }

        voice.Beats[0].IsEmpty = true;
        BarRules.Finish([voice.Bar]);

        var result = new PasteCommand(copied!, new BeatPosition(0, 0, 1, 0, 0)).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("0/4 2/4 3/4 5/4", Voice(score, 1, 0));
    }
}
