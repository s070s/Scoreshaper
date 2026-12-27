using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Editing.Stage2.Stage2MarkHelper;

namespace GuitarProWizard.Tests.Editing.Stage2;

/// <summary>The lyrics engine: text split by spaces and hyphens, "_" as an extension, a lone "-" as a skip, placed on the beats with notes of the first voice from a bar on, up to five verses, left-over syllables named, kept by a save and one undo step.</summary>
[Collection(AlphaTabCollection.Name)]
public class LyricsTests
{
    // Bar 1: four notes, bar 2: a note, a rest, a note, a rest, bar 3: two notes.
    private const string Notes = "\\title \"T\" . \\track \"G\" :4 1.6 2.6 3.6 4.6 | 5.6 r 6.6 r | 7.6 8.6 |";

    private static Score Song() => TestSongs.FromAlphaTex(Notes);

    private static IEnumerable<Beat> AllBeats(Score score) => score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats);

    /// <summary>The lines of each beat that has lyrics, by bar and beat ("2.1=la").</summary>
    private static string Lyrics(Score score) => string.Join(";", AllBeats(score).Where(beat => beat.Lyrics is { Count: > 0 })
        .Select(beat => $"{beat.Voice.Bar.Index + 1}.{beat.Index + 1}={string.Join("|", beat.Lyrics!)}"));

    [Theory]
    [InlineData("la le li", new[] { "la", "le", "li" })]
    [InlineData("hel-lo world", new[] { "hel-", "lo", "world" })]
    [InlineData("a\r\nb\tc", new[] { "a", "b", "c" })]
    [InlineData("la _ le", new[] { "la", "_", "le" })]
    [InlineData("la - le", new[] { "la", null, "le" })]
    [InlineData("  ", new string?[0])]
    [InlineData("sha---", new[] { "sha---" })]
    [InlineData("sha---la u--sha---", new[] { "sha---", "la", "u--", "sha---" })]
    [InlineData("ver- - sion,", new[] { "ver-", null, "sion," })]
    [InlineData("te+a rock + roll", new[] { "te a", "rock", "+", "roll" })]
    [InlineData("a-+b c", new[] { "a- b", "c" })]
    public void TheTextIsSplitBySpacesAndHyphens_AnUnderscoreIsKept_AndALoneMinusIsASkip(string text, string?[] expected)
    {
        Assert.Equal(expected, LyricsText.Split(text));
    }

    [Fact]
    public void TheSyllablesGoOnTheBeatsWithNotesFromTheChosenBar_AndRestsAreSkipped()
    {
        var score = Song();

        var result = new SetLyricsCommand(0, 0, 1, "la le li lo").Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("2.1=la;2.3=le;3.1=li;3.2=lo", Lyrics(score));
        Assert.Equal([1, 2], result.ChangedBars);
    }

    [Fact]
    public void ATiedContinuation_GetsNoSyllable()
    {
        var score = Song();
        score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[1].Notes[0].IsTieDestination = true;

        Assert.True(new SetLyricsCommand(0, 0, 0, "la le li").Apply(score).Success);

        Assert.Equal("1.1=la;1.3=le;1.4=li", Lyrics(score));
    }

    [Fact]
    public void ASkipLeavesANoteWithoutASyllable_AndAnExtensionIsKept()
    {
        var score = Song();

        Assert.True(new SetLyricsCommand(0, 0, 0, "la - _ le").Apply(score).Success);

        Assert.Equal("1.1=la;1.3=_;1.4=le", Lyrics(score));
    }

    [Fact]
    public void SyllablesWithNoNoteLeft_AreListedInAPlainSentence_AndLeftOut()
    {
        var score = Song();

        var result = new SetLyricsCommand(0, 0, 2, "a b c d").Apply(score);

        Assert.True(result.Success);
        Assert.Equal("2 syllables have no note left to go on, so they were left out: \"c\", \"d\".", result.Message);
        Assert.Equal("3.1=a;3.2=b", Lyrics(score));
    }

    [Fact]
    public void SyllablesWithAccents_AndAHyphenatedWord_SurviveASaveAndReopen_AndUndoPutsTheSongBack()
    {
        var score = Song();

        string applied = AssertKeptByASaveAndUndoneByUndo(score, new SetLyricsCommand(0, 0, 0, "é-té à Noël ça-va über"), Lyrics);

        Assert.Equal("1.1=é-;1.2=té;1.3=à;1.4=Noël;2.1=ça-;2.3=va;3.1=über", applied);
    }

    [Fact]
    public void ASyllableOf200Characters_IsKept_AndOneOf201_IsRefused()
    {
        var score = Song();
        string longest = new('a', LyricsText.MostCharacters);

        Assert.True(new SetLyricsCommand(0, 0, 0, longest).Apply(score).Success);
        Assert.Equal($"1.1={longest}", Lyrics(TestSongs.RoundTrip(score)));
        var refused = new SetLyricsCommand(0, 0, 0, longest + "a").Apply(score);
        Assert.False(refused.Success);
        Assert.StartsWith("A syllable can have at most 200 characters; \"aaaaaaaaaaaa…\" has 201.", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ANewTextReplacesTheVerseFromTheBarOn_AndTheBarsBeforeStay()
    {
        var score = Song();
        Assert.True(new SetLyricsCommand(0, 0, 0, "a b c d e f g h").Apply(score).Success);

        var change = new SetLyricsCommand(0, 0, 1, "x");
        Assert.True(change.Apply(score).Success);

        Assert.Equal("1.1=a;1.2=b;1.3=c;1.4=d;2.1=x", Lyrics(score));
        Assert.Equal("Change lyrics", change.Description);
        change.Undo(score);
        Assert.Equal("1.1=a;1.2=b;1.3=c;1.4=d;2.1=e;2.3=f;3.1=g;3.2=h", Lyrics(score));
    }

    [Fact]
    public void AnEmptyText_ClearsTheVerse_AndAnEmptyVerseIsRefused()
    {
        var score = Song();
        Assert.True(new SetLyricsCommand(0, 0, 0, "a b").Apply(score).Success);

        var clear = new SetLyricsCommand(0, 0, 0, "");
        Assert.True(clear.Apply(score).Success);

        Assert.Equal("", Lyrics(score));
        Assert.Equal("Clear lyrics", clear.Description);
        Assert.Equal("Verse 1 has no lyrics from bar 1 to clear.", new SetLyricsCommand(0, 0, 0, "").Apply(score).Message);
    }

    [Fact]
    public void ABeatKeepsTheOtherVerses_WhenOneVerseChanges()
    {
        var score = Song();
        Assert.True(new SetLyricsCommand(0, 0, 0, "a b").Apply(score).Success);
        Assert.True(new SetLyricsCommand(0, 1, 0, "c d").Apply(score).Success);

        Assert.True(new SetLyricsCommand(0, 0, 0, "").Apply(score).Success);

        Assert.Equal("1.1=|c;1.2=|d", Lyrics(score));
    }

    [Fact]
    public void TheTextOfAVerse_IsReadBackOneLineForEachBar_AndGivesTheSameSyllablesAgain()
    {
        var score = Song();
        var staff = score.Tracks[0].Staves[0];
        Assert.True(new SetLyricsCommand(0, 0, 0, "hel-lo my - friend _ ok").Apply(score).Success);

        string text = LyricsText.Read(staff, 0, 0);

        Assert.Equal("hel-lo my -\r\nfriend _\r\nok", text);
        Assert.Equal(LyricsText.Split("hel-lo my - friend _ ok"), LyricsText.Split(text));
        Assert.Equal("friend _", LyricsText.Read(staff, 0, 1).Split("\r\n")[0]);
    }

    [Theory]
    [InlineData(-1, 0, "A verse is a number from 1 to 5.")]
    [InlineData(5, 0, "A verse is a number from 1 to 5.")]
    [InlineData(0, 3, "There is no bar 4.")]
    public void AVerseOrBarOutsideTheSong_IsRefused(int verse, int bar, string sentence)
    {
        var score = Song();

        Assert.Equal(sentence, new SetLyricsCommand(0, verse, bar, "la").Apply(score).Message);
    }

    /// <summary>Puts one syllable on each place ("bar.beat", counted from 1), as an opened file has them.</summary>
    private static void Put(Score score, int verse, params (string Place, string Text)[] syllables)
    {
        foreach (var (place, text) in syllables)
        {
            var beat = AllBeats(score).Single(candidate => $"{candidate.Voice.Bar.Index + 1}.{candidate.Index + 1}" == place);
            LyricsText.SetLine(beat, verse, text);
        }
    }

    [Fact]
    public void AHyphenOnANoteOfItsOwn_IsAWordInTheText_AndEveryWordStaysOnItsNote()
    {
        var score = Song();
        Put(score, 0, ("1.1", "ver-"), ("1.2", "-"), ("1.3", "sion,"), ("1.4", "ware"));

        string text = LyricsText.Read(score.Tracks[0].Staves[0], 0, 0);

        Assert.Equal("ver- - sion, ware", text);
        Assert.True(new SetLyricsCommand(0, 0, 0, text.Replace("ver-", "VER-")).Apply(score).Success);
        Assert.Equal("1.1=VER-;1.2=-;1.3=sion,;1.4=ware", Lyrics(score));
    }

    [Fact]
    public void TwoWordsOnOneNote_AreReadWithAPlus_AndStayTogetherWhenAnotherWordChanges()
    {
        var score = Song();
        Put(score, 0, ("1.1", "oh"), ("1.2", "te a"), ("1.3", "for"), ("1.4", "two"));

        string text = LyricsText.Read(score.Tracks[0].Staves[0], 0, 0);

        Assert.Equal("oh te+a for two", text);
        Assert.True(new SetLyricsCommand(0, 0, 0, text.Replace("oh", "ah")).Apply(score).Success);
        Assert.Equal("1.1=ah;1.2=te a;1.3=for;1.4=two", Lyrics(score));
    }

    // A repeat with two endings, a tie (bar 1, beat 2), rests (bar 2), two verses: long syllables, hyphens of their own (also first in a bar, several in a row and at the end), a melisma and two words on a note.
    private static Score SongWithHyphensInTwoVerses()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" \\ro :4 1.6 -.6 3.6 4.6 | \\ae 1 \\rc 2 5.6 r 6.6 r | \\ae 2 7.6 8.6 9.6 10.6 | 1.6 2.6 3.6 4.6 |");
        Put(score, 0, ("1.1", "hello"), ("1.2", "b"), ("1.3", "u--"), ("1.4", "sha---"), ("2.1", "ver-"), ("2.3", "-"), ("3.1", "-"), ("3.2", "-"), ("3.3", "sion,"), ("3.4", "ware"),
            ("4.1", "_"), ("4.3", "te a"), ("4.4", "-"));
        Put(score, 1, ("1.1", "un"), ("1.4", "deux-"), ("2.1", "trois"), ("3.1", "_"), ("4.4", "fin"));
        return score;
    }

    [Fact]
    public void ChangingOneWord_LeavesEveryOtherWordAndHyphenOfBothVersesOnItsNote_AndUndoPutsThemBack()
    {
        var score = SongWithHyphensInTwoVerses();
        var staff = score.Tracks[0].Staves[0];
        string before = Lyrics(score);
        byte[] bytesBefore = TestSongs.ToGuitarProBytes(score);
        string text = LyricsText.Read(staff, 0, 0);
        Assert.Equal("hello b u--sha---\r\nver- -\r\n- - sion, ware\r\n_ - te+a -", text);

        var first = new SetLyricsCommand(0, 0, 0, text.Replace("hello", "hi"));
        Assert.True(first.Apply(score).Success);
        var second = new SetLyricsCommand(0, 1, 0, LyricsText.Read(staff, 1, 0));
        // Verse 2 as it was read changes nothing, so it is refused and no word of it moves.
        Assert.Equal("These words change nothing.", second.Apply(score).Message);

        Assert.Equal(before.Replace("hello", "hi"), Lyrics(score));
        first.Undo(score);
        Assert.Equal(before, Lyrics(score));
        Assert.Equal(bytesBefore, TestSongs.ToGuitarProBytes(score));
    }

    [Fact]
    public void ATextWithAControlCharacter_IsRefused()
    {
        var score = Song();

        Assert.False(new SetLyricsCommand(0, 0, 0, "la\u0001").Apply(score).Success);
        Assert.Equal("", Lyrics(score));
    }

    // Words under a held note (bar 1, beat 2) and on a rest (bar 2, beat 2), as an opened Guitar Pro file has them.
    private static Score SongWithWordsOnATieAndARest()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" :4 1.6 -.6 3.6 4.6 | 5.6 r 6.6 r | 7.6 8.6 |");
        var beats = AllBeats(score).ToList();
        LyricsText.SetLine(beats[0], 0, "a");
        LyricsText.SetLine(beats[1], 0, "b");
        LyricsText.SetLine(beats[2], 0, "c");
        LyricsText.SetLine(beats[3], 0, "d");
        LyricsText.SetLine(beats[5], 0, "x");
        return ScoreReader.Load(GuitarProWriter.ToBytes(score));
    }

    private const string WordsOfThatSong = "1.1=a;1.2=b;1.3=c;1.4=d;2.2=x";

    [Fact]
    public void WordsOnHeldNotesAndRests_AreInTheText_AndStayWhenAnotherWordChanges()
    {
        var score = SongWithWordsOnATieAndARest();
        Assert.Equal(WordsOfThatSong, Lyrics(score));

        string text = LyricsText.Read(score.Tracks[0].Staves[0], 0, 0);
        Assert.Equal("a b c d\r\n- x", text);
        var command = new SetLyricsCommand(0, 0, 0, text.Replace("d", "e"));
        Assert.True(command.Apply(score).Success);

        Assert.Equal("1.1=a;1.2=b;1.3=c;1.4=e;2.2=x", Lyrics(score));
        command.Undo(score);
        Assert.Equal(WordsOfThatSong, Lyrics(score));
    }

    [Fact]
    public void AnEmptyBox_TakesTheWordsOnHeldNotesAndRestsOffToo_AndUndoBringsThemBack()
    {
        var score = SongWithWordsOnATieAndARest();
        var command = new SetLyricsCommand(0, 0, 0, "");

        Assert.True(command.Apply(score).Success);

        Assert.Equal("", Lyrics(score));
        command.Undo(score);
        Assert.Equal(WordsOfThatSong, Lyrics(score));
    }

    // A grace note before the first of four quarter notes.
    private const string GraceNotes = "\\title \"T\" . \\track \"G\" :4 1.6.8{gr} 2.6.4 3.6 4.6 5.6 |";

    [Fact]
    public void WordsAreNotPutOnAGraceNote()
    {
        var score = TestSongs.FromAlphaTex(GraceNotes);

        Assert.True(new SetLyricsCommand(0, 0, 0, "1 2 3").Apply(score).Success);

        Assert.Equal("1.2=1;1.3=2;1.4=3", Lyrics(score));
    }

    [Fact]
    public void AGraceNoteWithAWord_IsInTheText_KeepsItWhenAnotherWordChanges_AndTheSameTextChangesNothing()
    {
        var score = TestSongs.FromAlphaTex(GraceNotes);
        Put(score, 0, ("1.1", "ta"), ("1.3", "ke"));
        string text = LyricsText.Read(score.Tracks[0].Staves[0], 0, 0);
        Assert.Equal("ta - ke", text);

        Assert.Equal("These words change nothing.", new SetLyricsCommand(0, 0, 0, text).Apply(score).Message);
        Assert.True(new SetLyricsCommand(0, 0, 0, text.Replace("ke", "ko")).Apply(score).Success);

        Assert.Equal("1.1=ta;1.3=ko", Lyrics(score));
    }
}
