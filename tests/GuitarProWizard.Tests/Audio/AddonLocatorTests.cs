using System.Security.Cryptography;
using GuitarProWizard.AudioAddon;
using GuitarProWizard.Core.Audio;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Tests.Audio;

/// <summary>Finding, checking and loading the Audio Add-on, in temporary "app folders" that hold a copy of the real built add-on.</summary>
public sealed class AddonLocatorTests : IDisposable
{
    private const string AddonVersion = "9.9.9";
    private const string NaudioFile = "NAudio.Core.dll";

    // The add-on's own files as the test build copies them (the test project references the add-on).
    private static readonly string[] AddonFiles =
    [
        "GuitarProWizard.AudioAddon.dll",
        NaudioFile,
        "NAudio.Wasapi.dll",
    ];

    private readonly string appFolder = Path.Combine(Path.GetTempPath(), "claude", "addon-locator-tests-" + Guid.NewGuid().ToString("N"));
    private readonly List<string> hashedFiles = [];

    public AddonLocatorTests() => Directory.CreateDirectory(appFolder);

    public void Dispose() => Directory.Delete(appFolder, recursive: true);

    [Fact]
    public void NoFolder_IsNotInstalledWithoutAMessage()
    {
        AddonLookup lookup = NewLocator().Find(new WizardSettings());

        Assert.Equal(AddonState.NotInstalled, lookup.State);
        Assert.Null(lookup.Addon);
        Assert.Equal("", lookup.Message);
    }

    [Fact]
    public void FolderOneLevelTooDeep_SaysWhereItIsAndWhatToMove()
    {
        string wrapper = Path.Combine(appFolder, "ScoreShaper-Audio-Addon-2.0.0-win-x64", AddonLocator.FolderName);
        Directory.CreateDirectory(wrapper);
        File.WriteAllText(Path.Combine(wrapper, AddonLocator.FileListName), "");

        AddonLookup lookup = NewLocator().Find(new WizardSettings());

        Assert.Equal(AddonState.Problem, lookup.State);
        Assert.Equal("The add-on is in the folder ScoreShaper-Audio-Addon-2.0.0-win-x64. Move its Audio Add-on folder next to ScoreShaper.exe, then press Check again.", lookup.Message);
    }

    [Fact]
    public void OtherFoldersWithoutTheFileList_StayNotInstalled()
    {
        Directory.CreateDirectory(Path.Combine(appFolder, "Songs", AddonLocator.FolderName));

        Assert.Equal(AddonState.NotInstalled, NewLocator().Find(new WizardSettings()).State);
    }

    [Fact]
    public void GoodFolder_LoadsAnAddonInItsOwnContext_AndRemembersTheVersion()
    {
        InstallAddon();
        var settings = new WizardSettings();

        AddonLookup lookup = NewLocator().Find(settings);

        Assert.Equal(AddonState.Ready, lookup.State);
        IAudioAddon addon = lookup.Addon!;
        Assert.Equal(AudioContract.Version, addon.ContractVersion);
        Assert.NotSame(typeof(AudioAddonJob).Assembly, addon.GetType().Assembly); // loaded again from the add-on folder
        Assert.Equal(AddonVersion, settings.CheckedAddonVersion);
        var error = Assert.Throws<InvalidDataException>(() =>
            addon.Transcribe(Path.Combine(appFolder, "missing.wav"), AudioKind.Guitar, new Progress<AudioStep>(), CancellationToken.None));
        Assert.False(string.IsNullOrWhiteSpace(error.Message)); // the add-on answered through the shared contract
    }

    [Fact]
    public void ChangedFile_IsNamed_AndTheVersionIsNotRemembered()
    {
        InstallAddon();
        File.AppendAllText(Path.Combine(AddonFolder, NaudioFile), "x");
        var settings = new WizardSettings();

        AddonLookup lookup = NewLocator().Find(settings);

        Assert.Equal(AddonState.Problem, lookup.State);
        Assert.Equal("Download the add-on again: NAudio.Core.dll is damaged.", lookup.Message);
        Assert.Equal("", settings.CheckedAddonVersion);
    }

    [Fact]
    public void MissingFile_IsNamed()
    {
        InstallAddon();
        File.Delete(Path.Combine(AddonFolder, NaudioFile));

        AddonLookup lookup = NewLocator().Find(new WizardSettings());

        Assert.Equal("Download the add-on again: NAudio.Core.dll is missing.", lookup.Message);
    }

    [Fact]
    public void MissingList_HasItsOwnSentence()
    {
        InstallAddon();
        File.Delete(Path.Combine(AddonFolder, AddonLocator.FileListName));

        AddonLookup lookup = NewLocator().Find(new WizardSettings());

        Assert.Equal(AddonState.Problem, lookup.State);
        Assert.Equal(AddonMessages.ListMissing, lookup.Message);
    }

    [Fact]
    public void BrokenList_HasItsOwnSentence()
    {
        InstallAddon();
        File.WriteAllText(Path.Combine(AddonFolder, AddonLocator.FileListName), "not a list");

        Assert.Equal(AddonMessages.ListUnreadable, NewLocator().Find(new WizardSettings()).Message);
    }

    [Fact]
    public void CheckedOncePerVersion_ASecondCallDoesNotReadTheFilesAgain_ANewVersionDoes()
    {
        InstallAddon();
        var settings = new WizardSettings();

        NewLocator().Find(settings);
        Assert.Equal(AddonFiles.Length, hashedFiles.Count);

        hashedFiles.Clear();
        NewLocator().Find(settings);
        Assert.Empty(hashedFiles);

        settings.CheckedAddonVersion = "1.0.0"; // an update changes the add-on's version
        NewLocator().Find(settings);
        Assert.Equal(AddonFiles.Length, hashedFiles.Count);
    }

    [Fact]
    public void UnknownContractVersion_GivesAPlainSentence()
    {
        InstallAddon(contractVersion: AudioContract.Version + 1);

        AddonLookup lookup = NewLocator().Find(new WizardSettings());

        Assert.Equal(AddonState.Problem, lookup.State);
        Assert.Equal(AddonMessages.NewerThanApp, lookup.Message);
        Assert.Empty(hashedFiles);
    }

    private string AddonFolder => Path.Combine(appFolder, AddonLocator.FolderName);

    private AddonLocator NewLocator() => new(appFolder, hashedFiles.Add);

    /// <summary>Copies the built add-on into "Audio Add-on" and writes the file list the way release/make-addon.ps1 does.</summary>
    private void InstallAddon(int contractVersion = AudioContract.Version)
    {
        Directory.CreateDirectory(AddonFolder);
        string builtFolder = AppContext.BaseDirectory;
        List<string> list = [$"addon-version: {AddonVersion}", $"contract-version: {contractVersion}"];
        foreach (string name in AddonFiles)
        {
            string target = Path.Combine(AddonFolder, name);
            File.Copy(Path.Combine(builtFolder, name), target);
            list.Add($"{Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(target)))}  {name}");
        }

        File.WriteAllLines(Path.Combine(AddonFolder, AddonLocator.FileListName), list);
    }
}
