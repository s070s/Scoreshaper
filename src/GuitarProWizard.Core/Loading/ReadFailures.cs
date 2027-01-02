using System.IO.Compression;
using System.Text;
using GuitarProWizard.Core.Midi;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// The plain sentences a musician reads when a song file cannot be read, each with what to do next. Checks of our own
/// throw one of these; for anything else (the file library's own sentences), <see cref="Describe"/> looks at the file
/// and picks the sentence that fits. The raw text goes to the "Details" column of report.csv.
/// </summary>
public static class ReadFailures
{
    public const string Empty = "This file is empty (0 bytes). Download or export it again.";
    public const string OnlyZeros = "This file holds no data (only zeros); it was probably not copied or downloaded completely. Download or export it again.";
    public const string OnlyBlanks = "This file is empty. Download or export it again.";
    public const string CutShort = "This file ends too early; it was probably not downloaded completely. Download or export it again.";

    /// <summary>The warning for a MusicXML file that opens although its end is missing.</summary>
    public const string MusicXmlEndsEarly =
        "This MusicXML file ends early: the end of the song and whole instruments may be missing. Download or export it again.";
    public const string Damaged = "The file is damaged and cannot be read. If you can open it in Guitar Pro, save it again as .gp.";
    public const string OldFileTooLong =
        "This older Guitar Pro file has more than 1,000 bars, 100 tracks or 100 beats in one bar, which ScoreShaper cannot read, " +
        "or it is damaged. Open it in Guitar Pro and save it as .gp.";
    public const string PasswordProtected = "This file is protected with a password. Remove the password and try again.";
    public const string NotEnoughMemory = "There is not enough memory to open this song. Close other programs, then try again.";
    public const string UnsupportedMidi = "This MIDI file counts time in video frames (SMPTE), which is not supported. Export it again as a standard MIDI file.";

    public const string Capella = "ScoreShaper cannot read Capella files. In Capella export the song as MusicXML and open that file.";

    public const string ZipOfSongs =
        "This is a zip file with songs in it. Unzip it first (right-click the zip, Extract All), then open the songs.";

    private const string MusicXmlPackageEnding = ".mxl";
    private const int BytesOfAnEntryToLookAt = 65536;
    private const string CapellaEnding = ".capx";
    private const string CapellaScoreEntry = "score.xml";
    private const int SharingViolation = 32;
    private const int LockViolation = 33;
    private const int WindowsErrorMask = 0xFFFF;
    private const int BytesToLookAt = 512;
    private const int OldGuitarProNameStart = 1;
    private const string OldGuitarProName = "FICHIER GUITAR PRO";

    // How alphaTab names the counts of an old Guitar Pro file that it refuses above its safety limit.
    private static readonly string[] LimitedCounts = ["bar count", "track count", "beat count"];

    // The zip's "end of central directory" record sits at the very end of a complete file, after at most this much comment.
    private const int LongestZipEnd = 22 + 65535;
    private const int ZipFlagsOffset = 8;
    private const byte ZipEncryptedFlag = 1;

    private static readonly byte[] Utf8Mark = [0xEF, 0xBB, 0xBF];
    private static readonly byte[] Utf32BigEndianMark = [0x00, 0x00, 0xFE, 0xFF];

    /// <summary>
    /// Fails a file that holds no song. The text reader of the file library takes blanks up to the end or to a zero as a song
    /// without bars, and no kind of song begins like that.
    /// </summary>
    public static void CheckHoldsContent(ReadOnlySpan<byte> bytes)
    {
        if (bytes.IsEmpty)
        {
            throw new InvalidDataException(Empty);
        }

        if (bytes.StartsWith(Utf32BigEndianMark))
        {
            return;
        }

        var text = bytes.StartsWith(Utf8Mark) ? bytes[Utf8Mark.Length..] : bytes;
        int start = text.IndexOfAnyExcept(" \t\r\n"u8);
        if (start >= 0 && text[start] != 0)
        {
            return;
        }

        if (bytes.IndexOfAnyExcept((byte)0) < 0)
        {
            throw new InvalidDataException(OnlyZeros);
        }

        throw new InvalidDataException(start < 0 ? OnlyBlanks : NotASong(""));
    }

    public static string DamagedBecause(string why) =>
        $"The file is damaged ({why}) and cannot be read. If you can open it in Guitar Pro, save it again as .gp.";

    public static string UnpacksTooBig => DamagedBecause("it unpacks to more data than a song can hold");

    public static string OnlyInTheCloud(string fileName) =>
        $"{fileName} is only in the cloud (OneDrive) and could not be downloaded. Connect to the internet, or choose Always keep on this device in Explorer, then try again.";

    public static string TooBig(long megabytes, long limitMegabytes) =>
        $"This file is {megabytes} MB, too big to be a song (the limit is {limitMegabytes} MB). Check that it is a song file.";

    public static string InUse(string fileName) =>
        $"{fileName} is being used by another program. Close that program, then try again.";

    public static string CannotOpen(string fileName) =>
        $"ScoreShaper cannot open {fileName}. Check that the file is still there and not protected, then try again.";

    public static string NotASong(string looksLike) =>
        $"This is not a Guitar Pro, MIDI or MusicXML file{looksLike}. Check that it is a song file.";

    public static string CannotReadKind(string ending) =>
        $"ScoreShaper cannot read {ending} files. Open the file in the program it was made with and export it as MusicXML or MIDI.";

    /// <summary>
    /// For a file dropped on the Editor: "" when its first bytes are those of a song (opening it then says what is wrong, if anything), else
    /// the sentence why it is not opened.
    /// </summary>
    public static string DroppedRefusal(string path)
    {
        byte[] head = new byte[BytesToLookAt];
        try
        {
            using var stream = File.OpenRead(path);
            int count = stream.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);
            head = head[..count];
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return Describe(error, path);
        }

        if (FileSignatures.IsSongStart(head))
        {
            return "";
        }

        try
        {
            CheckHoldsContent(TryReadBytes(path) ?? head);
        }
        catch (InvalidDataException content)
        {
            return content.Message;
        }

        return Describe(new InvalidDataException(), path);
    }

    /// <param name="logFile">The problem log that was saved, or "" when it could not be saved.</param>
    public static string Unexpected(string logFile) => logFile.Length == 0
        ? "ScoreShaper ran into an unexpected problem with this song."
        : $"ScoreShaper ran into an unexpected problem with this song. Details were saved in {logFile}. If it happens again, write to me through Help > Support and say which song it was.";

    /// <summary>
    /// True when the error was thrown by ScoreShaper's own code, not by a library or Windows. A library's error says the
    /// file is bad; one of ours says ScoreShaper is (a bug that must not be blamed on the musician's file).
    /// </summary>
    public static bool IsFromScoreShaper(Exception error) =>
        error.TargetSite?.DeclaringType?.Assembly == typeof(ReadFailures).Assembly;

    public static bool IsCapellaEnding(string ending) => ending.Equals(CapellaEnding, StringComparison.OrdinalIgnoreCase);

    /// <summary>True when the file could not be read at that moment, whatever it holds: a later try can work.</summary>
    public static bool IsCannotReadNow(Exception error) => error is IOException and not EndOfStreamException or UnauthorizedAccessException;

    /// <summary>The sentence of such a song in a watch run, which tries again by itself.</summary>
    public static string ForWatch(string reason) =>
        reason.Replace(", then try again.", ". It is made by itself as soon as it can be read.", StringComparison.Ordinal);

    /// <summary>The sentence for a song file that failed with this error: ours as it is, the library's replaced by what the file shows.</summary>
    public static string Describe(Exception error, string path)
    {
        if (error is OutOfMemoryException)
        {
            return NotEnoughMemory;
        }

        string fileName = Path.GetFileName(path);
        if (IsCannotReadNow(error))
        {
            return IsFileInUse(error) ? InUse(fileName) : CannotRead(path);
        }

        byte[]? bytes = TryReadBytes(path);
        if (bytes != null && IsPasswordProtectedZip(bytes))
        {
            return PasswordProtected;
        }

        if (error is InvalidDataException && IsFromScoreShaper(error))
        {
            // Our own checks already say it in a plain sentence; the zip library's InvalidDataException does not.
            // The check of a .gpx takes a missing end for damage.
            return error.Message == Damaged && bytes != null && NestingGuard.IsCutGpx(bytes) ? CutShort : error.Message;
        }

        if (IsCapella(path, bytes))
        {
            return Capella;
        }

        return bytes == null ? Damaged : Classify(bytes, error, path);
    }

    /// <summary>
    /// <see cref="Describe"/> for those who open a song. A bug in our own code is not the fault of the file: it gets a problem log and no accusation.
    /// </summary>
    /// <param name="where">Names the song in the problem log.</param>
    /// <param name="writeLog">Saves the log and gives its path; null = <see cref="CrashLog.Write"/> (a test gives its own).</param>
    public static string DescribeAndLog(Exception error, string path, string where, Func<Exception, string, string>? writeLog = null)
    {
        bool isOurBug = error is not (InvalidDataException or OutOfMemoryException) && IsFromScoreShaper(error);
        return isOurBug ? Unexpected((writeLog ?? CrashLog.Write)(error, $"song {where}")) : Describe(error, path);
    }

    /// <summary>A .capx file, or one with another name that is built like it: a zip with score.xml at its top and no list of contents.</summary>
    private static bool IsCapella(string path, byte[]? bytes)
    {
        string ending = Path.GetExtension(path).ToLowerInvariant();
        if (IsCapellaEnding(ending))
        {
            return true;
        }

        // Compressed MusicXML and MuseScore files may hold a score.xml too.
        if (bytes == null || !FileSignatures.IsZip(bytes) || ending is ".mxl" or ".mscz")
        {
            return false;
        }

        try
        {
            using var archive = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
            return archive.GetEntry(CapellaScoreEntry) != null && archive.GetEntry(FileSignatures.ContainerEntry) == null;
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }

    private static string CannotRead(string path) =>
        SourceScanner.IsOnlyInTheCloud(path) ? OnlyInTheCloud(Path.GetFileName(path)) : CannotOpen(Path.GetFileName(path));

    private static bool IsFileInUse(Exception error) => (error.HResult & WindowsErrorMask) is SharingViolation or LockViolation;

    /// <summary>The file again, after it failed once; null when it cannot be read now or is too big to be a song.</summary>
    private static byte[]? TryReadBytes(string path)
    {
        try
        {
            return new FileInfo(path).Length > ScoreReader.LargestSongFileBytes ? null : File.ReadAllBytes(path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static string Classify(byte[] bytes, Exception error, string path)
    {
        if (bytes.Length == 0)
        {
            return Empty;
        }

        string ending = Path.GetExtension(path).ToLowerInvariant();
        if (SkippedFiles.UnreadableMusicTypes.Contains(ending))
        {
            return CannotReadKind(ending);
        }

        bool endOfData = error is EndOfStreamException || error.Message.Contains("end of data", StringComparison.OrdinalIgnoreCase);
        if (FileSignatures.IsZip(bytes))
        {
            return ClassifyZip(bytes, path);
        }

        if (FileSignatures.IsMidi(bytes) || FileSignatures.IsRiffMidi(bytes))
        {
            return MidiFileReader.EndsEarly(bytes) ? CutShort : Damaged;
        }

        string text = Encoding.UTF8.GetString(bytes, 0, Math.Min(bytes.Length, BytesToLookAt));
        if (text.Contains("<html", StringComparison.OrdinalIgnoreCase) || text.Contains("<!doctype html", StringComparison.OrdinalIgnoreCase))
        {
            return NotASong(" (it looks like a web page)");
        }

        if (IsXml(bytes))
        {
            return EndsLikeXml(bytes) ? Damaged : CutShort;
        }

        if (IsOldGuitarPro(bytes) && LimitedCounts.Any(count => error.Message.Contains(count, StringComparison.Ordinal)))
        {
            return OldFileTooLong;
        }

        if (FileSignatures.IsPackedGpx(bytes))
        {
            return NestingGuard.IsCutGpx(bytes) ? CutShort : Damaged;
        }

        if (IsOldGuitarPro(bytes))
        {
            return endOfData ? CutShort : Damaged;
        }

        return NotASong(IsPlainText(bytes) ? " (it looks like plain text)" : "");
    }

    /// <summary>A zip that lost its end was cut short; one without a score inside is some other zip.</summary>
    private static string ClassifyZip(byte[] bytes, string path)
    {
        int tailStart = Math.Max(0, bytes.Length - LongestZipEnd);
        if (bytes.AsSpan(tailStart).IndexOf("PK\u0005\u0006"u8) < 0)
        {
            return CutShort;
        }

        try
        {
            using var archive = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
            return ClassifyArchive(archive, path);
        }
        catch (InvalidDataException)
        {
            return Damaged;
        }
    }

    /// <summary>A damaged song, a zip that songs were packed into, or some other zip.</summary>
    private static string ClassifyArchive(ZipArchive archive, string path)
    {
        string ending = Path.GetExtension(path).ToLowerInvariant();
        if (ending is MusicXmlPackageEnding or CapellaEnding
            || archive.Entries.Any(entry => entry.FullName.EndsWith(".gpif", StringComparison.OrdinalIgnoreCase)))
        {
            return Damaged;
        }

        // A list of contents makes the zip one song of its own, not a pack of songs.
        bool isPackedSong = archive.GetEntry(FileSignatures.ContainerEntry) != null;
        return !isPackedSong && archive.Entries.Any(IsSongEntry) ? ZipOfSongs : NotASong("");
    }

    private static bool IsSongEntry(ZipArchiveEntry entry)
    {
        string ending = Path.GetExtension(entry.FullName).ToLowerInvariant();
        if (!InputFileTypes.All.Contains(ending))
        {
            return false;
        }

        // Many programs keep .xml files in a zip (Word does), so only a score counts.
        return ending != InputFileTypes.MusicXmlPlain || BeginsAsScore(entry);
    }

    private static bool BeginsAsScore(ZipArchiveEntry entry)
    {
        using var stream = entry.Open();
        byte[] head = new byte[BytesOfAnEntryToLookAt];
        int count = stream.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);
        return FileSignatures.IsMusicXml(head[..count]);
    }

    /// <summary>True when a zip marks one of its files as encrypted (the first flag of each entry in the central directory).</summary>
    private static bool IsPasswordProtectedZip(byte[] bytes)
    {
        if (!FileSignatures.IsZip(bytes))
        {
            return false;
        }

        ReadOnlySpan<byte> centralEntry = "PK\u0001\u0002"u8;
        int start = 0;
        while (start < bytes.Length)
        {
            int found = bytes.AsSpan(start).IndexOf(centralEntry);
            if (found < 0)
            {
                return false;
            }

            int position = start + found;
            if (position + ZipFlagsOffset < bytes.Length && (bytes[position + ZipFlagsOffset] & ZipEncryptedFlag) != 0)
            {
                return true;
            }

            start = position + centralEntry.Length;
        }

        return false;
    }

    private static bool IsXml(byte[] bytes) =>
        FileSignatures.StartsWith(bytes, "<") || FileSignatures.StartsWith(bytes, "﻿") || FileSignatures.StartsWith(bytes, "BCFS");

    /// <summary>A complete XML file ends with the closing mark of its last tag.</summary>
    private static bool EndsLikeXml(byte[] bytes)
    {
        int last = bytes.Length - 1;
        while (last >= 0 && bytes[last] is (byte)' ' or (byte)'\r' or (byte)'\n' or (byte)'\t')
        {
            last--;
        }

        return last >= 0 && bytes[last] == (byte)'>';
    }

    private static bool IsOldGuitarPro(byte[] bytes)
    {
        byte[] name = Encoding.ASCII.GetBytes(OldGuitarProName);
        return bytes.Length > OldGuitarProNameStart + name.Length
            && bytes.AsSpan(OldGuitarProNameStart, name.Length).SequenceEqual(name);
    }

    /// <summary>Text has no control characters other than tab and line breaks; music files and random data do.</summary>
    private static bool IsPlainText(byte[] bytes)
    {
        return bytes.Take(BytesToLookAt).All(value => value >= ' ' && value != 0x7F || value is (byte)'\t' or (byte)'\r' or (byte)'\n');
    }
}
