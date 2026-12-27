using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Pitch;

[Collection(AlphaTabCollection.Name)]
public sealed class KeyTests
{
    [Theory]
    [InlineData("C/Am", 0, 0)]
    [InlineData("G", 7, 1)]
    [InlineData("Em", 7, 1)]
    [InlineData("Gb/Ebm", 6, -6)]
    [InlineData("F#m", 9, 3)]
    [InlineData("bb", 10, -2)]
    public void TryParse_ReadsKeyNames(string text, int keyClass, int signature)
    {
        Assert.True(KeyNames.TryParse(text, out MusicalKey key));
        Assert.Equal(keyClass, key.Class);
        Assert.Equal(signature, key.Signature);
    }

    [Theory]
    [InlineData("C/Em")]
    [InlineData("H")]
    [InlineData("")]
    [InlineData("Bridge")]
    public void TryParse_RejectsWrongKeys(string text) => Assert.False(KeyNames.TryParse(text, out _));

    [Fact]
    public void Text_PutsTheMajorKeyFirst()
    {
        Assert.Equal("C/Am", KeyNames.UsualKey(0).Text);
        Assert.Equal("Eb/Cm", KeyNames.UsualKey(3).Text);
        Assert.Equal("F#/D#m", KeyNames.UsualKey(6).Text);
        Assert.Equal("Bb/Gm", KeyNames.UsualKey(10).Text);
    }

    [Fact]
    public void Shift_KeepsFlatSpellingForSixAccidentals()
    {
        Assert.Equal("Gb/Ebm", KeyNames.Shift(new MusicalKey(5, -1), 1).Text);
        Assert.Equal("F#/D#m", KeyNames.Shift(new MusicalKey(7, 1), -1).Text);
        Assert.Equal("D/Bm", KeyNames.Shift(new MusicalKey(0, 0), 2).Text);
    }

    [Fact]
    public void Find_CMajorScale_IsCertain()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 3.5 0.4 2.4 3.4 | 0.3 2.3 0.2 1.2 |");

        var key = KeyFinder.Find(score);

        Assert.Equal("C/Am", key.Text);
        Assert.False(key.IsUnclear);
        Assert.Equal(1.0, key.Coverage);
    }

    [Fact]
    public void Find_PentatonicRiff_ListsEveryTiedKey()
    {
        // B minor pentatonic: B D E F# A fits D/Bm, G/Em and A/F#m equally; the file has no matching key signature.
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 7.6 10.6 7.5 9.5 | 7.4 9.4 7.3 r |");

        var key = KeyFinder.Find(score);

        Assert.True(key.IsUnclear);
        Assert.Equal("D/Bm | G/Em | A/F#m", key.Text);
    }

    [Theory]
    [InlineData("\\ks G")]
    [InlineData("\\ks F")]
    public void Find_TieIsNeverSettledByTheKeySignature(string signature)
    {
        var score = TestSongs.FromAlphaTex($"\\title \"T\" . {signature} :4 7.6 10.6 7.5 9.5 | 7.4 9.4 7.3 r |");

        Assert.True(KeyFinder.Find(score).IsUnclear);
    }

    [Theory]
    [InlineData("")]
    [InlineData("\\ks C")]
    public void Find_CPentatonicRiff_IsTiedWithOrWithoutASignature(string signature)
    {
        // C D E G A fits C/Am, F/Dm and G/Em equally; a missing or default signature must not pick one.
        var score = TestSongs.FromAlphaTex($"\\title \"T\" . {signature} :4 3.5 0.4 2.4 0.3 | 2.3 3.5 0.4 2.4 |");

        var key = KeyFinder.Find(score);

        Assert.True(key.IsUnclear);
        Assert.Equal("C/Am | F/Dm | G/Em", key.Text);
    }

    [Fact]
    public void Find_TwelveNoteSong_IsTiedBetweenEveryKey()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 0.6 1.6 2.6 3.6 | 4.6 5.6 6.6 7.6 | 8.6 9.6 10.6 11.6 |");

        var key = KeyFinder.Find(score);

        Assert.True(key.IsUnclear);
        Assert.Equal(12, key.Candidates.Count);
    }

    [Fact]
    public void Find_ClearDMajorSong_StaysDBmUnderASignatureOfC()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\ks C :4 0.4 2.4 4.4 0.3 | 2.3 4.3 2.2 3.2 |");

        var key = KeyFinder.Find(score);

        Assert.False(key.IsUnclear);
        Assert.Equal("D/Bm", key.Text);
    }

    [Theory]
    [InlineData("")]
    [InlineData("\\ks C")]
    public void Planner_ToKey_DoesNotMoveATiedSong(string signature)
    {
        var score = TestSongs.FromAlphaTex($"\\title \"T\" . {signature} :4 3.5 0.4 2.4 0.3 | 2.3 3.5 0.4 2.4 |");
        var settings = new PitchSettings { Mode = TransposeMode.ToKey, TargetKey = "D/Bm" };

        var planned = PitchPlanner.Plan(score, KeyFinder.Find(score), settings, "");

        Assert.Contains("Key unclear", planned.NeedsKeyChoice);
        Assert.Equal(0, planned.Plan.Semitones);
    }

    [Fact]
    public void Planner_ToKey_SaysWhenTheSongIsAlreadyInTheKey()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 3.5 0.4 2.4 3.4 | 0.3 2.3 0.2 1.2 |");
        var settings = new PitchSettings { Mode = TransposeMode.ToKey, TargetKey = "C/Am" };

        var planned = PitchPlanner.Plan(score, KeyFinder.Find(score), settings, "");

        Assert.Equal(0, planned.Plan.Semitones);
        Assert.Contains("Already in C/Am", planned.Warnings);
    }

    [Fact]
    public void Find_TieNamesTheKeySignatureOnlyWhenTheFileReallyHasOne()
    {
        string notes = ":4 7.6 10.6 7.5 9.5 | 7.4 9.4 7.3 r |";
        var matching = KeyFinder.Find(TestSongs.FromAlphaTex($"\\title \"T\" . \\ks G {notes}"));
        var other = KeyFinder.Find(TestSongs.FromAlphaTex($"\\title \"T\" . \\ks F {notes}"));
        var none = KeyFinder.Find(TestSongs.FromAlphaTex($"\\title \"T\" . {notes}"));

        Assert.Equal("G/Em", matching.FileSignatureKey?.Text);
        Assert.Null(other.FileSignatureKey);
        Assert.Null(none.FileSignatureKey);
        Assert.True(matching.IsUnclear);
    }

    [Fact]
    public void FitText_ListsTheTiedKeys()
    {
        var three = KeyFinder.Find(TestSongs.FromAlphaTex("\\title \"T\" . :4 3.5 0.4 2.4 0.3 | 2.3 3.5 0.4 2.4 |"));
        var all = KeyFinder.Find(TestSongs.FromAlphaTex("\\title \"T\" . :4 0.6 1.6 2.6 3.6 | 4.6 5.6 6.6 7.6 | 8.6 9.6 10.6 11.6 |"));
        var clear = KeyFinder.Find(TestSongs.FromAlphaTex("\\title \"T\" . :4 3.5 0.4 2.4 3.4 | 0.3 2.3 0.2 1.2 |"));

        Assert.Equal("fits C/Am, F/Dm and G/Em equally or almost equally well", three.FitText);
        Assert.Equal("fits all 12 keys equally or almost equally well", all.FitText);
        Assert.Equal("", clear.FitText);
    }

    /// <summary>Whole notes on C D E G A B, which C/Am and G/Em share, then the bar that decides between the two.</summary>
    private static KeyResult CloseSong(int sharedBars, string lastBar)
    {
        string[] shared = [":1 3.5", ":1 5.5", ":1 7.5", ":1 10.5", ":1 12.5", ":1 14.5"];
        var bars = Enumerable.Range(0, sharedBars).Select(bar => shared[bar % shared.Length]);
        return KeyFinder.Find(TestSongs.FromAlphaTex($"\\title \"T\" . {string.Join(" | ", bars)} | {lastBar} |"));
    }

    [Fact]
    public void Find_AKeyBehindByATenthOfAPercent_IsListedAfterTheBestOne()
    {
        // One sixteenth of F# among 66 whole notes: C/Am is 0.1 percent behind G/Em.
        var key = CloseSong(66, ":16 2.6 r r r r r r r r r r r r r r r");

        Assert.True(key.IsUnclear);
        Assert.Equal("G/Em | C/Am", key.Text);
        Assert.Equal("fits G/Em and C/Am equally or almost equally well", key.FitText);
        var settings = new PitchSettings { Mode = TransposeMode.ToKey, TargetKey = "D/Bm" };
        var planned = PitchPlanner.Plan(TestSongs.FromAlphaTex("\\title \"T\" . r |"), key, settings, "");
        Assert.Contains("Key unclear", planned.NeedsKeyChoice);
        Assert.Equal(0, planned.Plan.Semitones);
    }

    [Fact]
    public void Find_AKeyBehindByOnePercent_IsNotListed()
    {
        // One whole note of F# after 99 others: G/Em is 1 percent ahead.
        var key = CloseSong(99, ":1 2.6");

        Assert.False(key.IsUnclear);
        Assert.Equal("G/Em", key.Text);
    }

    [Fact]
    public void SheetKeyText_PrintsTheFoundKeyAndLeavesOutATie()
    {
        var found = new MusicalKey(2, 2);

        Assert.Equal("Key D/Bm", KeyFinder.SheetKeyText(found, 2));
        Assert.Equal("Key D/Bm (found from the notes)", KeyFinder.SheetKeyText(found, 0));
        Assert.Equal("", KeyFinder.SheetKeyText(null, 0));
        var tied = KeyFinder.Find(TestSongs.FromAlphaTex("\\title \"T\" . :4 3.5 0.4 2.4 0.3 | 2.3 3.5 0.4 2.4 |"));
        Assert.Equal("", KeyFinder.SheetKeyText(tied.Key, 0));
    }

    [Fact]
    public void KeyChoice_IsForgottenWhenTheSongFileChanges()
    {
        using var temp = new TempFolder("keychoice");
        string song = Path.Combine(temp.Path, "riff.gp");
        File.WriteAllText(song, "one");
        var choice = new KeyChoice { File = "riff.gp", Key = "G/Em", Stamp = KeyChoice.StampOf(song) };
        var legacyChoice = new KeyChoice { File = "riff.gp", Key = "G/Em" };

        Assert.True(choice.IsCurrentFor(song));
        File.WriteAllText(song, "changed");

        Assert.False(choice.IsCurrentFor(song));
        Assert.True(legacyChoice.IsCurrentFor(song));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3600)]
    public void KeyChoice_StaysWhenOnlyTheTimeOfTheSongFileChanges(int seconds)
    {
        using var temp = new TempFolder("keychoice");
        string song = Path.Combine(temp.Path, "riff.gp");
        File.WriteAllText(song, "one");
        var choice = new KeyChoice { File = "riff.gp", Key = "G/Em", Stamp = KeyChoice.StampOf(song) };

        File.SetLastWriteTimeUtc(song, File.GetLastWriteTimeUtc(song).AddSeconds(seconds));

        Assert.True(choice.IsCurrentFor(song));
    }

    [Fact]
    public void KeyChoice_IsForgottenForOtherContentOfTheSameSize_AndTimeStampsStillCount()
    {
        using var temp = new TempFolder("keychoice");
        string song = Path.Combine(temp.Path, "riff.gp");
        File.WriteAllText(song, "one");
        var time = File.GetLastWriteTimeUtc(song);
        var choice = new KeyChoice { File = "riff.gp", Key = "G/Em", Stamp = KeyChoice.StampOf(song) };
        var stampWithTime = new KeyChoice { File = "riff.gp", Key = "G/Em", Stamp = $"3-{time.Ticks}" };

        Assert.True(stampWithTime.IsCurrentFor(song));
        File.WriteAllText(song, "two");
        File.SetLastWriteTimeUtc(song, time);

        Assert.False(choice.IsCurrentFor(song));
    }

    [Fact]
    public void Planner_SaysWhenAKeyChosenEarlierIsUsed()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 7.6 10.6 7.5 9.5 | 7.4 9.4 7.3 r |");
        var settings = new PitchSettings { Mode = TransposeMode.ToKey, TargetKey = "C/Am" };

        var planned = PitchPlanner.Plan(score, KeyFinder.Find(score), settings, "G/Em");

        Assert.Contains("key chosen earlier: G/Em", planned.Warnings);
    }

    [Fact]
    public void Find_PitchesWinOverTheKeySignature()
    {
        // C major notes written under a two-sharp signature: the notes decide.
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\ks D :4 3.5 0.4 2.4 3.4 | 0.3 2.3 0.2 1.2 |");

        Assert.Equal("C/Am", KeyFinder.Find(score).Text);
    }

    [Fact]
    public void Find_UsesTheFileSpellingWhenItNamesTheSameKey()
    {
        // Gb major notes: Gb Ab Bb Cb Db Eb F; the file says 6 flats, so Gb/Ebm and not F#/D#m.
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\ks Gb :4 2.6 4.6 6.6 2.5 | 4.5 6.5 3.4 r |");

        Assert.Equal("Gb/Ebm", KeyFinder.Find(score).Text);
    }

    [Fact]
    public void Find_LeavesOutDrumsAndDeadNotes()
    {
        var score = TrackSongs.Build(
            "\\track \"Guitar\" :4 3.5 0.4 2.4 3.4 | 0.3 2.3 0.2 1.2 |",
            "\\track \"Drums\" \\instrument percussion :4 37 39 42 44 | 46 49 51 54 |");

        Assert.Equal("C/Am", KeyFinder.Find(score).Text);
        Assert.False(KeyFinder.Find(TrackSongs.Build("\\track \"Drums\" \\instrument percussion :4 36 38 r r |")).HasNotes);
    }

    [Fact]
    public void Find_WeighsNotesByHowLongTheySound()
    {
        // Mostly C major with one short F#: C/Am wins and the fit is below 100%.
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :2 3.5 0.4 | :2 2.4 3.4 | :2 0.3 2.3 | :2 0.2 3.2 | :16 2.6 r r r :4 r r r |");

        var key = KeyFinder.Find(score);

        Assert.Equal("C/Am", key.Text);
        Assert.True(key.Coverage < 1);
    }

    [Theory]
    [InlineData(0, 2, TransposeDirection.Nearest, 2)]
    [InlineData(0, 7, TransposeDirection.Nearest, -5)]
    [InlineData(0, 6, TransposeDirection.Nearest, 6)]
    [InlineData(0, 7, TransposeDirection.Up, 7)]
    [InlineData(0, 2, TransposeDirection.Down, -10)]
    [InlineData(4, 4, TransposeDirection.Down, 0)]
    public void Distance_FollowsTheDirection(int from, int to, TransposeDirection direction, int expected) =>
        Assert.Equal(expected, PitchPlanner.Distance(from, to, direction));

    [Fact]
    public void Find_CountsTheNotesThatPercentBarsPlayAgain()
    {
        // F sounds for a quarter in bar 1 and again in the seven percent bars; F sharp only for two quarters in bar 9.
        string percentBars = string.Join(" | ", Enumerable.Repeat("r.1", 7));
        var score = TestSongs.FromAlphaTex($"\\title \"T\" . :4 1.1 r r r | {percentBars} | :2 2.1 :16 1.2 3.2 0.1 3.1 5.1 7.1 8.1 10.1 |");
        foreach (var bar in score.Tracks[0].Staves[0].Bars.Skip(1).Take(7))
        {
            bar.SimileMark = AlphaTab.Model.SimileMark.Simple;
        }

        var time = KeyFinder.PitchClassTime(score);
        const long quarterTicks = 960;
        Assert.Equal([8 * quarterTicks, 2 * quarterTicks], [time[5], time[6]]);
        // Db holds F, F sharp (as Gb) and C, half a quarter more than C major holds.
        Assert.Equal("Db/Bbm", KeyFinder.Find(score).Text);
    }
}
