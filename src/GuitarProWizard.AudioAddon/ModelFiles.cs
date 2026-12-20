namespace GuitarProWizard.AudioAddon;

/// <summary>
/// The ONNX model files the add-on ships, in its "models" folder, with the SHA-256 each must have (the add-on refuses a replaced
/// file). The hashes are recorded in release/model-sources.md and pinned again in tests/GuitarProWizard.Tests/Audio/ModelFilesTests.cs.
/// </summary>
public static class ModelFiles
{
    public const string FolderName = "models";

    /// <summary>Basic Pitch (Spotify, Apache-2.0): notes. Spotify's file, unchanged.</summary>
    public const string BasicPitchName = "basic_pitch_nmp.onnx";
    public const string BasicPitchSha256 = "2C3C1D144BFA61AD236E92E169C13535C880469A12A047D4E73451F2C059A0EC";

    /// <summary>beat_this "small0" (CPJKU, MIT), converted by release/convert-beat-this.py: beats and downbeats.</summary>
    public const string BeatThisName = "beat_this_small0.onnx";
    public const string BeatThisSha256 = "79E48CA6496E702037377546E542618C57E8D9A347FC381EDCB424850FDE5906";
}
