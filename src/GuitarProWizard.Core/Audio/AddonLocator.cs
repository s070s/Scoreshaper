using System.Globalization;
using System.Reflection;
using System.Runtime.Loader;
using System.Security.Cryptography;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Audio;

/// <summary>Whether the Audio Add-on is usable: not installed (no message needed), not usable (the message says why), or ready.</summary>
public enum AddonState
{
    NotInstalled,
    Problem,
    Ready,
}

/// <summary>What <see cref="AddonLocator.Find"/> found. <see cref="Message"/> is one plain sentence for the user when the state is Problem.</summary>
public sealed record AddonLookup(AddonState State, IAudioAddon? Addon, string Message);

/// <summary>The plain sentences shown when the add-on cannot be used.</summary>
public static class AddonMessages
{
    public const string ListMissing = "Download the add-on again: its file list (files.sha256) is missing.";
    public const string ListUnreadable = "Download the add-on again: its file list (files.sha256) cannot be read.";
    public const string Unreadable = "The add-on could not be started. Download the add-on again.";
    public const string NewerThanApp = "This Audio Add-on is made for a newer ScoreShaper. Update ScoreShaper, or download the matching add-on.";
    public const string OlderThanApp = "This Audio Add-on is too old for this ScoreShaper. Download the add-on again.";

    /// <summary>The add-on folder was found inside another folder (the zip was extracted into a folder of its own name).</summary>
    public static string TooDeep(string folderName) =>
        $"The add-on is in the folder {folderName}. Move its {AddonLocator.FolderName} folder next to ScoreShaper.exe, then press Check again.";

    /// <summary>A second "Audio Add-on" inside the first (a new folder of that name was chosen in Extract All).</summary>
    public const string InsideItself = "The add-on is one folder too deep: put the Audio Add-on folder that is inside Audio Add-on in place of the outer one, then press Check again.";

    /// <summary>A usable add-on lies one level down, beside an unusable "Audio Add-on" folder.</summary>
    public static string ReplaceWith(string folderName) =>
        $"The add-on is in the folder {folderName}: put its {AddonLocator.FolderName} folder in place of the one next to ScoreShaper.exe, then press Check again.";

    public static string Damaged(string file) => $"Download the add-on again: {file} is damaged. {StillUnzipping}";

    public static string Missing(string file) => $"Download the add-on again: {file} is missing. {StillUnzipping}";

    /// <summary>A file that is held just now: nothing is known to be wrong with it.</summary>
    public static string CannotReadNow(string file) =>
        $"ScoreShaper cannot read {file} right now. Perhaps the add-on is still being unzipped, or your virus scanner is checking it. " +
        "Wait a moment, then press Check again.";

    // A file that is only half unzipped is honestly different or not there yet.
    private const string StillUnzipping = "If the add-on is still being unzipped, wait until that is done and press Check again first.";
}

/// <summary>
/// Finds the Audio Add-on next to the app, checks its files and loads it (never throws; problems come back as a sentence).
///
/// The file list "files.sha256" (written by release/make-addon.ps1) is a UTF-8 text file:
///   addon-version: 1.2.4              the add-on's version
///   contract-version: 3               the AudioContract.Version it was built for (only an equal one is accepted)
///   &lt;64 hex SHA-256&gt;  &lt;relative path with /&gt;   one line per file (the list itself is not in it)
/// Empty lines and lines starting with # are ignored.
/// </summary>
public sealed class AddonLocator
{
    public const string FolderName = "Audio Add-on";
    public const string FileListName = "files.sha256";

    private const string AddonFileName = "GuitarProWizard.AudioAddon.dll";
    private const string AddonVersionKey = "addon-version:";
    private const string ContractVersionKey = "contract-version:";
    private const int Sha256HexLength = 64;

    private readonly string appFolder;
    private readonly string addonFolder;
    private readonly Action<string>? onFileHashed;

    /// <param name="appFolder">The folder the app runs from (AppContext.BaseDirectory; Assembly.Location is empty in a single-file app).</param>
    /// <param name="onFileHashed">Called with each file's relative path when it is read for its sum (lets a test count the work).</param>
    public AddonLocator(string appFolder, Action<string>? onFileHashed = null)
    {
        this.appFolder = appFolder;
        addonFolder = Path.Combine(appFolder, FolderName);
        this.onFileHashed = onFileHashed;
    }

    /// <summary>The locator for the running app.</summary>
    public static AddonLocator ForApp() => new(AppContext.BaseDirectory);

    /// <summary>
    /// Looks again every time it is called (start, and Check again). Files are hashed only when settings.CheckedAddonVersion does not name
    /// this copy of the add-on; after a full pass it is stored there (the caller saves the settings). Otherwise each listed file must only be there.
    /// </summary>
    public AddonLookup Find(WizardSettings settings)
    {
        if (!Directory.Exists(addonFolder))
        {
            string? deepFolder = FolderOneLevelDown(folder => File.Exists(Path.Combine(folder, FileListName)));
            return deepFolder == null
                ? new AddonLookup(AddonState.NotInstalled, null, "")
                : Problem(AddonMessages.TooDeep(deepFolder));
        }

        AddonFileList? list = ReadList(addonFolder, out string listProblem);
        if (list == null)
        {
            string? deeper = listProblem == AddonMessages.ListMissing ? UsableAddonDeeper() : null;
            return Problem(deeper ?? listProblem);
        }

        string? contractProblem = ContractProblem(list.ContractVersion);
        if (contractProblem != null)
        {
            string? deeper = contractProblem == AddonMessages.OlderThanApp ? UsableAddonDeeper() : null;
            return Problem(deeper ?? contractProblem);
        }

        string copy = CopyOf(list);
        string? fileProblem = copy == settings.CheckedAddonVersion ? MissingFile(list) : CheckFiles(list);
        if (fileProblem != null)
        {
            return Problem(fileProblem);
        }

        settings.CheckedAddonVersion = copy;
        return Load();
    }

    /// <summary>
    /// Which copy of the add-on this is: its version, its folder and when its list was made here. The creation time, because the write time comes
    /// out of the zip and is the same in every copy.
    /// </summary>
    private string CopyOf(AddonFileList list) =>
        string.Create(CultureInfo.InvariantCulture, $"{list.AddonVersion}|{Path.GetFullPath(addonFolder)}|{File.GetCreationTimeUtc(Path.Combine(addonFolder, FileListName)):O}");

    private string? MissingFile(AddonFileList list) => list.Files
        .Where(entry => !File.Exists(Path.Combine(addonFolder, entry.RelativePath)))
        .Select(entry => AddonMessages.Missing(entry.RelativePath))
        .FirstOrDefault();

    /// <summary>The sentence that points to an add-on made for this ScoreShaper one level down, or null.</summary>
    private string? UsableAddonDeeper()
    {
        string? folderName = FolderOneLevelDown(folder => ReadList(folder, out _)?.ContractVersion == AudioContract.Version);
        if (folderName == null)
        {
            return null;
        }

        bool isInsideItself = string.Equals(folderName, FolderName, StringComparison.OrdinalIgnoreCase);
        return isInsideItself ? AddonMessages.InsideItself : AddonMessages.ReplaceWith(folderName);
    }

    /// <summary>The name of a folder next to the app whose "Audio Add-on" folder passes the test (an extracted zip put in the wrong place), or null.</summary>
    private string? FolderOneLevelDown(Func<string, bool> holdsAddon)
    {
        try
        {
            return Directory.EnumerateDirectories(appFolder)
                .Where(folder => holdsAddon(Path.Combine(folder, FolderName)))
                .Select(folder => Path.GetFileName(folder))
                .Order(StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static AddonLookup Problem(string message) => new(AddonState.Problem, null, message);

    private static string? ContractProblem(int contractVersion)
    {
        if (contractVersion == AudioContract.Version)
        {
            return null;
        }

        return contractVersion > AudioContract.Version ? AddonMessages.NewerThanApp : AddonMessages.OlderThanApp;
    }

    private static AddonFileList? ReadList(string folder, out string problem)
    {
        problem = AddonMessages.ListMissing;
        string listPath = Path.Combine(folder, FileListName);
        if (!File.Exists(listPath))
        {
            return null;
        }

        string[] lines;
        try
        {
            lines = File.ReadAllLines(listPath);
        }
        catch (Exception error) when (IsHeld(error))
        {
            problem = AddonMessages.CannotReadNow(FileListName);
            return null;
        }
        catch (IOException)
        {
            return null; // gone since the look above
        }

        problem = AddonMessages.ListUnreadable;
        try
        {
            return AddonFileList.Parse(lines);
        }
        catch (IOException)
        {
            return null;
        }
    }

    // A file that is there and cannot be read: another program holds it, or it may not be opened yet.
    private static bool IsHeld(Exception error) =>
        error is UnauthorizedAccessException || (error is IOException and not (FileNotFoundException or DirectoryNotFoundException));

    /// <summary>The sentence for the first damaged, missing or held file, or null when every file matches its sum.</summary>
    private string? CheckFiles(AddonFileList list)
    {
        foreach (AddonFileEntry entry in list.Files)
        {
            string fullPath = Path.GetFullPath(Path.Combine(addonFolder, entry.RelativePath));
            bool insideFolder = fullPath.StartsWith(Path.GetFullPath(addonFolder) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
            if (!insideFolder)
            {
                return AddonMessages.ListUnreadable;
            }

            if (!File.Exists(fullPath))
            {
                return AddonMessages.Missing(entry.RelativePath);
            }

            string? sumProblem = SumProblem(fullPath, entry);
            if (sumProblem != null)
            {
                return sumProblem;
            }
        }

        return null;
    }

    // Only a file that could be read is called damaged.
    private string? SumProblem(string fullPath, AddonFileEntry entry)
    {
        onFileHashed?.Invoke(entry.RelativePath);
        try
        {
            using FileStream stream = File.OpenRead(fullPath);
            string sum = Convert.ToHexString(SHA256.HashData(stream));
            bool matches = string.Equals(sum, entry.Sha256, StringComparison.OrdinalIgnoreCase);
            return matches ? null : AddonMessages.Damaged(entry.RelativePath);
        }
        catch (Exception error) when (IsHeld(error))
        {
            return AddonMessages.CannotReadNow(entry.RelativePath);
        }
        catch (IOException)
        {
            return AddonMessages.Missing(entry.RelativePath);
        }
    }

    private AddonLookup Load()
    {
        try
        {
            // The main file can be held long after the full check has passed.
            File.OpenRead(Path.Combine(addonFolder, AddonFileName)).Dispose();
        }
        catch (Exception error) when (IsHeld(error))
        {
            return Problem(AddonMessages.CannotReadNow(AddonFileName));
        }
        catch (IOException)
        {
            return Problem(AddonMessages.Unreadable);
        }

        try
        {
            var context = new AddonLoadContext(Path.Combine(addonFolder, AddonFileName));
            Assembly assembly = context.LoadFromFile(Path.Combine(addonFolder, AddonFileName));
            Type? addonType = assembly.GetTypes().FirstOrDefault(type => typeof(IAudioAddon).IsAssignableFrom(type) && type is { IsAbstract: false, IsInterface: false });
            if (addonType == null || Activator.CreateInstance(addonType) is not IAudioAddon addon)
            {
                return Problem(AddonMessages.Unreadable);
            }

            string? contractProblem = ContractProblem(addon.ContractVersion);
            return contractProblem == null
                ? new AddonLookup(AddonState.Ready, addon, "")
                : Problem(contractProblem);
        }
        catch (Exception error) when (error is IOException or BadImageFormatException or ReflectionTypeLoadException
            or TargetInvocationException or MissingMethodException or TypeLoadException or UnauthorizedAccessException or InvalidOperationException)
        {
            return Problem(AddonMessages.Unreadable);
        }
    }

    /// <summary>The add-on's own load context: Core comes from the app (so the interface types match), everything else from the add-on's folder.</summary>
    private sealed class AddonLoadContext(string addonPath) : AssemblyLoadContext("Audio Add-on")
    {
        private static readonly string CoreName = typeof(IAudioAddon).Assembly.GetName().Name!;
        private readonly AssemblyDependencyResolver resolver = new(addonPath);

        protected override Assembly? Load(AssemblyName assemblyName)
        {
            if (assemblyName.Name == CoreName)
            {
                return null; // falls back to the default context, where the app's Core is already loaded
            }

            string? path = resolver.ResolveAssemblyToPath(assemblyName);
            path ??= Path.Combine(Path.GetDirectoryName(addonPath)!, assemblyName.Name + ".dll");
            return File.Exists(path) ? LoadFromFile(path) : null;
        }

        /// <summary>
        /// Native files (ONNX Runtime's onnxruntime.dll) come from the add-on's folder too. The managed DLLs are read from a stream,
        /// so the runtime's own search would not know where the add-on lives.
        /// </summary>
        protected override IntPtr LoadUnmanagedDll(string unmanagedDllName)
        {
            string? path = resolver.ResolveUnmanagedDllToPath(unmanagedDllName);
            path ??= Path.Combine(Path.GetDirectoryName(addonPath)!, unmanagedDllName + ".dll");
            return File.Exists(path) ? LoadUnmanagedDllFromPath(path) : IntPtr.Zero;
        }

        /// <summary>Reads the managed files into memory, so those can be replaced; onnxruntime.dll stays locked until the program ends (an update needs it closed).</summary>
        public Assembly LoadFromFile(string path)
        {
            using FileStream stream = File.OpenRead(path);
            return LoadFromStream(stream);
        }
    }

    private sealed record AddonFileEntry(string RelativePath, string Sha256);

    private sealed record AddonFileList(string AddonVersion, int ContractVersion, IReadOnlyList<AddonFileEntry> Files)
    {
        /// <summary>Reads the list; one with a missing header or a bad line throws <see cref="IOException"/> so the caller shows one sentence.</summary>
        public static AddonFileList Parse(IEnumerable<string> lines)
        {
            string? addonVersion = null;
            int? contractVersion = null;
            var files = new List<AddonFileEntry>();

            foreach (string rawLine in lines)
            {
                string line = rawLine.Trim();
                if (line.Length == 0 || line.StartsWith('#'))
                {
                    continue;
                }

                if (line.StartsWith(AddonVersionKey, StringComparison.Ordinal))
                {
                    addonVersion = line[AddonVersionKey.Length..].Trim();
                }
                else if (line.StartsWith(ContractVersionKey, StringComparison.Ordinal))
                {
                    contractVersion = int.TryParse(line[ContractVersionKey.Length..].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int number) ? number : null;
                }
                else
                {
                    files.Add(ParseFileLine(line));
                }
            }

            if (string.IsNullOrEmpty(addonVersion) || contractVersion == null || files.Count == 0)
            {
                throw new IOException("The file list is incomplete.");
            }

            return new AddonFileList(addonVersion, contractVersion.Value, files);
        }

        private static AddonFileEntry ParseFileLine(string line)
        {
            string[] parts = line.Split(' ', 2, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            bool valid = parts.Length == 2 && parts[0].Length == Sha256HexLength && parts[0].All(char.IsAsciiHexDigit);
            if (!valid)
            {
                throw new IOException("A line of the file list is not understood.");
            }

            return new AddonFileEntry(parts[1].Replace('/', Path.DirectorySeparatorChar), parts[0]);
        }
    }
}
