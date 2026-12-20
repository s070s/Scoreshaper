using System.Text;

namespace GuitarProWizard.Core.Settings;

/// <summary>
/// The quick look at a sound bank file before it is loaded: it must exist, end in .sf2 and start like a SoundFont file (RIFF, then "sfbk"). A file that
/// passes can still be broken inside; the loader finds that, and the page says so in its own sentence.
/// </summary>
public static class SoundBankFile
{
    public const string Extension = ".sf2";

    /// <summary>What the page says when a file cannot be used as a sound bank.</summary>
    public const string NotABankSentence = "That file is not a sound bank ScoreShaper can use. Choose a file that ends in .sf2.";

    public const string MissingSentence = "That sound bank file is not there any more.";

    private const int HeaderLength = 12;
    private const string FileMark = "RIFF";
    private const string BankMark = "sfbk";

    /// <summary>"" when the file looks like a sound bank, else a plain sentence. Never throws.</summary>
    public static string Problem(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !path.EndsWith(Extension, StringComparison.OrdinalIgnoreCase))
        {
            return NotABankSentence;
        }

        try
        {
            if (!File.Exists(path))
            {
                return MissingSentence;
            }

            byte[] header = new byte[HeaderLength];
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            int count = stream.ReadAtLeast(header, HeaderLength, throwOnEndOfStream: false);
            return count == HeaderLength && IsBankHeader(header) ? "" : NotABankSentence;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return NotABankSentence;
        }
    }

    private static bool IsBankHeader(byte[] header) =>
        Encoding.ASCII.GetString(header, 0, 4) == FileMark && Encoding.ASCII.GetString(header, 8, 4) == BankMark;
}
