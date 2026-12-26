using GuitarProWizard.AudioAddon;
using GuitarProWizard.Core.Audio;

namespace GuitarProWizard.Tests.Audio;

/// <summary>
/// Runs only when the add-on's model files are in the add-on's build output ("models" beside the add-on's DLL, copied by the add-on project),
/// and says so when they are not: the test run lists it as skipped with this message, it never passes silently.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class ModelFactAttribute : FactAttribute
{
    public ModelFactAttribute()
    {
        string[] missing = new[] { ModelFiles.BasicPitchName, ModelFiles.BeatThisName }
            .Where(name => !File.Exists(Path.Combine(OnnxModel.ModelsFolder, name)))
            .ToArray();
        if (missing.Length > 0)
        {
            Skip = $"Model file(s) {string.Join(", ", missing)} not found in {OnnxModel.ModelsFolder}: build the add-on project so it copies its models folder.";
        }
    }
}

/// <summary>The ONNX model loader: the hash check, the lazy start, a tiny known sound through Basic Pitch, and release at the end. No sound device is used.</summary>
public sealed class OnnxModelTests : IDisposable
{
    private const int BasicPitchSamples = 43844; // the 2 s window Basic Pitch takes, at 22050 Hz
    private const int BasicPitchSampleRate = 22050;
    private const int FirstPianoKey = 21; // the model's lowest note bin is MIDI note 21 (A0)
    private const string NoteOutput = "StatefulPartitionedCall:1";
    private const int NoteFrames = 172;
    private const int NoteBins = 88;
    private const int FirstSteadyFrame = 20; // skip the first and last frames, where the window edge blurs the picture
    private const int LastSteadyFrame = 150;
    private const int BeatThisBins = 128;
    private const int BeatThisFrames = 300;

    private readonly string folder = Path.Combine(Path.GetTempPath(), "claude", "onnx-model-tests-" + Guid.NewGuid().ToString("N"));

    public OnnxModelTests() => Directory.CreateDirectory(folder);

    public void Dispose() => Directory.Delete(folder, recursive: true);

    private static string BasicPitchPath => Path.Combine(OnnxModel.ModelsFolder, ModelFiles.BasicPitchName);

    private static string BeatThisPath => Path.Combine(OnnxModel.ModelsFolder, ModelFiles.BeatThisName);

    /// <summary>The note (MIDI number) the model hears most in the steady part of a sine tone.</summary>
    private static int LoudestNoteOfSine(OnnxModel model, double hertz)
    {
        float[] sound = new float[BasicPitchSamples];
        for (int index = 0; index < sound.Length; index++)
        {
            sound[index] = (float)(0.5 * Math.Sin(2 * Math.PI * hertz * index / BasicPitchSampleRate));
        }

        float[] notes = model.Run("serving_default_input_2:0", sound, [1, BasicPitchSamples, 1])[NoteOutput];
        Assert.Equal(NoteFrames * NoteBins, notes.Length);

        var strengthPerNote = new double[NoteBins];
        for (int frame = FirstSteadyFrame; frame < LastSteadyFrame; frame++)
        {
            for (int bin = 0; bin < NoteBins; bin++)
            {
                strengthPerNote[bin] += notes[frame * NoteBins + bin];
            }
        }

        return Array.IndexOf(strengthPerNote, strengthPerNote.Max()) + FirstPianoKey;
    }

    [ModelFact]
    public void BasicPitch_HearsTheNoteOfAKnownSine()
    {
        using OnnxModel model = OnnxModel.Open(BasicPitchPath, ModelFiles.BasicPitchSha256);

        Assert.Equal(69, LoudestNoteOfSine(model, 440.0)); // A4
        Assert.Equal(57, LoudestNoteOfSine(model, 220.0)); // A3, with the same session
    }

    [ModelFact]
    public void BeatThis_GivesOneBeatAndDownbeatValuePerFrame()
    {
        using OnnxModel model = OnnxModel.Open(BeatThisPath, ModelFiles.BeatThisSha256);

        var answer = model.Run("spectrogram", new float[BeatThisFrames * BeatThisBins], [1, BeatThisFrames, BeatThisBins]);

        Assert.Equal(BeatThisFrames, answer["beat"].Length);
        Assert.Equal(BeatThisFrames, answer["downbeat"].Length);
        Assert.Equal(-8.956f, answer["beat"][0], precision: 1); // what PyTorch and the Python runtime give for this silent input
        Assert.All(answer["beat"], value => Assert.True(float.IsFinite(value)));
    }

    [Fact]
    public void ReplacedFile_IsRefusedBeforeAnyUse_WithASentenceNamingTheFile()
    {
        string replaced = Path.Combine(folder, ModelFiles.BasicPitchName);
        File.WriteAllText(replaced, "a different file");

        var error = Assert.Throws<InvalidDataException>(() => OnnxModel.Open(replaced, ModelFiles.BasicPitchSha256));

        Assert.Equal("Download the add-on again: models/basic_pitch_nmp.onnx is damaged.", error.Message);
        Assert.Null(OnnxModel.TryOpen(replaced, ModelFiles.BasicPitchSha256, out string problem));
        Assert.Equal(error.Message, problem);
    }

    [ModelFact]
    public void ADifferentValidModel_UnderTheWrongName_IsRefused()
    {
        string swapped = Path.Combine(folder, ModelFiles.BasicPitchName);
        File.Copy(BeatThisPath, swapped);

        Assert.Throws<InvalidDataException>(() => OnnxModel.Open(swapped, ModelFiles.BasicPitchSha256));
    }

    [Fact]
    public void MissingFile_SaysItIsMissing()
    {
        string missing = Path.Combine(folder, ModelFiles.BeatThisName);

        var error = Assert.Throws<InvalidDataException>(() => OnnxModel.Open(missing, ModelFiles.BeatThisSha256));

        Assert.Equal("Download the add-on again: models/beat_this_small0.onnx is missing.", error.Message);
    }

    [Fact]
    public void NotAModel_WithTheRightHash_OpensButFailsOnFirstUse_WithASentence()
    {
        string path = Path.Combine(folder, "fake.onnx");
        File.WriteAllText(path, "not an onnx file");
        string sum = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path)));

        using OnnxModel model = OnnxModel.Open(path, sum); // nothing is loaded yet
        var error = Assert.Throws<InvalidDataException>(() => model.Run("input", [0f], [1]));

        Assert.Equal("Download the add-on again: models/fake.onnx could not be started.", error.Message);
    }

    [ModelFact]
    public void AfterDispose_TheModelCannotRun()
    {
        OnnxModel model = OnnxModel.Open(BeatThisPath, ModelFiles.BeatThisSha256);
        model.Run("spectrogram", new float[BeatThisFrames * BeatThisBins], [1, BeatThisFrames, BeatThisBins]);

        model.Dispose();

        Assert.Throws<ObjectDisposedException>(() => model.Run("spectrogram", new float[BeatThisFrames * BeatThisBins], [1, BeatThisFrames, BeatThisBins]));
        model.Dispose(); // a second Dispose is harmless
    }

    // --- SS-AU2-FAILS: what a session that cannot start, or runs out of memory, says ---

    private const string ShownName = "models/beat_this_small0.onnx";

    [Theory]
    [InlineData(typeof(DllNotFoundException), true)]
    [InlineData(typeof(FileLoadException), true)]
    [InlineData(typeof(UnauthorizedAccessException), true)]
    public void StartFailure_NativeFileThatCannotBeLoaded_IsBlockedWhenTheVisualCppRuntimeIsThere_ElseTheRuntimeIsMissing(Type failure, bool hasRuntime)
    {
        var error = (Exception)Activator.CreateInstance(failure, "onnxruntime.dll")!;

        Assert.Equal(AudioFailures.NativeBlocked, OnnxModel.StartFailureSentence(error, hasVisualCppRuntime: hasRuntime, ShownName));
        Assert.Equal(AudioFailures.RuntimeMissing, OnnxModel.StartFailureSentence(error, hasVisualCppRuntime: !hasRuntime, ShownName));
    }

    [Theory]
    [InlineData("vcruntime140.dll")]
    [InlineData("vcruntime140_1.dll")]
    [InlineData("msvcp140.dll")]
    [InlineData("msvcp140_1.dll")]
    public void StartFailure_WithOneFileOfTheVisualCppRuntimeMissing_SaysTheRuntimeIsMissing(string missing)
    {
        bool hasRuntime = OnnxModel.HasVisualCppRuntime(file => file != missing);

        Assert.Equal(AudioFailures.RuntimeMissing, OnnxModel.StartFailureSentence(new DllNotFoundException("onnxruntime.dll"), hasRuntime, ShownName));
    }

    [Fact]
    public void StartFailure_WithAllFourRuntimeFilesThere_SaysTheFileWasBlocked()
    {
        bool hasRuntime = OnnxModel.HasVisualCppRuntime(_ => true);

        Assert.Equal(AudioFailures.NativeBlocked, OnnxModel.StartFailureSentence(new DllNotFoundException("onnxruntime.dll"), hasRuntime, ShownName));
    }

    [Fact]
    public void StartFailure_ALoadFailureInsideAStaticConstructor_IsReadLikeItsCause()
    {
        var wrapped = new TypeInitializationException("Microsoft.ML.OnnxRuntime.NativeMethods", new DllNotFoundException("onnxruntime.dll"));

        Assert.Equal(AudioFailures.RuntimeMissing, OnnxModel.StartFailureSentence(wrapped, hasVisualCppRuntime: false, ShownName));
        Assert.Equal(AudioFailures.NativeBlocked, OnnxModel.StartFailureSentence(wrapped, hasVisualCppRuntime: true, ShownName));
    }

    [Fact]
    public void StartFailure_AnythingElse_SaysDownloadTheAddOnAgain_WithTheFileAndNoExceptionText()
    {
        string sentence = OnnxModel.StartFailureSentence(new BadImageFormatException("secret details"), hasVisualCppRuntime: true, ShownName);

        Assert.Equal("Download the add-on again: models/beat_this_small0.onnx could not be started.", sentence);
        Assert.DoesNotContain("secret", sentence);
    }

    [Fact]
    public void RanOutOfMemory_IsTrueForOutOfMemory_AndFalseForOtherFailures()
    {
        Assert.True(OnnxModel.RanOutOfMemory(Activator.CreateInstance<OutOfMemoryException>())); // made by type: the analyzer reserves "new" for the runtime
        Assert.False(OnnxModel.RanOutOfMemory(new InvalidOperationException("out of memory")));
        Assert.False(OnnxModel.RanOutOfMemory(new BadImageFormatException()));
    }

    [Fact]
    public void StartFailure_ForLackOfMemory_AsksToCloseOtherPrograms_AndIsNoProblemOfTheAddOn()
    {
        var error = Activator.CreateInstance<OutOfMemoryException>(); // made by type: the analyzer reserves "new" for the runtime

        string sentence = OnnxModel.StartFailureSentence(error, hasVisualCppRuntime: true, ShownName);

        Assert.Equal("This PC has too little free memory to start the Audio Add-on. Close other programs, then try again.", sentence);
        Assert.False(AudioFailures.IsAddonProblem(sentence));
    }
}
