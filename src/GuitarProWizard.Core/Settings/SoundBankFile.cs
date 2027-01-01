using System.Buffers.Binary;
using System.Text;
using GuitarProWizard.Core.Help;

namespace GuitarProWizard.Core.Settings;

/// <summary>
/// The quick look at a sound bank file before it is loaded: it must exist, end in .sf2, start like a SoundFont file (RIFF, then "sfbk") and have no
/// chunk with a length below zero (the loader would read such a chunk for ever). A file that passes can still be broken inside; the loader finds
/// that, and the page says so in its own sentence. Also the sentences about the bank that Export as audio and the Sound page say.
/// </summary>
public static class SoundBankFile
{
    public const string Extension = ".sf2";

    /// <summary>What the page says when a file cannot be used as a sound bank.</summary>
    public const string NotABankSentence = "That file is not a sound bank ScoreShaper can use. Choose a file that ends in .sf2.";

    public const string MissingSentence = "That sound bank file is not there any more.";

    /// <summary>The bank that comes with the app.</summary>
    public static readonly string BuiltInPath = Path.Combine(AppContext.BaseDirectory, "Sounds", "GeneralUser-GS.sf2");

    public const string BuiltInUnusableSentence = "ScoreShaper's own sound bank is missing or damaged. Put the Sounds folder back next to ScoreShaper.exe, or unzip ScoreShaper again (right-click the zip, Extract All).";

    private const string ChooseAnotherBank = "Choose another bank or the built-in one in All settings, Sound.";

    private const int HeaderLength = 12;
    // A chunk starts with four letters and its length; a list has four more letters that say what it holds.
    private const int ChunkHeadLength = 8;
    private const int ListTypeLength = 4;
    private const int ListsInABank = 3;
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
            bool isBank = count == HeaderLength && IsBankHeader(header) && !HasNegativeLength(stream);
            return isBank ? "" : NotABankSentence;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The file may be a fine bank that another program holds, so this is not said to be the wrong kind of file.
            return ErrorText.Describe(error, "The sound bank could not be opened", ErrorText.TryAgainOrSupport);
        }
    }

    private static bool IsBankHeader(byte[] header) =>
        Encoding.ASCII.GetString(header, 0, 4) == FileMark && Encoding.ASCII.GetString(header, 8, 4) == BankMark;

    /// <summary>
    /// Steps over the heads of the three lists and of the chunks in them; only the heads are read, so it is quick for a bank of any size.
    /// It stops without a complaint at a head that cannot be read or a length that leaves its list or the file: the loader finds that itself.
    /// </summary>
    private static bool HasNegativeLength(FileStream stream)
    {
        long position = HeaderLength;
        for (int list = 0; list < ListsInABank; list++)
        {
            if (ReadLength(stream, position) is not int length)
            {
                return false;
            }

            long end = position + ChunkHeadLength + length;
            if (length < 0 || end > stream.Length)
            {
                return length < 0;
            }

            if (HasNegativeLengthInList(stream, position + ChunkHeadLength + ListTypeLength, end))
            {
                return true;
            }

            position = end;
        }

        return false;
    }

    private static bool HasNegativeLengthInList(FileStream stream, long position, long listEnd)
    {
        while (position + ChunkHeadLength <= listEnd && ReadLength(stream, position) is int length)
        {
            long end = position + ChunkHeadLength + length;
            if (length < 0 || end > listEnd)
            {
                return length < 0;
            }

            position = end;
        }

        return false;
    }

    /// <summary>The length in the chunk head at the place; null when the file ends before it.</summary>
    private static int? ReadLength(FileStream stream, long position)
    {
        byte[] head = new byte[ChunkHeadLength];
        stream.Position = position;
        int count = stream.ReadAtLeast(head, ChunkHeadLength, throwOnEndOfStream: false);
        return count == ChunkHeadLength ? BinaryPrimitives.ReadInt32LittleEndian(head.AsSpan(4)) : null;
    }

    /// <summary>
    /// Why Export as audio cannot use a bank that failed the quick look or did not load: it names the file and the page where another is chosen.
    /// </summary>
    public static string ExportSentence(string bankPath, bool isBuiltIn)
    {
        if (isBuiltIn)
        {
            return BuiltInUnusableSentence;
        }

        string fault = File.Exists(bankPath) ? "cannot be used" : "is not there any more";
        return $"The sound bank {Path.GetFileName(bankPath)} {fault}. {ChooseAnotherBank}";
    }

    /// <summary>
    /// Why Windows' sound plays although another bank is chosen: the file is gone or cannot be opened. <paramref name="unreadableSentence"/> is
    /// said for a file that can be opened and does not load.
    /// </summary>
    public static string ChosenNotUsedSentence(string bankPath, string unreadableSentence)
    {
        string problem = Problem(bankPath);
        if (problem == MissingSentence)
        {
            return $"The sound bank {Path.GetFileName(bankPath)} is not there any more, so Windows' sound plays. {ChooseAnotherBank}";
        }

        bool cannotBeOpened = problem.Length > 0 && problem != NotABankSentence;
        return cannotBeOpened ? $"{problem} Windows' sound plays. {ChooseAnotherBank}" : unreadableSentence;
    }

    /// <summary>The line of the Export as audio window: with Windows' sound chosen the file sounds unlike Play. "" otherwise.</summary>
    public static string ExportWindowNote(SoundEngine engine) =>
        engine == SoundEngine.Windows ? "The file is made with ScoreShaper's own sound, not with Windows' sound." : "";

    /// <summary>The bank in use as the Sound page shows it: with Windows' sound chosen it is only for Export as audio.</summary>
    public static string InUseText(string bankText, SoundEngine engine) =>
        engine == SoundEngine.Windows ? $"{bankText} (used for Export as audio)" : bankText;

    /// <summary>What the Sound page says after a bank was chosen.</summary>
    public static string ChosenSentence(string bankName, SoundEngine engine)
    {
        string when = engine == SoundEngine.Windows ? "for Export as audio" : "from the next Play";
        return $"{bankName} is used {when}.";
    }
}
