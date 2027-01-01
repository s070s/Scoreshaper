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

    public AddonLocatorTests()
    {
        DeleteFoldersOfEarlierRuns();
        Directory.CreateDirectory(appFolder);
    }

    // A loaded native file stays locked until its run ends, so a later run removes the folder.
    private static void DeleteFoldersOfEarlierRuns()
    {
        string temporaryFolder = Path.Combine(Path.GetTempPath(), "claude");
        if (!Directory.Exists(temporaryFolder))
        {
            return;
        }

        DateTime oldest = DateTime.UtcNow.AddHours(-1);
        foreach (string folder in Directory.GetDirectories(temporaryFolder, "addon-locator-tests-*"))
        {
            DeleteIfOlder(folder, oldest);
        }
    }

    private static void DeleteIfOlder(string folder, DateTime oldest)
    {
        try
        {
            if (Directory.GetCreationTimeUtc(folder) < oldest)
            {
                Directory.Delete(folder, recursive: true);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Still in use by a run that goes on; a later run tries again.
        }
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(appFolder, recursive: true);
        }
        catch (UnauthorizedAccessException)
        {
            // A native file the test loaded (onnxruntime.dll) stays locked until the process ends; the temp folder is left for the next clean-up.
        }
    }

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
        Assert.StartsWith(AddonVersion + "|", settings.CheckedAddonVersion);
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
        Assert.Equal("Download the add-on again: NAudio.Core.dll is damaged. If the add-on is still being unzipped, wait until that is done and press Check again first.", lookup.Message);
        Assert.Equal("", settings.CheckedAddonVersion);
    }

    [Fact]
    public void MissingFile_IsNamed()
    {
        InstallAddon();
        File.Delete(Path.Combine(AddonFolder, NaudioFile));

        AddonLookup lookup = NewLocator().Find(new WizardSettings());

        Assert.Equal("Download the add-on again: NAudio.Core.dll is missing. If the add-on is still being unzipped, wait until that is done and press Check again first.", lookup.Message);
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

    [Theory]
    [InlineData("GuitarProWizard.AudioAddon.dll")]
    [InlineData(NaudioFile)]
    public void AFileDeletedAfterAGoodCheck_IsNamed_WithoutReadingAnyFile(string file)
    {
        InstallAddon();
        var settings = new WizardSettings();
        NewLocator().Find(settings);
        File.Delete(Path.Combine(AddonFolder, file));
        hashedFiles.Clear();

        AddonLookup lookup = NewLocator().Find(settings);

        Assert.Equal(AddonMessages.Missing(file), lookup.Message);
        Assert.Empty(hashedFiles);
    }

    [Fact]
    public void AMainFileThatIsMissingAndNotListed_EndsInAPlainSentence()
    {
        InstallAddon();
        string listPath = Path.Combine(AddonFolder, AddonLocator.FileListName);
        File.WriteAllLines(listPath, File.ReadAllLines(listPath).Where(line => !line.EndsWith("GuitarProWizard.AudioAddon.dll", StringComparison.Ordinal)).ToArray());
        File.Delete(Path.Combine(AddonFolder, "GuitarProWizard.AudioAddon.dll"));

        AddonLookup lookup = NewLocator().Find(new WizardSettings());

        Assert.Equal(AddonMessages.Unreadable, lookup.Message);
    }

    [Fact]
    public void CheckAgain_ReadsEveryFileAndNamesADamagedOne_AndForgetsTheEarlierPass()
    {
        InstallAddon();
        var settings = new WizardSettings();
        int saves = 0;
        var screen = new AudioAddonScreen(NewLocator().Find, () => settings, () => saves++);
        screen.Check();
        Assert.Equal(AudioScreen.Stages, screen.Screen);
        File.AppendAllText(Path.Combine(AddonFolder, NaudioFile), "x");

        screen.CheckAllAgain();

        Assert.Equal(AddonMessages.Damaged(NaudioFile), screen.ProblemText);
        Assert.Equal("", settings.CheckedAddonVersion);
        Assert.Equal(2, saves);
    }

    [Fact]
    public void TheSameVersionInAnotherFolder_IsReadAgain()
    {
        InstallAddon();
        var settings = new WizardSettings();
        NewLocator().Find(settings);
        string otherAppFolder = Path.Combine(appFolder, "other");
        Directory.CreateDirectory(otherAppFolder);
        Directory.Move(AddonFolder, Path.Combine(otherAppFolder, AddonLocator.FolderName));
        hashedFiles.Clear();

        new AddonLocator(otherAppFolder, hashedFiles.Add).Find(settings);

        Assert.Equal(AddonFiles.Length, hashedFiles.Count);
    }

    [Fact]
    public void ARememberedVersionWithoutTheCopy_CountsAsNotChecked()
    {
        InstallAddon();

        NewLocator().Find(new WizardSettings { CheckedAddonVersion = AddonVersion });

        Assert.Equal(AddonFiles.Length, hashedFiles.Count);
    }

    [Fact]
    public void AnAddonInAFolderOfTheSameName_SaysToPutTheInnerOneInPlaceOfTheOuter()
    {
        InstallAddon();
        string aside = Path.Combine(appFolder, "aside");
        Directory.Move(AddonFolder, aside);
        Directory.CreateDirectory(AddonFolder);
        Directory.Move(aside, Path.Combine(AddonFolder, AddonLocator.FolderName));

        AddonLookup lookup = NewLocator().Find(new WizardSettings());

        Assert.Equal(AddonState.Problem, lookup.State);
        Assert.Equal("The add-on is one folder too deep: put the Audio Add-on folder that is inside Audio Add-on in place of the outer one, then press Check again.", lookup.Message);
    }

    [Fact]
    public void AnOldAddonWithANewOneOneLevelDown_SaysWhereTheNewOneIs()
    {
        InstallAddon(contractVersion: AudioContract.Version - 1);
        WriteListOneLevelDown("ScoreShaper-Audio-Addon-3.0.0", AudioContract.Version);

        AddonLookup lookup = NewLocator().Find(new WizardSettings());

        Assert.Equal("The add-on is in the folder ScoreShaper-Audio-Addon-3.0.0: put its Audio Add-on folder in place of the one next to ScoreShaper.exe, then press Check again.", lookup.Message);
    }

    [Fact]
    public void AnOldAddonWithAnOlderOneOneLevelDown_IsStillCalledTooOld()
    {
        InstallAddon(contractVersion: AudioContract.Version - 1);
        WriteListOneLevelDown("Backup", AudioContract.Version - 1);

        Assert.Equal(AddonMessages.OlderThanApp, NewLocator().Find(new WizardSettings()).Message);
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

    [Fact]
    public void OlderContractVersion_IsRefusedWithTheOlderSentence_AndNothingIsHashedOrLoaded()
    {
        InstallAddon(contractVersion: AudioContract.Version - 1);

        AddonLookup lookup = NewLocator().Find(new WizardSettings());

        Assert.Equal(AddonState.Problem, lookup.State);
        Assert.Null(lookup.Addon);
        Assert.Equal(AddonMessages.OlderThanApp, lookup.Message);
        Assert.Empty(hashedFiles);
    }

    [ModelFact]
    public void LoadedAddon_RunsAModel_WithOnlyTheShippedRuntimeFiles_FromItsOwnFolder()
    {
        InstallAddon(withModels: true);
        AddonLookup lookup = NewLocator().Find(new WizardSettings());
        Assert.Equal(AddonState.Ready, lookup.State);

        // The add-on is loaded from a stream into its own context; its ONNX Runtime must come from the add-on's folder.
        Type modelType = lookup.Addon!.GetType().Assembly.GetType("GuitarProWizard.AudioAddon.OnnxModel")!;
        string modelPath = Path.Combine(AddonFolder, "models", ModelFiles.BeatThisName);
        var model = (IDisposable)modelType.GetMethod("Open")!.Invoke(null, [modelPath, ModelFiles.BeatThisSha256])!;
        int[] shape = [1, 300, 128];
        using (model)
        {
            var answer = (IReadOnlyDictionary<string, float[]>)modelType.GetMethod("Run")!.Invoke(model, ["spectrogram", new float[300 * 128], shape])!;
            Assert.Equal(300, answer["beat"].Length);
        }

        string runtimeFile = Path.Combine(AddonFolder, "onnxruntime.dll");
        Assert.Contains(System.Diagnostics.Process.GetCurrentProcess().Modules.Cast<System.Diagnostics.ProcessModule>(),
            module => string.Equals(module.FileName, runtimeFile, StringComparison.OrdinalIgnoreCase));
    }

    [ModelFact]
    public void FileList_HasAHashLineForEveryFile_IncludingBothModels_AndTheFolderIsReady()
    {
        InstallAddon(withModels: true);

        string[] lines = File.ReadAllLines(Path.Combine(AddonFolder, AddonLocator.FileListName)).Skip(2).ToArray();
        string[] files = Directory.GetFiles(AddonFolder, "*", SearchOption.AllDirectories)
            .Where(path => !path.EndsWith(AddonLocator.FileListName, StringComparison.Ordinal))
            .Select(path => Path.GetRelativePath(AddonFolder, path).Replace('\\', '/'))
            .ToArray();

        Assert.Equal(files.Length, lines.Length);
        foreach (string file in files)
        {
            string hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(AddonFolder, file.Replace('/', Path.DirectorySeparatorChar)))));
            Assert.Contains($"{hash}  {file}", lines);
        }

        Assert.Contains(lines, line => line.EndsWith($"  {ModelFiles.FolderName}/{ModelFiles.BasicPitchName}", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.EndsWith($"  {ModelFiles.FolderName}/{ModelFiles.BeatThisName}", StringComparison.Ordinal));
        Assert.Equal(AddonState.Ready, NewLocator().Find(new WizardSettings()).State);
    }

    [Fact]
    public void EqualContractVersion_IsReady()
    {
        InstallAddon(contractVersion: AudioContract.Version);

        Assert.Equal(AddonState.Ready, NewLocator().Find(new WizardSettings()).State);
    }

    [Theory]
    [InlineData(NaudioFile)]
    [InlineData(AddonLocator.FileListName)]
    [InlineData("GuitarProWizard.AudioAddon.dll")]
    public void AFileThatAnotherProgramHolds_IsNotCalledDamaged_AndIsReadOnTheNextCheck(string held)
    {
        InstallAddon();
        var settings = new WizardSettings();

        using (new FileStream(Path.Combine(AddonFolder, held), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            AddonLookup lookup = NewLocator().Find(settings);

            Assert.Equal(AddonState.Problem, lookup.State);
            Assert.Equal(AddonMessages.CannotReadNow(held), lookup.Message);
            Assert.Equal("", settings.CheckedAddonVersion);
        }

        Assert.Equal(AddonState.Ready, NewLocator().Find(settings).State);
    }

    [Fact]
    public void AMainFileHeldAfterTheFullCheck_IsSaidToBeUnreadableJustNow()
    {
        InstallAddon();
        var settings = new WizardSettings();
        Assert.Equal(AddonState.Ready, NewLocator().Find(settings).State);
        using var held = new FileStream(Path.Combine(AddonFolder, "GuitarProWizard.AudioAddon.dll"), FileMode.Open, FileAccess.Read, FileShare.None);

        AddonLookup lookup = NewLocator().Find(settings);

        Assert.Equal(AddonMessages.CannotReadNow("GuitarProWizard.AudioAddon.dll"), lookup.Message);
    }

    private string AddonFolder => Path.Combine(appFolder, AddonLocator.FolderName);

    private void WriteListOneLevelDown(string folderName, int contractVersion)
    {
        string folder = Path.Combine(appFolder, folderName, AddonLocator.FolderName);
        Directory.CreateDirectory(folder);
        File.WriteAllLines(Path.Combine(folder, AddonLocator.FileListName), ["addon-version: 3.0.0", $"contract-version: {contractVersion}", $"{new string('0', 64)}  a.dll"]);
    }

    private AddonLocator NewLocator() => new(appFolder, hashedFiles.Add);

    /// <summary>Copies the built add-on into "Audio Add-on" and writes the file list the way release/make-addon.ps1 does.</summary>
    private void InstallAddon(int contractVersion = AudioContract.Version, bool withModels = false)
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

        if (withModels)
        {
            // What release/make-addon.ps1 adds: ONNX Runtime (managed DLL and the win-x64 native file, both in the folder's root) and the models.
            (string From, string To)[] extras =
            [
                ("Microsoft.ML.OnnxRuntime.dll", "Microsoft.ML.OnnxRuntime.dll"),
                (Path.Combine("runtimes", "win-x64", "native", "onnxruntime.dll"), "onnxruntime.dll"),
                (Path.Combine(ModelFiles.FolderName, ModelFiles.BeatThisName), $"{ModelFiles.FolderName}/{ModelFiles.BeatThisName}"),
                (Path.Combine(ModelFiles.FolderName, ModelFiles.BasicPitchName), $"{ModelFiles.FolderName}/{ModelFiles.BasicPitchName}"),
            ];
            foreach ((string from, string to) in extras)
            {
                string target = Path.Combine(AddonFolder, to.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(Path.Combine(builtFolder, from), target);
                list.Add($"{Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(target)))}  {to}");
            }
        }

        File.WriteAllLines(Path.Combine(AddonFolder, AddonLocator.FileListName), list);
    }
}
