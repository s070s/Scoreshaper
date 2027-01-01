using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.SettingsChecks;

[Collection(AlphaTabCollection.Name)]
public class GroupFSettingsTests
{
    private const string Beats = " :4 1.6 1.6 1.6 1.6 | ";

    private static List<string> WarningsOf(int segnoBar, int jumpBar, string alphaTex)
    {
        var score = TestSongs.FromAlphaTex(alphaTex);
        score.MasterBars[segnoBar].AddDirection(Direction.TargetSegno);
        score.MasterBars[jumpBar].AddDirection(Direction.JumpDalSegno);
        var pool = new BarPool(new ScoreSource(TestSongs.ToGuitarProBytes(score)));
        return [.. RepeatWriter.WriteOut(pool).Warnings];
    }

    [Fact]
    public void AJumpBackOverAWrittenOutRepeat_SaysTheRepeatsArePlayedAgain()
    {
        var warnings = WarningsOf(0, 2, "\\ro" + Beats + "\\rc 2" + Beats + Beats.TrimStart());

        Assert.Contains("D.C./D.S./Coda jumps are not written out. After such a jump the written-out repeats are played again.", warnings);
    }

    [Fact]
    public void AJumpThatStaysBeforeTheRepeat_SaysOnlyThatItIsNotWrittenOut()
    {
        var warnings = WarningsOf(0, 1, Beats.TrimStart() + Beats + "\\ro" + Beats + "\\rc 2" + Beats);

        Assert.Contains("D.C./D.S./Coda jumps are not written out.", warnings);
    }

    [Fact]
    public void TheWrittenOutPreset_SaysWhatStaysASign() =>
        Assert.StartsWith(
            "Writes repeat signs and endings out as plain bars. D.C., D.S. and Coda jumps stay as signs; after such a jump the written-out repeats are played again.",
            PresetGuide.Describe("Whole songs, repeat signs written out").Description,
            StringComparison.Ordinal);

    [Fact]
    public void ABankAnotherProgramHolds_IsNotCalledTheWrongKindOfFile()
    {
        using var folder = new TempFolder("bank");
        string path = Path.Combine(folder.Path, "held.sf2");
        File.WriteAllBytes(path, new byte[64]);
        using var held = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        string problem = SoundBankFile.Problem(path);
        string sentence = SoundBankFile.ChosenNotUsedSentence(path, "unreadable");

        Assert.StartsWith("The sound bank could not be opened", problem, StringComparison.Ordinal);
        Assert.NotEqual(SoundBankFile.NotABankSentence, problem);
        Assert.Equal($"{problem} Windows' sound plays. Choose another bank or the built-in one in All settings, Sound.", sentence);
    }

    [Fact]
    public void AChosenBankThatIsGone_IsNamed()
    {
        using var folder = new TempFolder("bank");
        string path = Path.Combine(folder.Path, "gone.sf2");

        Assert.Equal(
            "The sound bank gone.sf2 is not there any more, so Windows' sound plays. Choose another bank or the built-in one in All settings, Sound.",
            SoundBankFile.ChosenNotUsedSentence(path, "unreadable"));
    }

    [Theory]
    [InlineData(@"C:\Songs\Out", @"c:\songs\out\", 5, true)]
    [InlineData(@"C:\Songs\Other", @"C:\Songs\Out", 5, false)]
    [InlineData(@"C:\Songs\Other", @"C:\Songs\Out", 0, true)]
    public void DeletingInAFolder_ClearsTheTableOnlyOfItsOwnResults(string changed, string results, int rows, bool clears) =>
        Assert.Equal(clears, FolderPaths.ClearsResults(changed, results, rows));
}
