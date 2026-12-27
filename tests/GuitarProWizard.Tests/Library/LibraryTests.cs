using AlphaTab.Model;
using GuitarProWizard.Core.Batch;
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

    [Fact]
    public void Facts_ALeftHandTap_IsListedAsTapping()
    {
        var score = TestSongs.FromAlphaTex("\\title \"Tap\" . :4 3.6 5.6 3.6 5.6 |");
        score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0].IsLeftHandTapped = true;

        Assert.Equal(["Tapping"], SongFacts.Read(score).Techniques);
    }

    private const string StandardStrings = "E4 B3 G3 D3 A2 E2";
    private const string DropCStrings = "D4 A3 F3 C3 G2 C2";

    private static Score TwoTracks(int firstProgram, string firstName, string firstTuning) => TestSongs.FromAlphaTex(
        $"\\title \"T\" . \\track \"{firstName}\" \\instrument {firstProgram} \\tuning {firstTuning} :4 3.6 3.6 3.6 3.6 | " +
        $"\\track \"Vocals\" \\instrument 53 \\tuning {StandardStrings} :4 3.6 3.6 3.6 3.6 |");

    [Theory]
    [InlineData(29, "Guitar")]
    [InlineData(105, "Banjo")]
    public void Tunings_ComeFromTheGuitarsAndPluckedTracks_NotFromTheSinger(int program, string name)
    {
        var score = TwoTracks(program, name, DropCStrings);
        var found = new FoundValues();

        var facts = SongFacts.Read(score);
        found.Add(score);

        Assert.Contains("Drop C", Assert.Single(facts.TuningNames), StringComparison.Ordinal);
        Assert.DoesNotContain("Vocals", facts.TuningText, StringComparison.Ordinal);
        Assert.Single(found.Tunings);
        Assert.NotEqual("", new SongFilter(new LibrarySettings { Tunings = "Standard" }).Check(facts));
    }

    [Fact]
    public void Tunings_OfASongWithoutGuitarOrBass_ComeFromItsStringedTracks()
    {
        var score = TestSongs.FromAlphaTex($"\\title \"T\" . \\track \"Piano\" \\instrument 0 \\tuning {StandardStrings} :4 3.6 3.6 3.6 3.6 |");

        Assert.Equal("Standard", Assert.Single(SongFacts.Read(score).TuningNames));
    }

    [Fact]
    public void ADropDGuitarBesideASinger_IsFoundByTheFilterDropD()
    {
        var facts = SongFacts.Read(TwoTracks(29, "Guitar", "E4 B3 G3 D3 A2 D2"));

        Assert.Equal("", new SongFilter(new LibrarySettings { Tunings = "Drop D" }).Check(facts));
    }

    [Theory]
    [InlineData("\\ro :4 3.6 5.6 3.6 5.6 | \\rc 4 3.6 5.6 3.6 5.6 |", 16)]
    [InlineData("\\ro :4 3.6 5.6 3.6 5.6 | \\ae 1 \\rc 2 3.6 5.6 3.6 5.6 | \\ae 2 3.6 5.6 3.6 5.6 |", 8)]
    public void Facts_CountTheLengthAsPlayed(string bars, int seconds)
    {
        var score = TestSongs.FromAlphaTex("\\title \"R\" \\tempo 120 . " + bars);

        Assert.Equal(seconds, SongFacts.Read(score).LengthSeconds, 3);
    }

    [Fact]
    public void Facts_CountTheLengthWithItsJumps()
    {
        // Played 1 2 3 4, then from the Segno on bar 2 to the Fine on bar 3: six bars of 2 seconds.
        var score = TestSongs.FromAlphaTex("\\title \"J\" \\tempo 120 . :1 3.6 | 3.6 | 3.6 | 3.6 |");
        score.MasterBars[1].AddDirection(Direction.TargetSegno);
        score.MasterBars[2].AddDirection(Direction.TargetFine);
        score.MasterBars[3].AddDirection(Direction.JumpDalSegnoAlFine);

        Assert.Equal(12, SongFacts.Read(score).LengthSeconds, 3);
    }

    [Fact]
    public void Facts_CountAPickupBarWithItsRealLength()
    {
        var score = TestSongs.FromAlphaTex("\\title \"P\" \\tempo 120 . \\ac :4 3.6 | 3.6 5.6 3.6 5.6 | 3.6 5.6 3.6 5.6 |");

        Assert.Equal(4.5, SongFacts.Read(score).LengthSeconds, 3);
        // The level is worked out from the written bars as before.
        Assert.Equal([2.0, 2.0, 2.0], SongTiming.Read(score).BarSeconds);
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
        var report = new FileReport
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

    [Fact]
    public void Catalog_SortsLengthBySecondsAndReadsOnlyWholeNumbers()
    {
        using var temp = new TempFolder("catalogsort");
        var report = new FileReport { RelativePath = "01 Intro.gp", Facts = SongFacts.Read(TrackSongs.GuitarBassDrums()) };

        CatalogWriter.Write(temp.Path, [report]);

        string html = File.ReadAllText(Path.Combine(temp.Path, CatalogWriter.HtmlFileName));
        Assert.Contains($"<td data-sort=\"{(int)Math.Round(report.Facts!.LengthSeconds)}\">{report.Facts.LengthText}</td>", html);
        Assert.Contains("Number(text)", html);
        Assert.DoesNotContain("parseFloat", html);
    }

    [Fact]
    public void Catalog_CsvKeepsAFormulaLikeTitleAsText()
    {
        using var temp = new TempFolder("catalogformula");
        var titles = new[] { "=1+1", "+1", "-1", "@SUM(A1)", "\tTab", "\rReturn" };
        var reports = titles.Select(title => new FileReport { RelativePath = "a.gp", Facts = SongFacts.Read(SongWithTitle(title)) }).ToList();

        CatalogWriter.Write(temp.Path, reports);

        string csv = File.ReadAllText(Path.Combine(temp.Path, CatalogWriter.CsvFileName));
        foreach (string title in titles)
        {
            Assert.Contains("\"'" + title + "\"", csv);
        }
    }

    /// <summary>A song of bars in quarter notes that starts at 100 BPM and changes to the other tempo at the bar (counted from 0) and place in it.</summary>
    private static AlphaTab.Model.Score SongWithATempoChange(int bars, int changeBar, double tempo, float place = 0)
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" \\tempo 100 . :4 " + string.Join(" | ", Enumerable.Repeat("3.6 5.6 3.6 5.6", bars)) + " |");
        score.MasterBars[changeBar].TempoAutomations.Add(new Automation { Type = AutomationType.Tempo, Value = tempo, RatioPosition = place });
        return score;
    }

    [Fact]
    public void Fingerprint_CountsTheSameTempoMarkAtOnePlaceOnce()
    {
        string once = SongFacts.FingerprintText(SongWithATempoChange(2, 0, 100));
        var twice = SongWithATempoChange(2, 0, 100);
        twice.MasterBars[0].TempoAutomations.Add(new Automation { Type = AutomationType.Tempo, Value = 100 });

        Assert.Equal(once, SongFacts.FingerprintText(twice));
        Assert.NotEqual(once, SongFacts.FingerprintText(SongWithATempoChange(2, 0, 140)));
        Assert.NotEqual(once, SongFacts.FingerprintText(SongWithATempoChange(2, 0, 100, 0.5f)));
    }

    [Fact]
    public void MainTempo_IsTheOnePlayedTheLongest_NotTheOneWithTheMostBeats()
    {
        // 15 bars at 100 BPM last 36 seconds, 17 bars at 200 BPM last 20.4 seconds.
        var facts = SongFacts.Read(SongWithATempoChange(32, 15, 200));

        Assert.Equal(100, facts.MainTempo);
        Assert.Equal("100 (100-200)", facts.TempoText);
        Assert.Contains("tempo filter", new SongFilter(new LibrarySettings { MinimumTempo = 160 }).Check(facts));
        Assert.Equal("", new SongFilter(new LibrarySettings { MaximumTempo = 120 }).Check(facts));
    }

    [Fact]
    public void MainTempo_CountsAChangeInsideABarWithItsShare()
    {
        // 100 BPM for 5 quarters (3 seconds), then 200 BPM for 7 quarters (2.1 seconds).
        var facts = SongFacts.Read(SongWithATempoChange(3, 1, 200, 0.25f));

        Assert.Equal(100, facts.MainTempo);
    }

    [Fact]
    public void MainTempo_IsCountedOverTheBarsAsPlayed()
    {
        // Written: 8 bars at 100 BPM (19.2 s) and 10 bars at 120 BPM (20 s). The D.C. al Fine plays the first 8 bars again.
        var score = SongWithATempoChange(18, 8, 120);
        score.MasterBars[7].AddDirection(Direction.TargetFine);
        score.MasterBars[17].AddDirection(Direction.JumpDaCapoAlFine);

        var facts = SongFacts.Read(score);

        Assert.Equal(100, facts.MainTempo);
        Assert.Equal(58.4, facts.LengthSeconds, 3);
    }

    private static AlphaTab.Model.Score SongWithTitle(string title)
    {
        var score = TrackSongs.GuitarBassDrums();
        score.Title = title;
        return score;
    }

    [Fact]
    public void ExactCopies_KeepTheShortestNameNotTheFirstByPath()
    {
        using var temp = new TempFolder("keptcopy");
        Directory.CreateDirectory(Path.Combine(temp.Path, "sub"));
        string alphaCopy = Path.Combine(temp.Path, "Alpha copy.atex");
        string alpha = Path.Combine(temp.Path, "Alpha.atex");
        string numbered = Path.Combine(temp.Path, "sub", "Alpha (1).atex");
        foreach (string path in new[] { alphaCopy, alpha, numbered })
        {
            File.WriteAllBytes(path, [1, 2, 3, 4]);
        }

        // In path order "Alpha copy.atex" comes first.
        var copies = ExactCopies.Find([alphaCopy, alpha, numbered]);

        Assert.Equal(2, copies.Count);
        Assert.False(copies.ContainsKey(alpha));
        Assert.Equal(alpha, copies[alphaCopy]);
        Assert.Equal(alpha, copies[numbered]);
    }

    [Fact]
    public void ExactCopies_WithEqualNames_KeepTheOldestThenTheFirstByPath()
    {
        using var temp = new TempFolder("keptold");
        string first = Path.Combine(temp.Path, "a", "Song.gp");
        string second = Path.Combine(temp.Path, "b", "Song.gp");
        string third = Path.Combine(temp.Path, "c", "Song.gp");
        foreach (string path in new[] { first, second, third })
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, [9, 9, 9]);
            File.SetLastWriteTimeUtc(path, new DateTime(2024, 5, 5, 0, 0, 0, DateTimeKind.Utc));
        }


        // A file copied today keeps its old write time but has a new creation time: the creation time says which is oldest.
        File.SetCreationTimeUtc(first, new DateTime(2024, 5, 5, 0, 0, 0, DateTimeKind.Utc));
        File.SetCreationTimeUtc(second, new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        File.SetCreationTimeUtc(third, new DateTime(2024, 5, 5, 0, 0, 0, DateTimeKind.Utc));
        var byAge = ExactCopies.Find([first, second, third]);
        File.SetCreationTimeUtc(second, new DateTime(2024, 5, 5, 0, 0, 0, DateTimeKind.Utc));
        var byPath = ExactCopies.Find([first, second, third]);

        Assert.Equal([first, third], byAge.Keys.Order());
        Assert.All(byAge.Values, original => Assert.Equal(second, original));
        Assert.Equal([second, third], byPath.Keys.Order());
        Assert.All(byPath.Values, original => Assert.Equal(first, original));
    }

    [Fact]
    public void MarkExactCopies_InKeepMode_NamesTheOriginalButSkipsNothing()
    {
        using var temp = new TempFolder("keepcopy");
        var reports = WrittenReports(temp.Path, "a.gp", "b.gp");

        var skipped = LibraryChecks.MarkExactCopies(reports, CopyMode.Keep, previewOnly: false, new RunLog());

        Assert.Empty(skipped);
        Assert.Equal("a.gp", reports[1].ExactCopyOf);
        Assert.Equal(FileStatus.Pending, reports[1].Status);
        Assert.Equal("", reports[0].ExactCopyOf);
    }

    [Fact]
    public void RecycleBinQuestion_NamesTheCopiesAndTheKeptFiles_AndNoLeavesTheCopiesInPlace()
    {
        using var temp = new TempFolder("recycleask");
        var reports = WrittenReports(temp.Path, "Alpha copy.gp", "Alpha.gp");
        var questions = new List<string>();

        using (new RecycleBinQuestion(question => { questions.Add(question); return false; }).Use())
        {
            var skipped = LibraryChecks.MarkExactCopies(reports, CopyMode.RecycleBin, previewOnly: false, new RunLog());

            Assert.Equal([0], skipped);
        }

        Assert.Equal(["Move 1 identical copy to the Recycle Bin? Kept: Alpha.gp. Preview lists every copy."], questions);
        Assert.True(File.Exists(reports[0].SourcePath));
        Assert.Equal(FileStatus.Skipped, reports[0].Status);
        Assert.Equal("Exact copy of Alpha.gp; you chose not to move it to the Recycle Bin.", reports[0].Reason);
    }

    [Fact]
    public void RecycleBinQuestion_ListsAFewKeptFilesAndCountsTheRest()
    {
        Assert.Equal("Move 2 identical copies to the Recycle Bin? Kept: A.gp. Preview lists every copy.", RecycleBinQuestion.TextFor(2, ["A.gp"]));
        Assert.Equal(
            "Move 9 identical copies to the Recycle Bin? Kept: A.gp, B.gp, C.gp and 2 more. Preview lists every copy.",
            RecycleBinQuestion.TextFor(9, ["A.gp", "B.gp", "C.gp", "D.gp", "E.gp"]));
    }

    [Fact]
    public void Catalog_HasLengthInSeconds_ExactCopyAndStatusWithItsReason()
    {
        using var temp = new TempFolder("catalogcolumns");
        var facts = SongFacts.Read(TrackSongs.GuitarBassDrums());
        var done = new FileReport { RelativePath = "a.gp", Facts = facts, Status = FileStatus.Success };
        var copy = new FileReport { RelativePath = "b.gp", Facts = facts, Status = FileStatus.Success, ExactCopyOf = "a.gp" };
        var leftOut = new FileReport
        {
            RelativePath = "c.gp",
            Facts = facts,
            Status = FileStatus.Skipped,
            Reason = "Left out by the tuning filter (tuning: Standard).",
        };
        var sameMusic = new FileReport { RelativePath = "d.gp", Facts = facts, Status = FileStatus.Skipped, SameMusicAs = "a.gp", Reason = "Same music as a.gp." };
        var skippedCopy = new FileReport { RelativePath = "e.gp", Status = FileStatus.Skipped, ExactCopyOf = "a.gp", Reason = "Exact copy of a.gp." };

        CatalogWriter.Write(temp.Path, [done, copy, leftOut, sameMusic, skippedCopy]);

        var lines = File.ReadAllLines(Path.Combine(temp.Path, CatalogWriter.CsvFileName), System.Text.Encoding.UTF8);
        var header = CsvCells(lines[0]);
        string Cell(int row, string column) => CsvCells(lines[row])[header.IndexOf(column)];
        Assert.Equal(((int)Math.Round(facts.LengthSeconds)).ToString(System.Globalization.CultureInfo.InvariantCulture), Cell(1, "Length (s)"));
        Assert.Equal(facts.LengthText, Cell(1, "Length"));
        Assert.Equal("Done", Cell(1, "Status"));
        Assert.Equal("a.gp", Cell(2, "Exact copy of"));
        Assert.Equal("Skipped - tuning filter", Cell(3, "Status"));
        Assert.Equal("Skipped - same music", Cell(4, "Status"));
        Assert.Equal("Skipped - exact copy", Cell(5, "Status"));
    }

    [Fact]
    public void Catalog_ACopyKeptByTheKeepModeButSkippedForAnotherReason_IsNotCalledAnExactCopySkip()
    {
        using var temp = new TempFolder("catalogkeepcopy");
        var facts = SongFacts.Read(TrackSongs.GuitarBassDrums());
        var existsSkip = new FileReport
        {
            RelativePath = "b.gp",
            Facts = facts,
            Status = FileStatus.Skipped,
            ExactCopyOf = "a.gp",
            Reason = PartWriter.ExistsReason,
        };
        existsSkip.Parts.Add(new PartReport { Status = FileStatus.Skipped, Reason = PartWriter.ExistsReason });

        CatalogWriter.Write(temp.Path, [existsSkip]);

        var lines = File.ReadAllLines(Path.Combine(temp.Path, CatalogWriter.CsvFileName), System.Text.Encoding.UTF8);
        Assert.Equal("Skipped - already there", CsvCells(lines[1])[CsvCells(lines[0]).IndexOf("Status")]);
    }

    [Fact]
    public void Catalog_ASkippedSong_SaysWhyWithTheShortNameOfTheResultsCard()
    {
        using var temp = new TempFolder("catalogreasons");
        FileReport[] skipped =
        [
            new() { RelativePath = "a.gp", Status = FileStatus.Skipped, Reason = "Several keys fit.", NeedsKeyChoice = true },
            new() { RelativePath = "b.gp", Status = FileStatus.Skipped, Reason = $"{BatchProcessor.OverTheLimitStart}: Process saves 10 songs per run." },
            new() { RelativePath = "c.gp", Status = FileStatus.Skipped, Reason = "No track matches, so there is nothing to save." },
            new() { RelativePath = "d.gp", Status = FileStatus.Skipped, Reason = $"{GuitarProWizard.Core.Audio.AudioCheckFile.NeedsCheckingStart}." },
        ];

        CatalogWriter.Write(temp.Path, skipped);

        var lines = File.ReadAllLines(Path.Combine(temp.Path, CatalogWriter.CsvFileName), System.Text.Encoding.UTF8);
        int status = CsvCells(lines[0]).IndexOf("Status");
        Assert.Equal(
            ["Skipped - key unclear", "Skipped - Demo limit", "Skipped - nothing to save", "Skipped - needs checking"],
            lines.Skip(1).Select(line => CsvCells(line)[status]));
    }

    [Fact]
    public void MarkExactCopies_WithoutAQuestion_LeavesTheCopiesInPlace()
    {
        using var temp = new TempFolder("recyclenoquestion");
        var reports = WrittenReports(temp.Path, "Alpha copy.gp", "Alpha.gp");
        // Held open, so no move can ever reach the real Recycle Bin, also when the rule is broken.
        using var held = new FileStream(reports[0].SourcePath, FileMode.Open, FileAccess.Read, FileShare.Read);

        var skipped = LibraryChecks.MarkExactCopies(reports, CopyMode.RecycleBin, previewOnly: false, new RunLog());

        Assert.Equal([0], skipped);
        Assert.True(File.Exists(reports[0].SourcePath));
        Assert.Equal("Exact copy of Alpha.gp; the command line leaves it in place unless --move-copies is given.", reports[0].Reason);
    }

    [Fact]
    public void MarkExactCopies_InAPreviewWithoutAQuestion_SaysTheCopiesStay()
    {
        using var temp = new TempFolder("recyclepreview");
        var reports = WrittenReports(temp.Path, "Alpha copy.gp", "Alpha.gp");

        LibraryChecks.MarkExactCopies(reports, CopyMode.RecycleBin, previewOnly: true, new RunLog());

        Assert.Equal("Exact copy of Alpha.gp; the command line leaves it in place unless --move-copies is given.", reports[0].Reason);
    }

    [Fact]
    public void MarkExactCopies_WithTheQuestionOfTheMoveOption_MovesTheCopies()
    {
        using var temp = new TempFolder("recyclemove");
        var reports = WrittenReports(temp.Path, "Alpha copy.gp", "Alpha.gp");
        // Held open: the move is tried and Windows refuses it, so the real Recycle Bin is never touched.
        using var held = new FileStream(reports[0].SourcePath, FileMode.Open, FileAccess.Read, FileShare.Read);

        using (new RecycleBinQuestion(_ => true).Use())
        {
            LibraryChecks.MarkExactCopies(reports, CopyMode.RecycleBin, previewOnly: false, new RunLog());
        }

        Assert.StartsWith("Exact copy of Alpha.gp; it could not be moved to the Recycle Bin", reports[0].Reason);
    }

    [Theory]
    [InlineData(0, "")]
    [InlineData(1, "1 exact copy stays in place. Add --move-copies to move it to the Recycle Bin.")]
    [InlineData(2, "2 exact copies stay in place. Add --move-copies to move them to the Recycle Bin.")]
    public void LeftInPlaceNotice_CountsTheCopiesThatStayed(int copies, string expected)
    {
        var kept = new FileReport { Reason = "Same music as a.gp." };
        var left = Enumerable.Range(0, copies)
            .Select(_ => new FileReport { Reason = "Exact copy of a.gp; the command line leaves it in place unless --move-copies is given." });

        Assert.Equal(expected, LibraryChecks.LeftInPlaceNotice([kept, .. left]));
    }

    [Fact]
    public void TheCommandLine_MovesCopiesOnlyWithItsOption_AndSaysSo()
    {
        string program = Editing.AppSource.File("..", "GuitarProWizard.Cli", "Program.cs");

        // The options are read in Core; the tool only acts on them.
        Assert.True(CommandLineOptions.Parse(["--input", "a", "--output", "b", "--move-copies"], out _)!.MoveCopies);
        Assert.Contains("options.MoveCopies ?", program);
        Assert.Contains("new RecycleBinQuestion(_ => true).Use()", program);
        Assert.Contains("LibraryChecks.LeftInPlaceNotice(result.Files)", program);
        Assert.Contains("--move-copies", Editing.AppSource.File("..", "..", "README.md"));
    }

    [Fact]
    public void RecycleBinQuestion_NamesOnlyTheKeptFilesOfCopiesThatCanMove()
    {
        using var temp = new TempFolder("recyclekept");
        var reports = WrittenReports(temp.Path, "Alpha copy.gp", "Alpha.gp", "Beta copy.gp", "Beta.gp");
        File.WriteAllBytes(reports[2].SourcePath, [1, 1]);
        File.WriteAllBytes(reports[3].SourcePath, [1, 1]);
        var questions = new List<string>();

        using (new RecycleBinQuestion(question => { questions.Add(question); return false; }).Use())
        {
            LibraryChecks.MarkExactCopies(reports, CopyMode.RecycleBin, previewOnly: false, new RunLog());
        }

        Assert.Equal(["Move 2 identical copies to the Recycle Bin? Kept: Alpha.gp, Beta.gp. Preview lists every copy."], questions);
    }

    [Fact]
    public void RecycleBinQuestion_NamesTheKeptFilesWithTheirFolders()
    {
        using var temp = new TempFolder("recyclefolders");
        string[] names =
        [
            Path.Combine("Metallica", "Fade.gp"), Path.Combine("Old", "Fade.gp"),
            Path.Combine("Tidy", "Fade.gp"), Path.Combine("Zold", "Fade.gp"),
        ];
        var reports = names.Select(name => new FileReport { SourcePath = Path.Combine(temp.Path, name), RelativePath = name }).ToArray();
        for (int index = 0; index < reports.Length; index++)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(reports[index].SourcePath)!);
            File.WriteAllBytes(reports[index].SourcePath, [(byte)(index / 2), 1, 2]);
        }

        var questions = new List<string>();
        using (new RecycleBinQuestion(question => { questions.Add(question); return false; }).Use())
        {
            LibraryChecks.MarkExactCopies(reports, CopyMode.RecycleBin, previewOnly: false, new RunLog(), inputFolder: temp.Path);
        }

        Assert.Equal([$"Move 2 identical copies to the Recycle Bin? Kept: {names[0]}, {names[2]}. Preview lists every copy."], questions);
    }

    [Fact]
    public void MarkSameMusic_AnExactCopyNeverComesBeforeItsOriginal()
    {
        using var temp = new TempFolder("samemusiccopy");
        var score = TrackSongs.GuitarBassDrums();
        string[] names = ["Alpha copy.gp", "Alpha.gp"];
        var reports = names.Select(name => new FileReport
        {
            SourcePath = Path.Combine(temp.Path, name),
            RelativePath = name,
            Facts = SongFacts.Read(score),
            // Both songs were processed: only a song that saved its files can be the original.
            Status = FileStatus.Success,
        }).ToArray();
        reports.ToList().ForEach(report => File.WriteAllBytes(report.SourcePath, GuitarProWizard.Core.Export.GuitarProWriter.ToBytes(score)));
        reports[0].ExactCopyOf = "Alpha.gp";

        LibraryChecks.MarkSameMusic(reports, skipSameMusic: true, previewOnly: true);

        Assert.Equal(FileStatus.Skipped, reports[0].Status);
        Assert.Equal("Alpha.gp", reports[0].SameMusicAs);
        Assert.Equal(FileStatus.Success, reports[1].Status);
    }

    [Fact]
    public void CatalogHtml_HasASearchBoxAndSortArrows()
    {
        using var temp = new TempFolder("cataloghtml");

        CatalogWriter.Write(temp.Path, [new FileReport { RelativePath = "a.gp", Facts = SongFacts.Read(TrackSongs.GuitarBassDrums()) }]);

        string html = File.ReadAllText(Path.Combine(temp.Path, CatalogWriter.HtmlFileName));
        Assert.Contains("type=\"search\"", html, StringComparison.Ordinal);
        Assert.Contains("aria-sort", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Dorp D", 1, 0, "No song has the tuning \"Dorp D\". Tunings found in your songs: Standard.")]
    [InlineData("Dorp D", 1, 1, "The 1 song that was read does not have the tuning \"Dorp D\"; 1 song was not read. Tunings found in your songs: Standard.")]
    [InlineData("Dorp D", 2, 12, "None of the 2 songs that were read has the tuning \"Dorp D\"; 12 songs were not read. Tunings found in your songs: Standard.")]
    [InlineData("Dorp D, Open X", 2, 1,
        "None of the 2 songs that were read has the tunings \"Dorp D\", \"Open X\"; 1 song was not read. Tunings found in your songs: Standard.")]
    [InlineData("Dorp D", 0, 3, "")]
    public void Filter_TuningNotice_SaysWhenSongsWereNotRead(string typed, int songsRead, int songsNotRead, string expected)
    {
        var read = SongFacts.Read(TestSongs.FromAlphaTex("\\title \"T\" . :4 3.5 0.4 2.4 3.4 |"));
        var facts = Enumerable.Repeat(read, songsRead);

        Assert.Equal(expected, new SongFilter(new LibrarySettings { Tunings = typed }).UnknownTuningNotice(facts, songsNotRead));
    }

    [Fact]
    public void Filter_WithATuningNoSongHas_NamesTheTuningsFound()
    {
        var facts = new[] { SongFacts.Read(TestSongs.FromAlphaTex("\\title \"T\" . :4 3.5 0.4 2.4 3.4 |")) };

        string notice = new SongFilter(new LibrarySettings { Tunings = "Dorp D" }).UnknownTuningNotice(facts);

        Assert.Equal("No song has the tuning \"Dorp D\". Tunings found in your songs: Standard.", notice);
        Assert.Equal(notice, new SongFilter(new LibrarySettings { Tunings = "E standard, Dorp D" }).UnknownTuningNotice(facts));
        Assert.Equal("", new SongFilter(new LibrarySettings { Tunings = "Standard" }).UnknownTuningNotice(facts));
        Assert.Equal("", new SongFilter(new LibrarySettings()).UnknownTuningNotice(facts));
    }

    [Fact]
    public void Filter_LevelZeroMeansAny_AndTheLevelFilterNeedsNoValueForIt()
    {
        var facts = SongFacts.Read(TestSongs.FromAlphaTex("\\title \"T\" . :4 3.5 0.4 2.4 3.4 |"));
        var any = new SongFilter(new LibrarySettings { MinimumLevel = 0, MaximumLevel = 0 });

        Assert.Equal("", any.Check(facts));
        Assert.False(any.IsActive);
    }

    /// <summary>Reports of files that really exist, all with the same bytes.</summary>
    private static FileReport[] WrittenReports(string folder, params string[] names)
    {
        var reports = names.Select(name => new FileReport { SourcePath = Path.Combine(folder, name), RelativePath = name }).ToArray();
        reports.ToList().ForEach(report => File.WriteAllBytes(report.SourcePath, [5, 6, 7]));
        return reports;
    }

    private static List<string> CsvCells(string line) =>
        line.Trim('"').Split("\",\"").Select(cell => cell.Replace("\"\"", "\"")).ToList();

    [Fact]
    public void Catalog_WorksWithTheKeyboardAndAScreenReader()
    {
        using var temp = new TempFolder("catalogkeys");
        var facts = SongFacts.Read(TrackSongs.GuitarBassDrums());
        FileReport[] reports = [new FileReport { RelativePath = "a.gp", Facts = facts }, new FileReport { RelativePath = "b.gp", Facts = facts }];

        CatalogWriter.Write(temp.Path, reports);

        string html = File.ReadAllText(Path.Combine(temp.Path, CatalogWriter.HtmlFileName));
        Assert.Contains("<th scope=\"col\"><button type=\"button\">File</button></th>", html);
        Assert.DoesNotContain("<th>", html);
        Assert.Contains("<th scope=\"row\">a.gp</th>", html);
        Assert.Contains("<table aria-label=\"Song catalogue\">", html);
        Assert.Contains("<span id=\"count\" role=\"status\">2 songs</span>. Press or click a column heading to sort", html);
        Assert.Contains("\"No song fits.\"", html);
        Assert.Contains("`${shown} of ${allSongs}`", html);
        Assert.Contains("querySelectorAll(\"thead th\")", html);
        // The whole heading takes the click; a key press on its button arrives there as a click too.
        Assert.Contains("heading.addEventListener(\"click\"", html);
        Assert.Contains("thead th { background", html);
        Assert.Contains("thead th::after", html);
        Assert.Contains("thead th[aria-sort=\"ascending\"]::after", html);
        Assert.Contains("thead th[aria-sort=\"descending\"]::after", html);
    }

    [Fact]
    public void Catalog_OfOneSongSaysOneSong()
    {
        using var temp = new TempFolder("catalogone");

        CatalogWriter.Write(temp.Path, [new FileReport { RelativePath = "a.gp" }]);

        Assert.Contains(">1 song</span>", File.ReadAllText(Path.Combine(temp.Path, CatalogWriter.HtmlFileName)));
    }

    [Fact]
    public void Catalog_OfTwoSongsSaysTwoSongs()
    {
        using var temp = new TempFolder("catalogtwo");

        CatalogWriter.Write(temp.Path, [new FileReport { RelativePath = "a.gp" }, new FileReport { RelativePath = "b.gp" }]);

        Assert.Contains(">2 songs</span>", File.ReadAllText(Path.Combine(temp.Path, CatalogWriter.HtmlFileName)));
    }

    private static string FingerprintOf(string bars) => SongFacts.Read(TestSongs.FromAlphaTex("\\title \"T\" . " + bars)).MusicFingerprint;

    [Fact]
    public void Fingerprint_IsTheSameWithTheTracksInAnotherOrder()
    {
        const string guitar = "\\track \"G\" :1 0.6 |";
        const string lead = "\\track \"L\" :1 2.6 |";

        string first = SongFacts.Read(TrackSongs.Build(guitar, lead)).MusicFingerprint;

        Assert.Equal(first, SongFacts.Read(TrackSongs.Build(lead, guitar)).MusicFingerprint);
        Assert.NotEqual(first, SongFacts.Read(TrackSongs.Build("\\track \"L\" :1 3.6 |", guitar)).MusicFingerprint);
    }

    [Theory]
    [InlineData(59.6, "1:00")]
    [InlineData(3599.4, "59:59")]
    [InlineData(3599.6, "1:00:00")]
    [InlineData(3600, "1:00:00")]
    public void LengthText_IsRoundedBeforeTheHourIsChosen(double seconds, string expected)
    {
        var facts = new SongFacts { Key = default!, LengthSeconds = seconds };

        Assert.Equal(expected, facts.LengthText);
    }

    [Fact]
    public void Fingerprint_HearsTheSwingSign()
    {
        const string Pair = ":8 0.6 2.6 :4 3.6 3.6 3.6 |";

        Assert.NotEqual(FingerprintOf(Pair), FingerprintOf("\\tf t8 " + Pair));
        Assert.Equal(FingerprintOf(":2 0.6 2.6 |"), FingerprintOf("\\tf t8 :2 0.6 2.6 |"));
        Assert.Equal(FingerprintOf(":4 0.6{tu 3} :8 2.6{tu 3} :4 3.6 3.6 3.6 |"), FingerprintOf("\\tf t8 " + Pair));
    }

    [Theory]
    [InlineData("\\track \"Kit\" \\instrument percussion :4 36 38 36 38 |", "\\track \"Kit\" \\instrument percussion :4 35 40 35 40 |")]
    // Two voices with the same note, one short and one held: which of them is voice 1 does not matter.
    [InlineData(":4 3.6 r r r | r.1 | \\voice :2 3.6 r | r.1 |", ":2 3.6 r | r.1 | \\voice :4 3.6 r r r | r.1 |")]
    public void Fingerprint_IsTheSameForTheOtherDrumNumbersAndForSwappedVoices(string first, string second)
    {
        Assert.Equal(FingerprintOf(first), FingerprintOf(second));
    }
}
