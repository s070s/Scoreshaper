using GuitarProWizard.Core.Audio;
using GuitarProWizard.Core.Loading;

namespace GuitarProWizard.Core.Playback;

/// <summary>
/// Which sentence a sound file gets when Windows could not read it (beside <see cref="AudioFailures"/>): the Editor and the Audio Add-on ask here, only after the
/// reading failed, so no file that can be read is refused.
/// </summary>
public static class SoundFileFailures
{
    public const string WrongKind =
        "ScoreShaper cannot read this sound file: it is damaged, or it holds another kind of sound than its ending says. Download it again, or export it as WAV or MP3 with a program that plays it.";

    public const string NoDecoder = "This Windows cannot decode the sound in this file. Open it in the program it was made with and export it as WAV or MP3.";

    // Media Foundation's "no handler for this file" codes, and its "no decoder" code.
    private const int UnsupportedByteStream = unchecked((int)0xC00D36C4);
    private const int UnsupportedFormat = unchecked((int)0xC00D36B4);
    private const int NoDecoderCode = unchecked((int)0xC00D5212);

    private static readonly string[] SoundEndings = [".wav", ".mp3", ".flac", ".m4a"];

    /// <summary>The sentence for a file that Windows' reader refused with this code.</summary>
    public static string AfterFailedRead(string path, int code) => WhyNotOpened(path) ?? ForCode(path, code);

    /// <summary>The sentence for a file that another program holds, or that may not be read; null when it can be opened (the file itself is the trouble then).</summary>
    public static string? WhyNotOpened(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            return null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return ReadFailures.Describe(error, path);
        }
    }

    private static string ForCode(string path, int code)
    {
        if (code == NoDecoderCode)
        {
            return NoDecoder;
        }

        if (code is not (UnsupportedByteStream or UnsupportedFormat))
        {
            return AudioFailures.Damaged;
        }

        bool hasSoundEnding = SoundEndings.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);
        return hasSoundEnding ? WrongKind : AudioFailures.UnknownFormat;
    }
}
