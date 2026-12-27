using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Editing;

namespace GuitarProWizard.Tests.Loading;

/// <summary>A .rmi file (MIDI in a RIFF wrapper) is listed with the other songs, and MIDI is the tick box for it.</summary>
public sealed class RiffMidiListTests
{
    private static bool IsFound(params string[] ticked) => SourceScanner.IsSongFile(
        "song.rmi", FileAttributes.Normal, new HashSet<string>(ticked, StringComparer.OrdinalIgnoreCase));

    [Fact]
    public void EveryReadableEnding_HoldsRmi_AndTheDefaultTicksDoNot()
    {
        Assert.Contains(InputFileTypes.MidiRiff, InputFileTypes.All);
        Assert.DoesNotContain(InputFileTypes.MidiRiff, InputFileTypes.Defaults);
        Assert.True(IsFound(InputFileTypes.Midi));
        Assert.False(IsFound(InputFileTypes.GuitarPro7));
    }

    [Fact]
    public void AnRmiFileLeftOut_IsCountedAsMid_WhoseBoxExists()
    {
        var skipped = new SkippedFiles();

        skipped.CountOtherType(".RMI");

        Assert.Contains("1 .mid file (check .mid under File types to read it)", skipped.Describe());
        Assert.DoesNotContain("rmi", skipped.Describe());
    }

    [Fact]
    public void TheApp_FindsItsExampleNameByTheScannersRule_AndItsMidiBoxesNameRmi()
    {
        string example = AppSource.Method(AppSource.File("ViewModels", "SettingsViewModel.More.cs"), "private static string? FindFirstSongName");

        Assert.Contains("SourceScanner.IsSongFile(", example);
        Assert.Contains("MIDI (.mid, .midi, .rmi, .kar)", AppSource.File("MainWindow.xaml"));
        Assert.Contains("MIDI (.mid, .midi, .rmi, .kar)", AppSource.File("SettingsPage.xaml"));
    }
}
