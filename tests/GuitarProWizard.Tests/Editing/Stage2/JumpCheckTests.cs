using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Validation;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing.Stage2;

/// <summary>The jump rules of the repeats check (D.C., D.S., To Coda): a jump needs its places, a bar carries one jump, a loop that never ends is refused, and every Guitar Pro save runs the check.</summary>
[Collection(AlphaTabCollection.Name)]
public class JumpCheckTests
{
    private const string FourBars = "\\title \"T\" . \\track \"G\" :4 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 |";

    private static Score Song(params (int Bar, Direction Direction)[] directions)
    {
        var score = TestSongs.FromAlphaTex(FourBars);
        directions.ToList().ForEach(entry => score.MasterBars[entry.Bar].AddDirection(entry.Direction));
        return score;
    }

    [Fact]
    public void ADalSegnoWithNoEarlierSegno_IsRefusedWithThePlainSentence_ByTheRepeatsCheck()
    {
        var score = Song((2, Direction.JumpDalSegno));

        Assert.Equal("D.S. needs a Segno earlier in the song (bar 3).", OutputValidator.CheckRepeats(score));
        Assert.Equal("", OutputValidator.CheckRepeatSigns(score));
    }

    [Fact]
    public void ADalSegno_NeedsTheSegnoInAnEarlierBar_NotTheSameOrALaterOne()
    {
        Assert.Equal("", OutputValidator.CheckRepeats(Song((0, Direction.TargetSegno), (2, Direction.JumpDalSegno))));
        Assert.NotEqual("", OutputValidator.CheckRepeats(Song((2, Direction.TargetSegno), (2, Direction.JumpDalSegno))));
        Assert.NotEqual("", OutputValidator.CheckRepeats(Song((3, Direction.TargetSegno), (2, Direction.JumpDalSegno))));
    }

    [Fact]
    public void AnAlJump_NeedsItsFineOrCoda_AndAToCodaNeedsALaterCoda()
    {
        Assert.Equal("D.C. al Fine needs a Fine in the song (bar 4).", OutputValidator.CheckRepeats(Song((3, Direction.JumpDaCapoAlFine))));
        Assert.Equal("", OutputValidator.CheckRepeats(Song((1, Direction.TargetFine), (3, Direction.JumpDaCapoAlFine))));
        Assert.Equal("D.S. al Coda needs a Coda in the song (bar 3).", OutputValidator.CheckRepeats(Song((0, Direction.TargetSegno), (2, Direction.JumpDalSegnoAlCoda))));
        Assert.Equal("To Coda needs a Coda later in the song (bar 2).", OutputValidator.CheckRepeats(Song((0, Direction.TargetCoda), (1, Direction.JumpDaCoda))));
        Assert.Equal("", OutputValidator.CheckRepeats(Song((3, Direction.TargetCoda), (1, Direction.JumpDaCoda))));
    }

    [Fact]
    public void ADaCapoInTheFirstBar_WouldLoopForEver_AndIsRefused()
    {
        Assert.Equal("D.C. in the first bar would go back to the same bar and loop for ever (bar 1).", OutputValidator.CheckRepeats(Song((0, Direction.JumpDaCapo))));
        Assert.Equal("", OutputValidator.CheckRepeats(Song((3, Direction.JumpDaCapo))));
    }

    [Fact]
    public void ABarWithTwoJumps_IsRefused_AndAJumpWithASignInTheSameBarIsFine()
    {
        var two = Song((1, Direction.JumpDaCapo), (1, Direction.JumpDalSegno), (0, Direction.TargetSegno));

        Assert.StartsWith("A bar can carry one jump, but this one has", OutputValidator.CheckRepeats(two));
        Assert.Equal("", OutputValidator.CheckRepeats(Song((1, Direction.JumpDaCapo), (1, Direction.TargetFine))));
    }

    private const string EndlessSentence = "D.S. al Coda would play for ever, because its Coda does not stand after the bar with the jump (bar 4).";

    private static Score CodaBeforeTheJump() =>
        Song((0, Direction.TargetSegno), (1, Direction.JumpDaCoda), (2, Direction.TargetCoda), (3, Direction.JumpDalSegnoAlCoda));

    [Fact]
    public void ACodaBeforeItsAlCodaJump_IsRefusedByTheRepeatsCheck()
    {
        Assert.Equal(EndlessSentence, OutputValidator.CheckRepeats(CodaBeforeTheJump()));
        Assert.Equal(
            "D.C. al Coda would play for ever, because its Coda does not stand after the bar with the jump (bar 4).",
            OutputValidator.CheckRepeats(Song((1, Direction.JumpDaCoda), (2, Direction.TargetCoda), (3, Direction.JumpDaCapoAlCoda))));
        Assert.Equal(
            "D.S. al Double Coda would play for ever, because its Double Coda does not stand after the bar with the jump (bar 4).",
            OutputValidator.CheckRepeats(Song((0, Direction.TargetSegno), (1, Direction.JumpDaDoubleCoda), (2, Direction.TargetDoubleCoda), (3, Direction.JumpDalSegnoAlDoubleCoda))));
    }

    [Fact]
    public void ACodaAfterItsAlCodaJump_OrAJumpWithNoToCodaToReach_IsFine()
    {
        Assert.Equal("", OutputValidator.CheckRepeats(Song((0, Direction.TargetSegno), (1, Direction.JumpDaCoda), (2, Direction.JumpDalSegnoAlCoda), (3, Direction.TargetCoda))));
        Assert.Equal("", OutputValidator.CheckRepeats(Song((1, Direction.JumpDaCoda), (2, Direction.JumpDaCapoAlCoda), (3, Direction.TargetCoda))));
        Assert.Equal("", OutputValidator.CheckRepeats(Song((0, Direction.TargetSegno), (1, Direction.JumpDaDoubleCoda), (2, Direction.JumpDalSegnoAlDoubleCoda), (3, Direction.TargetDoubleCoda))));
        Assert.Equal("", OutputValidator.CheckRepeats(Song((0, Direction.TargetSegno), (1, Direction.TargetCoda), (3, Direction.JumpDalSegnoAlCoda))));
    }

    [Fact]
    public void AnEndlessJump_IsRefusedAtOnceForMidiAndPlayback()
    {
        using var folder = new TempFolder("jumpcheck-endless");
        var score = CodaBeforeTheJump();

        var error = Assert.Throws<InvalidDataException>(() => MidiWriter.ToBytes(score));
        string saved = VelocityTestSong.SaveAs(score, Path.Combine(folder.Path, "song.mid"), out _);

        Assert.Equal(EndlessSentence, error.Message);
        Assert.Contains(EndlessSentence, saved);
    }

    [Fact]
    public void ARepeatProblem_IsNamedBeforeAJumpProblem()
    {
        var score = Song((2, Direction.JumpDalSegno));
        score.MasterBars[0].IsRepeatStart = true;

        Assert.Equal("A repeat start has no end.", OutputValidator.CheckRepeats(score));
    }

    [Fact]
    public void AGuitarProSave_RefusesAJumpWithNoTarget_AndWritesNothing_AMidiSaveStillWorks()
    {
        using var folder = new TempFolder("jumpcheck");
        var score = Song((2, Direction.JumpDalSegno));
        string guitarPro = Path.Combine(folder.Path, "song.gp");

        string problem = VelocityTestSong.SaveAs(score, guitarPro, out _);

        Assert.Equal("Nothing was saved. D.S. needs a Segno earlier in the song (bar 3).", problem);
        Assert.False(File.Exists(guitarPro));
        Assert.Equal("", VelocityTestSong.SaveAs(score, Path.Combine(folder.Path, "song.mid"), out _));
        score.MasterBars[0].AddDirection(Direction.TargetSegno);
        Assert.Equal("", VelocityTestSong.SaveAs(score, guitarPro, out _));
    }

    [Fact]
    public void AJumpProblemTheOpenedSongAlreadyHad_IsOnlyWarnedAbout_ANewOneIsStillRefused()
    {
        using var folder = new TempFolder("jumpcheck-old");
        var score = Song((2, Direction.JumpDalSegno));
        JumpCheck.RememberOpened(score);
        string target = Path.Combine(folder.Path, "song.gp");

        string problem = VelocityTestSong.SaveAs(score, target, out string warning);

        Assert.Equal("", problem);
        Assert.Contains("D.S. needs a Segno earlier in the song (bar 3, as in the opened file)", warning);
        score.MasterBars[3].AddDirection(Direction.JumpDaCapoAlFine);
        Assert.Equal("Nothing was saved. D.C. al Fine needs a Fine in the song (bar 4).", VelocityTestSong.SaveAs(score, target, out _));
    }

    [Fact]
    public void AnExportedPart_OfASongOpenedWithABrokenJump_IsWrittenWithAWarning_ANewFaultIsRefused()
    {
        using var folder = new TempFolder("jumpcheck-part");
        var score = TestSongs.FromAlphaTex($"{FourBars} \\track \"B\" r.1 | r.1 | r.1 | r.1 |");
        score.MasterBars[2].AddDirection(Direction.JumpDalSegno);
        JumpCheck.RememberOpened(score);
        Assert.Equal("", SongParts.Add(score, "Bass line", out var part));
        Assert.Equal("", SongParts.SetTrack(part!, score.Tracks[1], true));
        Assert.Equal("", SongParts.SetTrack(part!, score.Tracks[0], false));
        var request = new ExportRequest(ExportFormat.GuitarPro, folder.Path, "Band", [part]);
        ExportResult Export() => EditorExport.Run(score, [], request, new SheetSettings(), new SongSaver(isDemo: false));

        var opened = Export();
        score.MasterBars[3].AddDirection(Direction.JumpDaCapoAlFine);
        var broken = Export();

        Assert.Equal("", opened.Problem);
        Assert.Single(opened.Files);
        Assert.Contains("D.S. needs a Segno earlier in the song (bar 3, as in the opened file)", opened.Warning);
        Assert.StartsWith("Nothing was saved. D.C. al Fine needs a Fine in the song (bar 4).", broken.Problem);
    }

    [Fact]
    public void ABatchBuiltPart_KeepsItsSongsBrokenJump_WithoutARefusal()
    {
        var score = Song((2, Direction.JumpDalSegno));

        Assert.Equal("", OutputValidator.CheckBuiltScore(score, new ExpectedContent(4, 1, ScoreFacts.CountNotes(score))));
    }

    [Fact]
    public void DependentJumps_AreListedByBar_WithTheSameSentenceWithoutTheBarNumber()
    {
        var score = Song((0, Direction.TargetSegno), (1, Direction.TargetFine), (2, Direction.JumpDalSegno), (3, Direction.JumpDalSegnoAlFine));

        Assert.Empty(JumpCheck.Problems(score));
        score.MasterBars[0].Directions!.Delete(Direction.TargetSegno);
        var problems = JumpCheck.Problems(score);

        Assert.Equal(["D.S. needs a Segno earlier in the song", "D.S. al Fine needs a Segno earlier in the song"], problems.Select(problem => problem.Sentence));
        Assert.Equal([score.MasterBars[2], score.MasterBars[3]], problems.Select(problem => problem.Bar));
    }
}
