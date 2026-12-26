using System.Runtime.InteropServices;
using System.Security.Cryptography;
using GuitarProWizard.Core.Audio;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace GuitarProWizard.AudioAddon;

/// <summary>
/// One ONNX model file, run on the CPU. A job opens each model once: <see cref="Open"/> checks the file against its pinned
/// SHA-256 (a replaced file is refused before it is ever used), the runtime is loaded and the session built on the first
/// <see cref="Run"/>, and <see cref="Dispose"/> releases the session. Problems come as an <see cref="InvalidDataException"/>
/// whose message is one plain sentence, like the rest of the add-on.
/// </summary>
public sealed class OnnxModel : IDisposable
{
    /// <summary>The most CPU threads one model may use, as measured (more did not run faster and made the app sluggish).</summary>
    public const int MaxThreads = 4;

    private readonly string path;
    private Session? session;
    private bool disposed;

    private OnnxModel(string path) => this.path = path;

    /// <summary>
    /// The add-on's models folder. In the app the add-on is loaded from a stream, so its own location is unknown: the folder is
    /// "Audio Add-on\models" next to the app. Tests and the accuracy runner have the add-on's build output as their folder, with "models" in it.
    /// </summary>
    public static string ModelsFolder
    {
        get
        {
            string besideApp = Path.Combine(AppContext.BaseDirectory, AddonLocator.FolderName, ModelFiles.FolderName);
            return Directory.Exists(besideApp) ? besideApp : Path.Combine(AppContext.BaseDirectory, ModelFiles.FolderName);
        }
    }

    /// <summary>Checks that the file exists and has the expected SHA-256; throws one plain sentence when not.</summary>
    public static OnnxModel Open(string path, string expectedSha256)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        string shownName = $"{ModelFiles.FolderName}/{Path.GetFileName(path)}";

        if (!File.Exists(path))
        {
            throw new InvalidDataException(AddonMessages.Missing(shownName));
        }

        if (!HasSum(path, expectedSha256))
        {
            throw new InvalidDataException(AddonMessages.Damaged(shownName));
        }

        return new OnnxModel(path);
    }

    /// <summary>Like <see cref="Open"/>, but returns null with the sentence in <paramref name="problem"/>, so the job can say so in its progress line and use the stage 1 methods.</summary>
    public static OnnxModel? TryOpen(string path, string expectedSha256, out string problem)
    {
        try
        {
            problem = "";
            return Open(path, expectedSha256);
        }
        catch (InvalidDataException error)
        {
            problem = error.Message;
            return null;
        }
    }

    /// <summary>
    /// Runs the model on one input (flat values with their shape) and returns every output by name, flat. The first call loads
    /// the runtime and builds the session.
    /// </summary>
    public IReadOnlyDictionary<string, float[]> Run(string inputName, float[] values, int[] shape)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        ArgumentNullException.ThrowIfNull(values);

        session ??= StartSession();
        try
        {
            return session.Run(inputName, values, shape);
        }
        catch (Exception error) when (RanOutOfMemory(error))
        {
            throw new InvalidDataException(AudioFailures.OutOfMemory, error);
        }
    }

    /// <summary>The names of the model's inputs (starts the session if it is not started yet).</summary>
    public IReadOnlyList<string> InputNames
    {
        get
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            session ??= StartSession();
            return session.InputNames;
        }
    }

    public void Dispose()
    {
        disposed = true;
        session?.Dispose();
        session = null;
    }

    private Session StartSession()
    {
        try
        {
            return new Session(path);
        }
        catch (Exception error) when (error is OnnxRuntimeException or DllNotFoundException or FileLoadException or UnauthorizedAccessException
            or BadImageFormatException or TypeInitializationException or EntryPointNotFoundException or OutOfMemoryException)
        {
            string shownName = $"{ModelFiles.FolderName}/{Path.GetFileName(path)}";
            throw new InvalidDataException(StartFailureSentence(error, HasVisualCppRuntime(), shownName), error);
        }
    }

    /// <summary>
    /// The one plain sentence for a session that could not start. The runtime's file is there but cannot be loaded: a missing Visual C++ runtime is
    /// the first thing to rule out, else Windows or a security program blocked the file. A shortage of memory says so. Any other start failure is a damaged add-on.
    /// </summary>
    public static string StartFailureSentence(Exception error, bool hasVisualCppRuntime, string shownModelName)
    {
        ArgumentNullException.ThrowIfNull(error);

        // A failed native load inside a static constructor comes wrapped.
        Exception cause = error is TypeInitializationException { InnerException: Exception inner } ? inner : error;
        if (RanOutOfMemory(cause))
        {
            return AudioFailures.NoMemoryToStart;
        }

        if (cause is DllNotFoundException or FileLoadException or UnauthorizedAccessException)
        {
            return hasVisualCppRuntime ? AudioFailures.NativeBlocked : AudioFailures.RuntimeMissing;
        }

        return $"Download the add-on again: {shownModelName} could not be started.";
    }

    /// <summary>True when the failure is the machine running out of memory (the runtime says so in its message).</summary>
    public static bool RanOutOfMemory(Exception error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return error is OutOfMemoryException || (error is OnnxRuntimeException && IsAboutMemory(error.Message));
    }

    // ONNX Runtime needs the Visual C++ 2015-2022 runtime (x64) of the machine; it is not shipped with the add-on.
    private static readonly string[] VisualCppRuntimeFiles = ["vcruntime140.dll", "vcruntime140_1.dll", "msvcp140.dll", "msvcp140_1.dll"];

    /// <summary>True when every file of the runtime that onnxruntime.dll needs can be loaded.</summary>
    /// <param name="canLoad">How a file is tried; null = by loading it.</param>
    public static bool HasVisualCppRuntime(Func<string, bool>? canLoad = null) => VisualCppRuntimeFiles.All(canLoad ?? CanLoad);

    private static bool CanLoad(string libraryName)
    {
        if (!NativeLibrary.TryLoad(libraryName, out IntPtr handle))
        {
            return false;
        }

        NativeLibrary.Free(handle);
        return true;
    }

    private static bool IsAboutMemory(string message) =>
        message.Contains("memory", StringComparison.OrdinalIgnoreCase) || message.Contains("alloc", StringComparison.OrdinalIgnoreCase);

    private static bool HasSum(string path, string expectedSha256)
    {
        try
        {
            using FileStream stream = File.OpenRead(path);
            string sum = Convert.ToHexString(SHA256.HashData(stream));
            return string.Equals(sum, expectedSha256, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// The only place that names ONNX Runtime types, so the runtime (managed and native) is loaded when the first
    /// session starts and not when the add-on is loaded.
    /// </summary>
    private sealed class Session : IDisposable
    {
        private readonly SessionOptions options = new();
        private readonly InferenceSession inference;

        public Session(string path)
        {
            // CPU is the runtime's default provider: none is added. One run at a time, so one op runs at once, with up to MaxThreads inside it.
            options.IntraOpNumThreads = MaxThreads;
            options.InterOpNumThreads = 1;
            options.ExecutionMode = ExecutionMode.ORT_SEQUENTIAL;
            options.EnableCpuMemArena = false;
            options.EnableMemoryPattern = false;
            inference = new InferenceSession(path, options);
        }

        public List<string> InputNames => inference.InputMetadata.Keys.ToList();

        public Dictionary<string, float[]> Run(string inputName, float[] values, int[] shape)
        {
            var input = NamedOnnxValue.CreateFromTensor(inputName, new DenseTensor<float>(values, shape));
            using var results = inference.Run([input]);
            return results.ToDictionary(result => result.Name, result => result.AsEnumerable<float>().ToArray());
        }

        public void Dispose()
        {
            inference.Dispose();
            options.Dispose();
        }
    }
}
