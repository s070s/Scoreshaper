using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Library;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Library;

[Collection(AlphaTabCollection.Name)]
public sealed class LibraryTests
{
    [Fact]
    public void ExactCopies_FindsOnlyIdenticalFiles()
    {
        using var temp = new TempFolder("copies");
        string first = Path.Combine(temp.Path, "a.gp");
        string copy = Path.Combine(temp.Path, "b.gp");
        string sameSizeOther = Path.Combine(temp.Path, "c.gp");
        File.WriteAllBytes(first, [1, 2, 3, 4]);
        File.WriteAllBytes(copy, [1, 2, 3, 4]);
        File.WriteAllBytes(sameSizeOther, [1, 2, 3, 5]);

        var copies = ExactCopies.Find([first, copy, sameSizeOther]);

        Assert.Equal(first, Assert.Single(copies).Value);
        Assert.Equal(copy, copies.Keys.Single());
    }

    [Fact]
    public void Facts_CountTempoLengthAndLevel()
    {
        // 2 bars of 4/4 at 120 BPM = 4 seconds; 8 quarter notes = 2 notes per second; one technique (bends).
        var score = TestSongs.FromAlphaTex("\\title \"Riff\" \\artist \"Band\" \\tempo 120 . :4 3.6{b (0 4)} 5.6 3.6 5.6 | 3.6 5.6 3.6 5.6 |");

        var facts = SongFacts.Read(score);

        Assert.Equal("Riff", facts.Title);
        Assert.Equal("Band", facts.Artist);
        Assert.Equal(120, facts.MainTempo);
        Assert.Equal(4, facts.LengthSeconds, 3);
        Assert.Equal(2, facts.NotesPerSecond, 3);
        Assert.Equal(["Bends"], facts.Techniques);
        Assert.Equal(2, facts.Level);
        Assert.Equal("Standard", Assert.Single(facts.TuningNames));
    }

    [Theory]
    [InlineData(0, 0, 1)]
    [InlineData(2, 1, 2)]
    [InlineData(8, 4, 6)]
    [InlineData(30, 11, 10)]
    public void Level_FollowsTheFormula(double notesPerSecond, int techniques, int level) =>
        Assert.Equal(level, SongLevel.Rate(notesPerSecond, techniques));

    [Fact]
    public void Fingerprint_IsTheSameForTheSameMusicInAnotherFile()
    {
        var score = TrackSongs.GuitarBassDrums();
        var reopened = TestSongs.RoundTrip(score);
        var different = TrackSongs.TwoGuitars();

        Assert.Equal(SongFacts.Read(score).MusicFingerprint, SongFacts.Read(reopened).MusicFingerprint);
        Assert.NotEqual(SongFacts.Read(score).MusicFingerprint, SongFacts.Read(different).MusicFingerprint);
    }

    [Fact]
    public void Filter_ChecksTuningKeyTempoAndLevel()
    {
        var facts = SongFacts.Read(TestSongs.FromAlphaTex("\\title \"T\" \\tempo 100 . :4 3.5 0.4 2.4 3.4 | 0.3 2.3 0.2 1.2 |"));

        Assert.Equal("", new SongFilter(new LibrarySettings { Tunings = "E standard", Keys = "C/Am", MaximumTempo = 100 }).Check(facts));
        Assert.Contains("tuning filter", new SongFilter(new LibrarySettings { Tunings = "Drop D" }).Check(facts));
        Assert.Contains("key filter", new SongFilter(new LibrarySettings { Keys = "G/Em" }).Check(facts));
        Assert.Contains("tempo filter", new SongFilter(new LibrarySettings { MinimumTempo = 120 }).Check(facts));
        Assert.Contains("level filter", new SongFilter(new LibrarySettings { MinimumLevel = 5 }).Check(facts));
    }

    [Fact]
    public void PracticeSpeeds_ReadsAndChecksTheList()
    {
        Assert.True(PracticeSpeeds.TryParse("100, 70 85%", out var speeds, out _));
        Assert.Equal([70, 85, 100], speeds);
        Assert.False(PracticeSpeeds.TryParse("5", out _, out _));
        Assert.False(PracticeSpeeds.TryParse("", out _, out _));
    }

    [Fact]
    public void TempoScaler_ChangesTemposOnlyWhileWriting()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" \\tempo 120 . :4 3.6 r r r | \\tempo 100 3.6 r r r |");
        double during = 0;

        TempoScaler.WithSpeed(score, 50, () => during = score.MasterBars[1].TempoAutomations[0].Value);

        Assert.Equal(50, during);
        Assert.Equal(100, score.MasterBars[1].TempoAutomations[0].Value);
        Assert.Equal(120, score.Tempo);
    }

    [Fact]
    public void TempoScaler_RoundsStartAtTheirSpeed()
    {
        var part = TestSongs.FromAlphaTex("\\title \"T\" \\tempo 100 . :4 3.6 r r r | 3.6 r r r | 3.6 r r r | 3.6 r r r |");

        TempoScaler.ApplyRounds(part, 2, [50, 100]);

        Assert.Equal(50, part.MasterBars[0].TempoAutomations[0].Value);
        Assert.Equal(100, part.MasterBars[2].TempoAutomations[0].Value);
    }

    [Fact]
    public void Catalog_WritesCsvAndHtml()
    {
        using var temp = new TempFolder("catalog");
        var report = new Core.Batch.FileReport
        {
            RelativePath = "song <1>.gp",
            Facts = SongFacts.Read(TrackSongs.GuitarBassDrums()),
        };

        CatalogWriter.Write(temp.Path, [report]);

        string csv = File.ReadAllText(Path.Combine(temp.Path, CatalogWriter.CsvFileName));
        string html = File.ReadAllText(Path.Combine(temp.Path, CatalogWriter.HtmlFileName));
        Assert.Contains("\"song <1>.gp\"", csv);
        Assert.Contains("song &lt;1&gt;.gp", html);
    }
}
