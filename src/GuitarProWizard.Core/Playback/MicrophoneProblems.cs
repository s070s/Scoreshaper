namespace GuitarProWizard.Core.Playback;

/// <summary>What the Tuner says about a microphone that cannot be opened.</summary>
public static class MicrophoneProblems
{
    public const string NoMicrophone = "No microphone was found. Plug one in and open the Tuner again, or press a string to hear its note.";

    public const string CouldNotOpen =
        "The microphone could not be opened. Close other programs that use it, then open the Tuner again, or press a string to hear its note.";

    private const int NotFoundCode = unchecked((int)0x80070490);
    private const int AccessDeniedCode = unchecked((int)0x80070005);

    /// <summary>True when Windows does not let the app use the microphone.</summary>
    public static bool IsAccessDenied(Exception error) => error is UnauthorizedAccessException || error.HResult == AccessDeniedCode;

    /// <summary>The sentence for an opening that failed with this code: only "not found" means that there is no microphone.</summary>
    public static string ForFailure(int code) => code == NotFoundCode ? NoMicrophone : CouldNotOpen;

    /// <summary>The large words above the sentence.</summary>
    public static string BigText(string problem) => problem == NoMicrophone ? "No microphone" : "Not listening";
}
