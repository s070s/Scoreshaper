using System.Text;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Editing;

namespace GuitarProWizard.Tests.SettingsChecks;

/// <summary>The quick look at the chunks of a sound bank, and the sentences about the bank of Export as audio.</summary>
public sealed class SoundBankChunkTests
{
    private static byte[] Chunk(string id, int length, params byte[] data) => [.. Encoding.ASCII.GetBytes(id), .. BitConverter.GetBytes(length), .. data];

    private static byte[] List(string kind, byte[] chunks) => Chunk("LIST", 4 + chunks.Length, [.. Encoding.ASCII.GetBytes(kind), .. chunks]);

    private static string ProblemOf(params byte[][] lists)
    {
        using var temp = new TempFolder("bank-chunks");
        string path = Path.Combine(temp.Path, "made.sf2");
        byte[] body = [.. "sfbk"u8, .. lists.SelectMany(list => list)];
        File.WriteAllBytes(path, [.. "RIFF"u8, .. BitConverter.GetBytes(body.Length), .. body]);
        return SoundBankFile.Problem(path);
    }

    [Fact]
    public void AnSm24ChunkWithANegativeLength_IsRefused() =>
        Assert.Equal(SoundBankFile.NotABankSentence, ProblemOf(List("INFO", []), List("sdta", Chunk("sm24", -8))));

    [Fact]
    public void APmodChunkWithANegativeLength_IsRefused() =>
        Assert.Equal(SoundBankFile.NotABankSentence, ProblemOf(List("INFO", []), List("sdta", []), List("pdta", Chunk("pmod", -8))));

    [Fact]
    public void AListWithANegativeLength_IsRefused() =>
        Assert.Equal(SoundBankFile.NotABankSentence, ProblemOf(Chunk("LIST", -8)));

    [Fact]
    public void AListThatIsAFewBytesTooLong_IsLeftToTheLoader() =>
        Assert.Equal("", ProblemOf(List("INFO", []), Chunk("LIST", 10, [.. "sdta"u8])));

    [Fact]
    public void AChunkThatLeavesItsList_AndAHeadCutShort_AreLeftToTheLoader()
    {
        Assert.Equal("", ProblemOf(List("sdta", Chunk("smpl", 400))));
        byte[] cutShort = [.. "LIS"u8];
        Assert.Equal("", ProblemOf(cutShort));
    }

    [Fact]
    public void TheExportSentences_NameTheFileAndThePage()
    {
        using var temp = new TempFolder("bank-sentence");
        string there = Path.Combine(temp.Path, "big.sf2");
        File.WriteAllBytes(there, [1, 2, 3]);
        string gone = Path.Combine(temp.Path, "gone.sf2");

        Assert.Equal("The sound bank big.sf2 cannot be used. Choose another bank or the built-in one in All settings, Sound.", SoundBankFile.ExportSentence(there, false));
        Assert.Equal("The sound bank gone.sf2 is not there any more. Choose another bank or the built-in one in All settings, Sound.", SoundBankFile.ExportSentence(gone, false));
        Assert.Equal(SoundBankFile.BuiltInUnusableSentence, SoundBankFile.ExportSentence(there, true));
        Assert.StartsWith("ScoreShaper's own sound bank is missing or damaged.", SoundBankFile.BuiltInUnusableSentence);
        Assert.EndsWith("or unzip ScoreShaper again (right-click the zip, Extract All).", SoundBankFile.BuiltInUnusableSentence);
    }

    [Fact]
    public void WithWindowsSound_TheExportWindowAndTheSoundPageSaySo()
    {
        Assert.Equal("The file is made with ScoreShaper's own sound, not with Windows' sound.", SoundBankFile.ExportWindowNote(SoundEngine.Windows));
        Assert.Equal("", SoundBankFile.ExportWindowNote(SoundEngine.ScoreShaper));
        Assert.Equal("big.sf2 (used for Export as audio)", SoundBankFile.InUseText("big.sf2", SoundEngine.Windows));
        Assert.Equal("big.sf2", SoundBankFile.InUseText("big.sf2", SoundEngine.ScoreShaper));
        Assert.Equal("big.sf2 is used for Export as audio.", SoundBankFile.ChosenSentence("big.sf2", SoundEngine.Windows));
        Assert.Equal("big.sf2 is used from the next Play.", SoundBankFile.ChosenSentence("big.sf2", SoundEngine.ScoreShaper));
    }

    [Fact]
    public void TheApp_KeepsTheBankButtonsOn_AndShowsTheLineInTheExportWindow()
    {
        Assert.DoesNotContain("IsBankUsed", AppSource.File("SettingsPage.xaml"));
        Assert.DoesNotContain("IsBankUsed", AppSource.File("ViewModels", "SoundViewModel.cs"));
        Assert.Contains("SoundBankFile.ExportWindowNote(SoundDevice.ChoiceOf().Engine)", AppSource.File("AudioExportWindow.xaml.cs"));
    }
}
