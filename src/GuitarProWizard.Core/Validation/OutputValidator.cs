using System.Globalization;
using System.Text;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Help;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Music;
using Melanchall.DryWetMidi.Core;

namespace GuitarProWizard.Core.Validation;

/// <summary>What a part's output must contain.</summary>
public sealed record ExpectedContent(int Bars, int Tracks, int Notes)
{
    /// <summary>The sum of the sounding pitches (see <see cref="OutputValidator.PitchSumOf"/>); null = not compared.</summary>
    public long? PitchSum { get; init; }
}

/// <summary>Checks outputs before they count as done (spec section 10, "Validate outputs"). "" = fine.</summary>
public static class OutputValidator
{
    private const int MidiHeaderLength = 14;

    public static string CheckBuiltScore(Score score, ExpectedContent expected)
    {
        string counts = CompareCounts(score, expected, "built part");
        if (counts.Length > 0)
        {
            return counts;
        }

        // A built part keeps only the jumps whose places it holds (see JumpFixer), as they were: a batch run never refuses a song for its jumps.
        return CheckRepeatSigns(score);
    }

    private const int MostBarsNamed = 5;

    /// <summary>
    /// One sentence for the bars that hold more notes than their time signature allows, with their tracks; none when every note ends inside its bar.
    /// Rests that are one too many are not named: nothing sounds there.
    /// </summary>
    public static List<string> LongBarWarnings(Score score)
    {
        var bars = new SortedSet<int>();
        var trackNumbers = new SortedSet<int>();
        foreach (var problem in BarRules.FindLengthProblems(score).Where(problem => problem.IsTooLong))
        {
            var voice = score.Tracks[problem.TrackIndex].Staves[problem.StaffIndex].Bars[problem.BarIndex].Voices[problem.VoiceIndex];
            if (EndOfLastNote(voice) - problem.ExpectedTicks > 1)
            {
                bars.Add(problem.BarIndex + 1);
                trackNumbers.Add(problem.TrackIndex);
            }
        }

        if (bars.Count == 0)
        {
            return [];
        }

        var numbers = bars.Select(bar => bar.ToString(CultureInfo.InvariantCulture)).ToList();
        string named = numbers.Count > MostBarsNamed
            ? $"{string.Join(", ", numbers.Take(MostBarsNamed))} and {(numbers.Count - MostBarsNamed).ToString(CultureInfo.InvariantCulture)} more"
            : Counts.Listed(numbers);
        string tracks = string.Join(", ", trackNumbers.Select(number => TrackName(score.Tracks[number])));
        string sentence = bars.Count == 1
            ? $"Bar {named} holds more notes than its time signature allows ({tracks}), so its end sounds together with the next bar."
            : $"Bars {named} hold more notes than their time signatures allow ({tracks}), so their ends sound together with the bars that follow.";
        return [$"{sentence} Open the song in the Editor to repair it."];
    }

    private static double EndOfLastNote(Voice voice)
    {
        var beats = voice.Beats.ToList();
        int lastWithNotes = beats.FindLastIndex(beat => beat.Notes.Count > 0);
        return beats.Take(lastWithNotes + 1).Sum(BarRules.WrittenLength);
    }

    private static string TrackName(Track track) => string.IsNullOrWhiteSpace(track.Name) ? $"Track {track.Index + 1}" : track.Name;

    /// <summary>
    /// Notes no instrument can play: a fret above the highest fret, or a pitch outside 0-127. The song is still read;
    /// the warnings say which tracks to look at.
    /// </summary>
    public static List<string> NoteRangeWarnings(Score score)
    {
        var warnings = new List<string>();
        foreach (var track in score.Tracks)
        {
            string name = TrackName(track);
            var notes = ScoreFacts.AllBeats(track).SelectMany(beat => beat.Notes).Where(note => !note.IsPercussion).ToList();
            // A piano or a singer can have strings in the file, but nobody plays their frets.
            bool playsOnStrings = InstrumentFamilies.PlaysOnStrings(track);
            var highFrets = notes.Where(note => playsOnStrings && note.IsStringed && note.Fret > MusicLimits.HighestFret).ToList();
            if (highFrets.Count > 0)
            {
                warnings.Add($"{name}: {NoteCount(highFrets.Count)} above fret {MusicLimits.HighestFret} " +
                    $"(the highest is fret {highFrets.Max(note => note.Fret)}). Check that your instrument has these frets.");
            }

            int outOfRange = notes.Count(note => note.RealValue < MusicLimits.LowestMidiNumber || note.RealValue > MusicLimits.HighestMidiNumber);
            if (outOfRange > 0)
            {
                warnings.Add($"{name}: {NoteCount(outOfRange)} outside the pitch range {MusicLimits.LowestMidiNumber}-{MusicLimits.HighestMidiNumber}.");
            }
        }

        return warnings;
    }

    private static string NoteCount(int count) => Counts.Of(count, "note", "is", "are");

    public static string CheckGuitarPro(byte[] bytes, ExpectedContent expected) => CheckGuitarPro(bytes, expected, out _);

    /// <param name="reopened">The file as read back (null when it could not be read), so it need not be read again.</param>
    public static string CheckGuitarPro(byte[] bytes, ExpectedContent expected, out Score? reopened)
    {
        reopened = null;
        try
        {
            reopened = ScoreReader.Load(bytes);
            // alphaTab's reader forgives what other programs refuse, so the XML is read once more by the rules.
            CheckScoreXml(bytes);
        }
        catch (Exception error)
        {
            return ErrorText.Describe(error, "The Guitar Pro output could not be reopened", ErrorText.TryAgainOrSupport);
        }

        return CompareCounts(reopened, expected, "reopened Guitar Pro file");
    }

    private static void CheckScoreXml(byte[] bytes)
    {
        using var zip = new System.IO.Compression.ZipArchive(new MemoryStream(bytes), System.IO.Compression.ZipArchiveMode.Read);
        if (zip.GetEntry(Export.GpifText.EntryName) is not { } entry)
        {
            return;
        }

        using var content = entry.Open();
        using var reader = System.Xml.XmlReader.Create(content);
        while (reader.Read())
        {
        }
    }

    /// <summary>A MusicXML output must be well-formed XML (the DOCTYPE is not fetched) with one part for each track.</summary>
    public static string CheckMusicXml(byte[] bytes, int expectedTracks)
    {
        try
        {
            using var stream = new MemoryStream(bytes);
            using var reader = System.Xml.XmlReader.Create(stream, new System.Xml.XmlReaderSettings { DtdProcessing = System.Xml.DtdProcessing.Ignore, XmlResolver = null });
            var root = System.Xml.Linq.XDocument.Load(reader).Root;
            int parts = root?.Elements("part").Count() ?? 0;
            return root?.Name.LocalName == "score-partwise" && parts == expectedTracks ? "" : "The MusicXML output does not hold the song's tracks.";
        }
        catch (System.Xml.XmlException error)
        {
            return ErrorText.Describe(error, "The MusicXML output could not be reopened", ErrorText.TryAgainOrSupport);
        }
    }

    /// <summary>A text tab output must not be empty.</summary>
    public static string CheckTextTab(byte[] bytes) => bytes.Length == 0 ? "The text tab output is empty." : "";

    public static string CheckMidi(byte[] bytes)
    {
        if (bytes.Length <= MidiHeaderLength)
        {
            return "The MIDI output is empty.";
        }

        if (!FileSignatures.IsMidi(bytes))
        {
            return "The MIDI output does not start with a MIDI header.";
        }

        MidiFile reopened;
        try
        {
            // Strict reading, like other music programs: a file that breaks MIDI rules is not counted as done.
            using var stream = new MemoryStream(bytes);
            reopened = MidiFile.Read(stream);
        }
        catch (Exception error)
        {
            return ErrorText.Describe(error, "The MIDI output could not be reopened", ErrorText.TryAgainOrSupport);
        }

        return reopened.GetTrackChunks().Any() ? "" : "The MIDI output has no tracks.";
    }

    private static readonly byte[] PdfStart = "%PDF-"u8.ToArray();
    private static readonly byte[] PdfEnd = "%%EOF"u8.ToArray();
    private static readonly System.Text.RegularExpressions.Regex PdfPageObject = new(@"/Type\s*/Page(?![s\w])", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>A whole PDF (start and end marks) with exactly the planned number of pages.</summary>
    public static string CheckPdf(byte[] bytes, int expectedPages)
    {
        if (bytes.Length < PdfStart.Length + PdfEnd.Length || !bytes.AsSpan().StartsWith(PdfStart))
        {
            return "The PDF sheet does not start like a PDF file.";
        }

        int tailLength = Math.Min(bytes.Length, 1024);
        if (bytes.AsSpan(bytes.Length - tailLength).IndexOf(PdfEnd) < 0)
        {
            return "The PDF sheet is not complete (its end mark is missing).";
        }

        // The page dictionaries are plain text in the file; their number must be the number of pages planned.
        string text = System.Text.Encoding.Latin1.GetString(bytes);
        int pages = PdfPageObject.Count(text);
        return pages == expectedPages ? "" : $"The PDF sheet has {pages} pages instead of {expectedPages}.";
    }

    /// <summary>The repeats (<see cref="CheckRepeatSigns"/>), then the jumps (<see cref="JumpCheck"/>): "" when both are fine.</summary>
    public static string CheckRepeats(Score score)
    {
        string signs = CheckRepeatSigns(score);
        return signs.Length > 0 ? signs : JumpCheck.Problem(score);
    }

    /// <summary>
    /// Every repeat start has its end. A repeat end without a start sign is always readable (it repeats from the song
    /// start or from after the previous repeat, see RepeatBlockFinder); RepeatFixer already removed ends whose start
    /// lies outside the part.
    /// </summary>
    public static string CheckRepeatSigns(Score score)
    {
        bool open = false;
        foreach (var masterBar in score.MasterBars)
        {
            if (masterBar.IsRepeatStart)
            {
                open = true;
            }

            if (masterBar.IsRepeatEnd)
            {
                open = false;
            }
        }

        return open ? "A repeat start has no end." : "";
    }

    /// <summary>What the notes of all tracks but drums sound like, added up: a shift that a file loses changes it.</summary>
    public static long PitchSumOf(Score score) => score.Tracks
        .SelectMany(track => track.Staves).Where(staff => !staff.IsPercussion)
        .SelectMany(staff => staff.Bars).SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes)
        .Sum(note => (long)note.RealValueWithoutHarmonic);

    private static string CompareCounts(Score score, ExpectedContent expected, string what)
    {
        if (score.MasterBars.Count != expected.Bars)
        {
            return $"The {what} has {score.MasterBars.Count} bars instead of {expected.Bars}.";
        }

        if (score.Tracks.Count != expected.Tracks)
        {
            return $"The {what} has {score.Tracks.Count} tracks instead of {expected.Tracks}.";
        }

        int notes = ScoreFacts.CountNotes(score);
        if (notes != expected.Notes)
        {
            return $"The {what} has {notes} notes instead of {expected.Notes}.";
        }

        bool pitchesChanged = expected.PitchSum is long pitchSum && PitchSumOf(score) != pitchSum;
        return pitchesChanged ? $"The {what} has other pitches than the song." : "";
    }
}
