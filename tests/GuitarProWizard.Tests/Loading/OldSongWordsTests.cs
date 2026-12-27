using AlphaTab.Model;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Loading;

/// <summary>The words of an old Guitar Pro song that belong to no track.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class OldSongWordsTests
{
    private const string Heading = "Words of the song:";
    private const string Sentence = "The words of this song belong to no track";

    private static byte[] Song(int version, int track, params (int FirstBar, byte[] Text)[] words)
    {
        TestBeat[] beats = [new TestBeat { Notes = [new TestNote(3, 5)] }, new TestBeat { Notes = [new TestNote(3, 7)] }];
        return new OldSongBuilder { Version = version, LyricsTrack = track, Lyrics = words }.Build([beats]);
    }

    private static List<string> WarningsOfARun(byte[] song)
    {
        var warnings = new List<string>();
        SongProcessor.ReadScore(song, warnings, out _, warnsOfNoteRange: false);
        return warnings;
    }

    private static List<Beat> Beats(Score score) => [.. score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats];

    [Theory]
    [InlineData(406)]
    [InlineData(500)]
    [InlineData(510)]
    public void WordsOfNoTrack_GoToTheNotice_AndAreSaidOnce(int version)
    {
        byte[] song = Song(version, 0, (1, "Come and hear\r\nmy lies"u8.ToArray()), (17, "again"u8.ToArray()));

        var score = ScoreReader.Load(song);

        Assert.Equal($"{Heading}\nCome and hear\nmy lies\nFrom bar 17:\nagain", score.Notices);
        Assert.Single(WarningsOfARun(song), warning => warning.StartsWith(Sentence, StringComparison.Ordinal));
        var reopened = TestSongs.RoundTrip(score);
        Assert.Equal(score.Notices, reopened.Notices.ReplaceLineEndings("\n"));
    }

    [Fact]
    public void WordsOfNoTrack_StandAfterTheNoticeOfTheSong()
    {
        var builder = new OldSongBuilder { NoticeLine = "Played live", Lyrics = [(1, "la la"u8.ToArray())] };

        var score = ScoreReader.Load(builder.Build([[new TestBeat { Notes = [new TestNote(3, 5)] }]]));

        Assert.StartsWith("Played live", score.Notices);
        Assert.EndsWith($"\n\n{Heading}\nla la", score.Notices);
    }

    [Fact]
    public void AWindowsLetter_IsReadWithTheCodePageOfThePc()
    {
        var score = ScoreReader.Load(Song(500, 0, (1, [0x63, 0x61, 0x66, 0xE9])), 1252);

        Assert.Equal($"{Heading}\ncaf\u00e9", score.Notices);
    }

    [Fact]
    public void WordsOfATrack_StandUnderItsNotes_AndNowhereElse()
    {
        byte[] song = Song(500, 1, (1, "one two"u8.ToArray()));

        var score = ScoreReader.Load(song);

        Assert.Equal(["one", "two"], Beats(score).Select(beat => beat.Lyrics![0]));
        Assert.DoesNotContain(Heading, score.Notices);
        Assert.DoesNotContain(WarningsOfARun(song), warning => warning.StartsWith(Sentence, StringComparison.Ordinal));
    }

    [Fact]
    public void BlankTexts_GiveNothing()
    {
        byte[] song = Song(500, 0, (1, "  \r\n "u8.ToArray()));

        Assert.Equal("", ScoreReader.Load(song).Notices);
        Assert.DoesNotContain(WarningsOfARun(song), warning => warning.StartsWith(Sentence, StringComparison.Ordinal));
    }

    [Fact]
    public void LyricsOff_KeepsANoticeThatOnlySpeaksOfTheWords()
    {
        const string notice = "Tabbed by me\nWords of the song: J. Smith\n\nMore lines";
        var made = TestSongs.FromAlphaTex("\\track \"G\" :1 3.6 |");
        made.Notices = notice;
        var score = TestSongs.RoundTrip(made);

        OptionalContentFilter.Apply(score, new KeepSettings { Lyrics = false });

        Assert.Equal(notice, score.Notices.ReplaceLineEndings("\n"));
    }

    [Fact]
    public void LyricsOff_TakesOnlyTheAddedWordsOutOfASavedSong()
    {
        var builder = new OldSongBuilder { NoticeLine = "Words of the song: J. Smith", Lyrics = [(1, "la la"u8.ToArray())] };
        var opened = ScoreReader.Load(builder.Build([[new TestBeat { Notes = [new TestNote(3, 5)] }]]));
        var score = TestSongs.RoundTrip(opened);
        Assert.Contains("la la", score.Notices);

        OptionalContentFilter.Apply(score, new KeepSettings { Lyrics = false });

        Assert.Equal("Words of the song: J. Smith", score.Notices.TrimEnd());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ARun_KeepsTheWordsAndTheirSentence_OnlyWithTheLyricsOn(bool keepsLyrics)
    {
        using var folder = new TempFolder("oldwords");
        var settings = BuiltInPresets.Create("Whole songs, one file per track");
        settings.Keep.Lyrics = keepsLyrics;
        settings.Input.InputFolder = Path.Combine(folder.Path, "in");
        settings.Output.OutputFolder = Path.Combine(folder.Path, "out");
        Directory.CreateDirectory(settings.Input.InputFolder);
        File.WriteAllBytes(Path.Combine(settings.Input.InputFolder, "words.gp5"), Song(500, 0, (1, "la la"u8.ToArray())));

        var result = await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);

        var file = result.Files.Single();
        var outputs = file.Parts.Single().Outputs;
        var written = ScoreReader.LoadFile(outputs.Single(path => path.EndsWith(".gp", StringComparison.Ordinal)));
        Assert.Equal(keepsLyrics, written.Notices.Contains(Heading));
        Assert.Equal(keepsLyrics, file.Warnings.Exists(warning => warning.StartsWith(Sentence, StringComparison.Ordinal)));
    }
}
