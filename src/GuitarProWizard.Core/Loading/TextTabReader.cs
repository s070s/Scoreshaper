using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// The song made from a text tab, or the plain sentence of why there is none; <see cref="IgnoredLines"/> counts the lines of the text that were not part of a tab,
/// <see cref="RowsWithoutNumbers"/> the rows without bar numbers above them and <see cref="TracksOfThoseRows"/> the tracks those rows went into.
/// <see cref="UnusedSettingLine"/> is an ignored line that names a tuning or capo the song does not have, "" when there is none.
/// <see cref="ReaderNotice"/> says what else the reader did: a first bar read as a pickup, a short tab left out; "" for neither.
/// </summary>
public sealed record TextTabResult(
    Score? Score, string Message, int IgnoredLines, int RowsWithoutNumbers = 0, int TracksOfThoseRows = 0, string UnusedSettingLine = "", string ReaderNotice = "");

/// <summary>
/// Reads a text tab (a .txt file) as a song, strictly. A tab is three to ten lines in a row (as many as a track can have strings; three, nine or ten only when every line has a string letter) that each start with an optional string letter and a bar line | and hold only dashes,
/// spaces, bar lines, fret numbers, x (a dead note), (5) (a ghost note) and the marks h p b r ~ / and \ (see <see cref="TextTabWriter"/>); the bar lines stand in the same
/// columns on every line. Notes that stand under each other are one chord. A b may name the fret the bend goes to (7b9, 7b9r7). The text has no rhythm: three columns are an eighth, so a note lasts until the next note, rounded to the nearest
/// eighth (a gap of five eighths is a half note and an eighth rest; a bar with more notes than eighths is read in sixteenths), and the song has the bar length most bars have (the shorter one when two are equally common: a crowded bar is wider than its length).
/// A row (one tab) with bar numbers above it goes on in the track whose numbers it carries on; a row without them goes on in a track with the same string letters.
/// Instrument names above the rows keep the tracks apart (<see cref="TextTabRowName"/>). The string letters give the tuning (those of a mandolin, ukulele or banjo also the
/// instrument), else it is the standard tuning of the number of lines. A line that is meant as a string but has a fault is refused with its number (<see cref="TextTabFaultyLines"/>); every other line of the text is ignored and
/// counted. A fret above the highest fret cannot be played: the song is not opened.
/// </summary>
public static class TextTabReader
{
    public const string NoTab = "There is no tab in this file.";

    private const string PickupSentence = "The first bar is shorter than the others and was read as a pickup.";

    private const int FewestLines = Tunings.MinimumStrings;
    private const int MostLines = Tunings.MostStrings;
    // More lines than this are a tab only with string letters: without them they are too easily two rows.
    private const int MostLinesWithoutLetters = 8;
    private const int MostFretDigits = 2;
    private const int NoNumber = -1;
    private const int NoNote = -1;
    private const int AcousticGuitar = 25;
    private const int BassGuitar = 33;
    private const int FewestBassLines = 4;
    private const int MostBassLines = 5;
    private const int Tempo = 120;
    private const int SixteenthsPerEighth = 2;
    // Taken when no bar says how long it is: 4/4.
    private const int PlainBarEighths = 8;
    private const int MostBeatsInABar = 32;
    private const int PlainBendHalfTones = 2;
    private const int MostBendHalfTones = 6;
    private const int BendStepsPerHalfTone = 2;
    private const int HalfOctave = MusicLimits.SemitonesPerOctave / 2;
    private const int FourthUp = 5;
    private const int FifthUp = 7;
    private const int MajorThird = 4;
    private const int SixStrings = 6;

    // Tunings stop here (C0): letters that are no real tuning must not push a string below what a song can hold.
    private const int LowestStringPitch = 12;

    // The standard tuning of each number of lines, the highest string first: guitar, with a low B (7) and a low F# (8) and so on down; bass, with a low B (5).
    private static readonly int[][] StandardTunings =
    [
        [64, 59, 55],
        [43, 38, 33, 28],
        [43, 38, 33, 28, 23],
        [64, 59, 55, 50, 45, 40],
        [64, 59, 55, 50, 45, 40, 35],
        [64, 59, 55, 50, 45, 40, 35, 30],
        [64, 59, 55, 50, 45, 40, 35, 30, 25],
        [64, 59, 55, 50, 45, 40, 35, 30, 25, 20],
    ];

    private static readonly int[] SixStringGuitar = StandardTunings[SixStrings - FewestLines];
    // Tunings lists the lowest string first, a tab the highest.
    private static readonly int[] SixStringBass = [.. Tunings.StandardBass(SixStrings).Reverse()];

    // The longest note first: a length in sixteenths, its alphaTex duration and whether it is dotted.
    private static readonly (int Sixteenths, int Duration, bool Dotted)[] Lengths =
        [(16, 1, false), (12, 2, true), (8, 2, false), (6, 4, true), (4, 4, false), (3, 8, true), (2, 8, false), (1, 16, false)];

    // Matched on the trimmed line: two groups of spaces side by side would try every way of sharing a long run of them.
    private static readonly Regex TabLine = new(@"^(?<label>[A-Ha-h][#b]?)?\s*(?<body>\|[-0-9xhpbr/\\~()| ]*)$", RegexOptions.CultureInvariant);
    private static readonly Regex NumberLine = new(@"^\s*[0-9]+(\s+[0-9]+)*\s*$", RegexOptions.CultureInvariant);
    // "x4" says to play something four times; a dead note has no digit behind it.
    private static readonly Regex RepeatSign = new(@"x\d+", RegexOptions.CultureInvariant);

    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    // LastColumn: where the note's own text ends (slide-in sign, brackets, fret digits; not the marks behind them).
    private sealed record TabNote(
        int Line, int Column, int LastColumn, int Fret, bool IsDead, bool IsGhost, bool IsHammer, char Bend, int BendHalfTones, bool IsVibrato, char SlideIn, char SlideOut,
        bool SlidesToNote = false);

    // Column: where the chord starts in its bar; Width: the characters of the bar.
    private sealed record Onset(int Eighth, int Column, List<TabNote> Notes);

    private sealed record TabBar(int Eighths, int Width, List<Onset> Onsets)
    {
        /// <summary>False for a crowded bar, whose last note starts behind the bar's own length.</summary>
        public bool HoldsItsNotes => Onsets.Count == 0 || Onsets[^1].Eighth < Eighths;
    }

    private sealed record TabBlock(string?[] Labels, List<TabBar> Bars, int? FirstNumber, TextTabRowName? Name);

    private sealed class TabTrack(TabBlock first, TextTabRowName? name)
    {
        public string?[] Labels { get; } = first.Labels;

        public TextTabRowName? Name { get; } = name;

        public List<TabBar> Bars { get; } = [];

        public int? NextNumber { get; set; }
    }

    /// <summary>The endings of text tabs: old tab archives also use .tab, .btab and .crd. Writing stays .txt.</summary>
    public static IReadOnlyList<string> Endings { get; } = [TextTabWriter.Extension, ".tab", ".btab", ".crd"];

    public static bool HasTextEnding(string path) => Endings.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    /// <summary>Reads the file's bytes as a text tab; <paramref name="title"/> is the song's title.</summary>
    public static TextTabResult Read(byte[] bytes, string title)
    {
        // UTF-8 unless a mark at the start names another encoding: Notepad's "Unicode" is UTF-16.
        using var reader = new StreamReader(new MemoryStream(bytes), Utf8, detectEncodingFromByteOrderMarks: true);
        string text = PlainSigns(reader.ReadToEnd());
        string[] lines = text.Split(["\r\n", "\n", "\r"], StringSplitOptions.None);
        try
        {
            var blocks = FindBlocks(lines, out var otherLines, out string noTabSentence, out string leftOutSentence);
            if (blocks.Count == 0)
            {
                return new TextTabResult(null, noTabSentence, otherLines.Count);
            }

            var tracks = JoinRows(blocks, out int rowsWithoutNumbers, out int tracksOfThoseRows);
            int barEighths = BarEighthsOf(tracks);
            int? pickupEighths = PickupEighthsOf(tracks, barEighths);
            string alphaTex = AlphaTexOf(tracks, title, barEighths, pickupEighths);
            var score = ReadSongText(alphaTex);
            string readerNotice = string.Join(" ", new[] { pickupEighths is null ? "" : PickupSentence, leftOutSentence }.Where(sentence => sentence.Length > 0));
            return new TextTabResult(score, "", otherLines.Count, rowsWithoutNumbers, tracksOfThoseRows, UnusedSettingLineOf(score, otherLines), readerNotice);
        }
        catch (InvalidDataException problem)
        {
            return new TextTabResult(null, problem.Message, 0);
        }
    }

    /// <summary>Reads the song text made from a text tab (also the opening for tests).</summary>
    internal static Score ReadSongText(string alphaTex) => ScoreReader.ImportOwnAlphaTex(alphaTex);

    /// <summary>Look-alikes of the signs of a tab, as word processors make them, as the plain ones; one for one, so no column moves.</summary>
    private static string PlainSigns(string text) => new([.. text.Select(PlainSign)]);

    private static char PlainSign(char sign) => sign switch
    {
        // U+FFFD is what a long dash or a no-break space of an old Windows file becomes; both mean the same inside a tab line.
        >= '\u2010' and <= '\u2015' or '\u2212' or '\u2500' or '\uFFFD' => '-',
        '\u2502' or '\u00A6' => '|',
        '\u00A0' or '\u2007' or '\u202F' => ' ',
        _ => sign,
    };

    // ----- Finding the tabs -----

    private static string UnusedSettingLineOf(Score score, List<string> otherLines)
    {
        // The score lists the highest string first.
        int[] strings = [.. score.Tracks[0].Staves[0].Tuning.Select(pitch => (int)pitch)];
        bool hasOwnTuning = !StandardTunings.Any(standard => standard.SequenceEqual(strings));
        return TextTabSettingLine.Find(otherLines, strings, hasOwnTuning);
    }

    /// <summary>
    /// The tabs of the text; <paramref name="noTabSentence"/> says why there is none when the list is empty, <paramref name="leftOutSentence"/>
    /// names the short tabs that were not read.
    /// </summary>
    private static List<TabBlock> FindBlocks(string[] allLines, out List<string> otherLines, out string noTabSentence, out string leftOutSentence)
    {
        // Where each line that is read stands in the file: the empty lines of a tab that is spaced out are not read.
        int[] places = TextTabSpacing.LinesToRead(allLines);
        string[] lines = [.. places.Select(place => allLines[place])];
        int[] numbers = [.. places.Select(place => place + 1)];
        TextTabFaultyLines.Check(lines, numbers);
        var groups = LineGroupsOf(lines, isSpacedOut: places.Length < allLines.Length);
        var fullRows = groups.Where(group => group.Labels.Length > FewestLines && HaveLetters(group.Labels)).ToList();
        var blocks = new List<TabBlock>();
        var understood = new HashSet<int>();
        var leftOut = new List<(int Number, int Lines)>();
        noTabSentence = NoTab;
        foreach (var (first, labels) in groups)
        {
            int count = labels.Length;
            if (count > MostLines)
            {
                throw new InvalidDataException($"The tab in line {numbers[first]} has {count} lines without an empty line; ScoreShaper reads {FewestLines} to {MostLines} lines in a row and needs an empty line between two rows.");
            }

            var row = count <= FewestLines && HaveLetters(labels) ? RowAround(first, labels, fullRows) : null;
            // Three lines without letters are ruled lines of a text.
            bool isNoTab = count < FewestLines || (count == FewestLines && !HaveLetters(labels));
            if (row is null && isNoTab)
            {
                if (noTabSentence == NoTab && IsTooShortTab(lines, first, labels))
                {
                    noTabSentence = $"The tab in line {numbers[first]} has {count} lines; ScoreShaper reads {FewestLines} to {MostLines}.";
                }

                if (HasAFret(lines, first, count))
                {
                    leftOut.Add((numbers[first], count));
                }

                continue;
            }

            if (row is null)
            {
                RefuseTwoRows(numbers[first], labels);
            }

            var block = ParseBlock(lines, numbers, first, count, row);
            blocks.Add(block);
            // The line of bar numbers above a tab is read too.
            int firstRead = block.FirstNumber is null ? first : first - 1;
            understood.UnionWith(places[firstRead..(first + count)]);
        }

        leftOutSentence = LeftOutSentenceOf(leftOut);
        otherLines = [.. allLines.Where((line, index) => line.Trim().Length > 0 && !understood.Contains(index))];
        return blocks;
    }

    /// <summary>The tab lines that stand together: the first line of each group and the string letter of each of its lines.</summary>
    private static List<(int First, string?[] Labels)> LineGroupsOf(string[] lines, bool isSpacedOut)
    {
        var groups = new List<(int, string?[])>();
        int next = 0;
        while (next < lines.Length)
        {
            int first = next;
            while (next < lines.Length && IsTabLine(lines[next]))
            {
                next++;
            }

            if (next == first)
            {
                next++;
                continue;
            }

            string?[] labels = [.. lines[first..next].Select(LabelOf)];
            if (isSpacedOut)
            {
                groups.AddRange(RowsOf(first, labels));
            }
            else
            {
                groups.Add((first, labels));
            }
        }

        return groups;
    }

    /// <summary>Rows that stand together once the empty lines are gone: a row begins where the first two letters of the first row come again.</summary>
    private static List<(int First, string?[] Labels)> RowsOf(int first, string?[] labels)
    {
        var starts = new List<int> { 0 };
        for (int line = 2; line + 1 < labels.Length; line++)
        {
            if (labels[0] is not null && labels[line] == labels[0] && labels[line + 1] == labels[1])
            {
                starts.Add(line);
            }
        }

        var ends = starts.Skip(1).Append(labels.Length);
        return [.. starts.Zip(ends, (start, end) => (first + start, labels[start..end]))];
    }

    /// <summary>The longer row whose strings these lines are some of, and the line of that row they start at.</summary>
    private sealed record PartOfRow(string?[] Labels, int Offset);

    /// <summary>
    /// A row in which the letters stand next to each other and in the same order at exactly one place: the nearest one above, else the first one
    /// below; null when there is none.
    /// </summary>
    private static PartOfRow? RowAround(int first, string?[] labels, List<(int First, string?[] Labels)> fullRows)
    {
        var letters = NoteClassesOf(labels).ToList();
        var above = fullRows.Where(row => row.First < first).Reverse();
        var below = fullRows.Where(row => row.First > first);
        foreach (var (_, rowLabels) in above.Concat(below))
        {
            if (rowLabels.Length <= labels.Length)
            {
                continue;
            }

            var rowLetters = NoteClassesOf(rowLabels).ToList();
            var offsets = Enumerable.Range(0, rowLetters.Count - letters.Count + 1)
                .Where(offset => rowLetters.Skip(offset).Take(letters.Count).SequenceEqual(letters)).ToList();
            if (offsets.Count == 1)
            {
                return new PartOfRow(rowLabels, offsets[0]);
            }
        }

        return null;
    }

    private static bool HasAFret(string[] lines, int first, int count) =>
        lines.Skip(first).Take(count).Any(line => TabLine.Match(line.Trim()).Groups["body"].Value.Any(char.IsAsciiDigit));

    private static string LeftOutSentenceOf(List<(int Number, int Lines)> leftOut)
    {
        if (leftOut.Count == 0)
        {
            return "";
        }

        var (number, count) = leftOut[0];
        string more = leftOut.Count == 1 ? "" : $", and {leftOut.Count - 1} more";
        return $"Line {number}: a tab of {Counts.Of(count, "line")} was left out{more}.";
    }

    private static string? LabelOf(string line)
    {
        var label = TabLine.Match(line.Trim()).Groups["label"];
        return label.Success ? label.Value : null;
    }

    private static bool HaveLetters(string?[] labels) => labels.All(label => label is not null);

    /// <summary>Two lines with letters that are built alike are meant as a tab, though no track has so few strings.</summary>
    private static bool IsTooShortTab(string[] lines, int first, string?[] labels) =>
        labels.Length == 2 && HaveLetters(labels) && ShapeOfLine(lines[first]) == ShapeOfLine(lines[first + 1]);

    private static void RefuseTwoRows(int fileLine, string?[] labels)
    {
        if (labels.Length > MostLinesWithoutLetters && !HaveLetters(labels))
        {
            throw Problem(fileLine, $"{labels.Length} tab lines without string letters stand together, so put an empty line between two rows");
        }

        // Two rows of four or five strings: no usual tuning of 8 or 10 strings repeats itself half way down.
        if (HaveLetters(labels) && labels.Length is 8 or 10)
        {
            var letters = NoteClassesOf(labels).ToList();
            if (letters.Take(letters.Count / 2).SequenceEqual(letters.Skip(letters.Count / 2)))
            {
                throw Problem(fileLine, "these are two rows, so put an empty line between two rows");
            }
        }
    }

    internal static bool IsTabLine(string line)
    {
        var match = TabLine.Match(line.Trim());
        return match.Success && match.Groups["body"].Value.Contains('-');
    }

    /// <summary>How long a line is from its first bar line on and where its bar lines stand: the same for all lines of a tab.</summary>
    internal static string ShapeOf(string body) => $"{body.Length}:{string.Join(',', BarLineColumns(body))}";

    /// <summary>The shape of a tab line; null for any other line.</summary>
    internal static string? ShapeOfLine(string line) => IsTabLine(line) ? ShapeOf(TabLine.Match(line.Trim()).Groups["body"].Value) : null;

    /// <summary>The block of lines as bars; a line that is not as long as the others, or has its bar lines elsewhere, is refused.</summary>
    private static TabBlock ParseBlock(string[] lines, int[] numbers, int first, int count, PartOfRow? row)
    {
        var labels = new string?[count];
        var bodies = new string[count];
        for (int line = 0; line < count; line++)
        {
            var match = TabLine.Match(lines[first + line].Trim());
            labels[line] = match.Groups["label"].Success ? match.Groups["label"].Value : null;
            bodies[line] = match.Groups["body"].Value;
        }

        int[] fileLines = numbers[first..(first + count)];
        RefuseRepeatSigns(bodies, fileLines);
        RefuseUnevenLines(bodies, fileLines);
        if (row is not null)
        {
            (labels, bodies, fileLines) = FilledUp(row, bodies, fileLines);
        }

        var barLines = BarLineColumns(bodies[0]);
        var bars = new List<TabBar>();
        var edges = barLines.Append(bodies[0].Length).Distinct().ToList();
        for (int edge = 0; edge + 1 < edges.Count; edge++)
        {
            int start = edges[edge] + 1;
            int length = edges[edge + 1] - start;
            if (length > 0)
            {
                bars.Add(ParseBar(bodies.Select(body => body.Substring(start, length)).ToList(), fileLines));
            }
        }

        int? firstNumber = first > 0 ? FirstNumberOf(lines[first - 1], bars.Count) : null;
        int nameLine = first - (firstNumber is null ? 1 : 2);
        var name = nameLine >= 0 && !IsTabLine(lines[nameLine]) ? TextTabRowName.Read(lines[nameLine]) : null;
        return new TabBlock(labels, bars, firstNumber, name);
    }

    /// <summary>The lines as the whole row they are a part of: the other strings are empty.</summary>
    private static (string?[] Labels, string[] Bodies, int[] FileLines) FilledUp(PartOfRow row, string[] bodies, int[] fileLines)
    {
        string silent = new([.. bodies[0].Select(sign => sign == '|' ? '|' : '-')]);
        string[] allBodies = [.. Enumerable.Repeat(silent, row.Labels.Length)];
        int[] allFileLines = [.. Enumerable.Repeat(fileLines[0], row.Labels.Length)];
        bodies.CopyTo(allBodies, row.Offset);
        fileLines.CopyTo(allFileLines, row.Offset);
        return (row.Labels, allBodies, allFileLines);
    }

    private static void RefuseRepeatSigns(string[] bodies, int[] fileLines)
    {
        for (int line = 0; line < bodies.Length; line++)
        {
            var sign = RepeatSign.Match(bodies[line]);
            if (sign.Success)
            {
                throw Problem(fileLines[line], $"the sign \"{sign.Value}\" is not known");
            }
        }
    }

    /// <summary>Names the line that differs from most of the others.</summary>
    private static void RefuseUnevenLines(string[] bodies, int[] fileLines)
    {
        var shapes = bodies.Select(ShapeOf).ToList();
        string usual = shapes.GroupBy(shape => shape).OrderByDescending(group => group.Count()).First().Key;
        int odd = shapes.FindIndex(shape => shape != usual);
        if (odd >= 0)
        {
            throw Problem(fileLines[odd], "it is not as long as the lines beside it, or its bar lines | stand in other places");
        }
    }

    /// <summary>
    /// The number of the row's first bar, or null when the line is not the row's bar numbers: they rise by one and are not more than the bars, unlike
    /// beat counts such as 1 2 3 4 above one bar.
    /// </summary>
    private static int? FirstNumberOf(string line, int barCount)
    {
        if (!NumberLine.IsMatch(line))
        {
            return null;
        }

        var numbers = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Select(word => int.TryParse(word, NumberStyles.None, CultureInfo.InvariantCulture, out int number) ? number : NoNumber)
            .ToList();
        bool rises = numbers[0] != NoNumber && numbers.Zip(numbers.Skip(1)).All(pair => pair.Second == pair.First + 1);
        return rises && numbers.Count <= barCount ? numbers[0] : null;
    }

    private static List<int> BarLineColumns(string body) => [.. Enumerable.Range(0, body.Length).Where(column => body[column] == '|')];

    private static TabBar ParseBar(List<string> segments, int[] fileLines)
    {
        var notes = new List<TabNote>();
        for (int line = 0; line < segments.Count; line++)
        {
            notes.AddRange(NotesOf(segments[line], line, fileLines[line]));
        }

        int length = segments[0].Length;
        int eighths = Math.Max(1, (int)Math.Round((length - 1) / (double)TextTabWriter.ColumnsPerEighth));
        var onsets = new List<Onset>();
        int previous = -1;
        foreach (var chord in ChordsOf(notes))
        {
            // Two columns that round to the same eighth are two notes: the later one is moved to the next eighth.
            int eighth = Math.Max(previous + 1, (int)Math.Round((chord[0].Column - 1) / (double)TextTabWriter.ColumnsPerEighth));
            onsets.Add(new Onset(eighth, chord[0].Column, chord));
            previous = eighth;
        }

        return new TabBar(eighths, length, onsets);
    }

    /// <summary>The notes from left to right as chords. Numbers are often lined up on the right, so that a 9 stands under the 0 of a 10.</summary>
    private static List<List<TabNote>> ChordsOf(List<TabNote> notes)
    {
        var chords = new List<List<TabNote>>();
        foreach (var note in notes.OrderBy(note => note.Column))
        {
            var chord = chords.LastOrDefault();
            if (chord is not null && StandsUnder(note, chord))
            {
                chord.Add(note);
            }
            else
            {
                chords.Add([note]);
            }
        }

        return chords;
    }

    private static bool StandsUnder(TabNote note, List<TabNote> chord) =>
        chord.All(other => other.Line != note.Line) && chord.Any(other => note.Column <= other.LastColumn && other.Column <= note.LastColumn);

    // ----- Reading the notes of one line of one bar -----

    private static List<TabNote> NotesOf(string segment, int line, int fileLine)
    {
        var notes = new List<TabNote>();
        int at = 0;
        while (at < segment.Length)
        {
            if (segment[at] is '-' or ' ')
            {
                at++;
                continue;
            }

            notes.Add(NoteAt(segment, ref at, line, fileLine));
        }

        return notes;
    }

    private static TabNote NoteAt(string segment, ref int at, int line, int fileLine)
    {
        int column = at;
        char slideIn = '\0';
        if (segment[at] is '/' or '\\')
        {
            slideIn = segment[at++];
        }

        bool isGhost = at < segment.Length && segment[at] == '(';
        if (isGhost)
        {
            at++;
        }

        bool isDead = at < segment.Length && segment[at] == 'x';
        int fret = 0;
        if (isDead)
        {
            at++;
        }
        else
        {
            fret = ReadFret(segment, ref at, fileLine);
        }

        if (isGhost)
        {
            if (at >= segment.Length || segment[at] != ')')
            {
                throw Problem(fileLine, "a ghost note (5) is not closed with a )");
            }

            at++;
        }

        int lastColumn = at - 1;
        int bendHalfTones = PlainBendHalfTones;
        bool isHammer = false;
        bool isVibrato = false;
        char bend = '\0';
        char slideOut = '\0';
        while (at < segment.Length && "hpbr~/\\".Contains(segment[at]))
        {
            char mark = segment[at++];
            bool isRepeated;
            switch (mark)
            {
                case 'h' or 'p':
                    isRepeated = isHammer;
                    isHammer = true;
                    break;
                case 'b' or 'r':
                    isRepeated = bend != '\0';
                    bend = mark;
                    break;
                case '~':
                    // A row of waves is drawn as long as the note is held: any number of them is one vibrato.
                    isRepeated = false;
                    isVibrato = true;
                    break;
                default:
                    isRepeated = slideOut != '\0';
                    slideOut = mark;
                    break;
            }

            if (isRepeated)
            {
                throw Problem(fileLine, $"a note has two marks of one kind (the {mark})");
            }

            if (mark == 'b' && !isDead && HasBendTarget(segment, at))
            {
                bendHalfTones = ReadBendTarget(segment, ref at, fret, fileLine);
                bend = ReadRelease(segment, ref at, fileLine) ? 'r' : bend;
            }
        }

        return new TabNote(line, column, lastColumn, fret, isDead, isGhost, isHammer, bend, bendHalfTones, isVibrato, slideIn, slideOut);
    }

    /// <summary>True when a fret number, or one in round brackets, follows: in "7b9" it is the fret the bend goes to, not a note.</summary>
    private static bool HasBendTarget(string segment, int at)
    {
        int digit = at < segment.Length && segment[at] == '(' ? at + 1 : at;
        return digit < segment.Length && char.IsAsciiDigit(segment[digit]);
    }

    /// <summary>The half tones the bend goes up, from the fret it goes to.</summary>
    private static int ReadBendTarget(string segment, ref int at, int fret, int fileLine)
    {
        bool isInBrackets = segment[at] == '(';
        if (isInBrackets)
        {
            at++;
        }

        int target = ReadFret(segment, ref at, fileLine);
        if (isInBrackets)
        {
            if (at >= segment.Length || segment[at] != ')')
            {
                throw Problem(fileLine, "the fret a bend goes to is not closed with a )");
            }

            at++;
        }

        int halfTones = target - fret;
        if (halfTones < 1 || halfTones > MostBendHalfTones)
        {
            throw Problem(fileLine, $"a bend from fret {fret} cannot go to fret {target} (it goes 1 to {MostBendHalfTones} frets up)");
        }

        return halfTones;
    }

    /// <summary>True when an r behind the bend's fret lets it down again; a fret behind the r only says where it comes back to.</summary>
    private static bool ReadRelease(string segment, ref int at, int fileLine)
    {
        if (at >= segment.Length || segment[at] != 'r')
        {
            return false;
        }

        at++;
        if (at < segment.Length && char.IsAsciiDigit(segment[at]))
        {
            ReadFret(segment, ref at, fileLine);
        }

        return true;
    }

    private static int ReadFret(string segment, ref int at, int fileLine)
    {
        int start = at;
        while (at < segment.Length && char.IsAsciiDigit(segment[at]))
        {
            at++;
        }

        if (at == start)
        {
            throw Problem(fileLine, start < segment.Length ? $"the \"{segment[start]}\" has no fret number" : "a fret number is missing at the end of a bar");
        }

        if (at - start > MostFretDigits)
        {
            throw Problem(fileLine, $"the fret number \"{segment[start..at]}\" has more than {MostFretDigits} digits");
        }

        return int.Parse(segment[start..at], CultureInfo.InvariantCulture);
    }

    internal static InvalidDataException Problem(int fileLine, string what) =>
        new($"Line {fileLine} of the text cannot be read as a tab: {what}. Nothing was opened.");

    // ----- Tracks -----

    /// <summary>Puts each row (one tab of the text) into its track.</summary>
    private static List<TabTrack> JoinRows(List<TabBlock> blocks, out int rowsWithoutNumbers, out int tracksOfThoseRows)
    {
        GiveMissingLetters(blocks);
        bool namesKeepApart = NamesKeepApart(blocks);
        var tracks = new List<TabTrack>();
        var withoutNumbers = new List<TabTrack>();
        TabTrack? before = null;
        foreach (var block in blocks)
        {
            var name = namesKeepApart ? block.Name : null;
            var track = TrackOf(tracks, block, name, before);
            if (track is null)
            {
                track = new TabTrack(block, name is { CanBeginTrack: true } ? name : null);
                tracks.Add(track);
            }

            track.Bars.AddRange(block.Bars);
            // A row without numbers after numbered ones counts on by its bars.
            track.NextNumber = block.FirstNumber is { } first ? first + block.Bars.Count : track.NextNumber + block.Bars.Count;
            if (block.FirstNumber is null)
            {
                withoutNumbers.Add(track);
            }

            before = track;
        }

        rowsWithoutNumbers = withoutNumbers.Count;
        tracksOfThoseRows = withoutNumbers.Distinct().Count();
        tracks.ForEach(LinkSlides);
        return tracks;
    }

    /// <summary>A row without any string letter takes those of the nearest earlier row with as many lines that has some.</summary>
    private static void GiveMissingLetters(List<TabBlock> blocks)
    {
        for (int index = 0; index < blocks.Count; index++)
        {
            string?[] labels = blocks[index].Labels;
            var lettered = blocks.Take(index).LastOrDefault(block => block.Labels.Length == labels.Length && block.Labels.Any(label => label is not null));
            if (lettered is not null && labels.All(label => label is null))
            {
                blocks[index] = blocks[index] with { Labels = lettered.Labels };
            }
        }
    }

    /// <summary>One name in the whole text, such as [Lead], says nothing about which rows belong together.</summary>
    private static bool NamesKeepApart(List<TabBlock> blocks)
    {
        var names = blocks.Select(block => block.Name).OfType<TextTabRowName>().Where(name => name.CanBeginTrack).ToList();
        return names.Select(name => name.Identity).Distinct().Count() > 1 || names.Any(name => name.Number > 1);
    }

    /// <summary>The track the row goes on in, or null when it begins one.</summary>
    private static TabTrack? TrackOf(List<TabTrack> tracks, TabBlock block, TextTabRowName? name, TabTrack? before)
    {
        var sameSize = tracks.Where(track => track.Labels.Length == block.Labels.Length).ToList();
        if (name is not null)
        {
            var named = sameSize.Where(track => track.Name?.Identity == name.Identity).ToList();
            // A section such as "Bass Solo" goes on in the track of its instrument, but never begins one.
            if (named.Count > 0 || name.CanBeginTrack)
            {
                return block.FirstNumber is { } nextNumber ? named.Find(track => track.NextNumber == nextNumber) : named.LastOrDefault();
            }
        }

        if (block.FirstNumber is { } number)
        {
            return sameSize.Find(track => track.NextNumber == number);
        }

        // The newest track without numbers (one without a name first), else the track of the row before.
        var sameLetters = sameSize.Where(track => NoteClassesOf(track.Labels).SequenceEqual(NoteClassesOf(block.Labels))).ToList();
        return sameLetters.Where(track => track.NextNumber is null).OrderBy(track => track.Name is null).LastOrDefault()
            ?? sameLetters.Find(track => track == before);
    }

    /// <summary>The string letters as notes, so that e and E, or Bb and A#, are the same letter.</summary>
    private static IEnumerable<int> NoteClassesOf(string?[] labels) =>
        labels.Select(label => label is not null && TryReadLetter(label, out int pitch) ? NoteClassOf(pitch) : NoNote);

    /// <summary>A string letter as a note of the fourth octave; H is the German name of B.</summary>
    private static bool TryReadLetter(string label, out int pitch) => NoteNames.TryParse(label.Replace('H', 'B').Replace('h', 'b') + "4", out pitch);

    /// <summary>A slide mark slides to a note only when the very next onset has one on its line, in the direction of the sign.</summary>
    private static void LinkSlides(TabTrack track)
    {
        for (int bar = 0; bar < track.Bars.Count; bar++)
        {
            var onsets = track.Bars[bar].Onsets;
            for (int index = 0; index < onsets.Count; index++)
            {
                var next = NextOnset(track, bar, index);
                if (next is not null)
                {
                    MarkSlidesTo(onsets[index].Notes, next.Notes);
                }
            }
        }
    }

    /// <summary>The next onset of the bar, else the first of the next bar when it stands at the bar's beginning.</summary>
    private static Onset? NextOnset(TabTrack track, int bar, int index)
    {
        var onsets = track.Bars[bar].Onsets;
        if (index + 1 < onsets.Count)
        {
            return onsets[index + 1];
        }

        var first = bar + 1 < track.Bars.Count ? track.Bars[bar + 1].Onsets.FirstOrDefault() : null;
        return first is { Eighth: 0 } ? first : null;
    }

    private static void MarkSlidesTo(List<TabNote> notes, List<TabNote> targets)
    {
        for (int index = 0; index < notes.Count; index++)
        {
            var note = notes[index];
            if (note.SlideOut != '\0' && targets.Any(target => target.Line == note.Line && FitsSlide(note, target)))
            {
                notes[index] = note with { SlidesToNote = true };
            }
        }
    }

    /// <summary>\ goes to a lower fret, / to a higher or the same one; a dead note fits both.</summary>
    private static bool FitsSlide(TabNote note, TabNote target)
    {
        if (note.IsDead || target.IsDead)
        {
            return true;
        }

        return note.SlideOut == '\\' ? target.Fret < note.Fret : target.Fret >= note.Fret;
    }

    // ----- The song, as alphaTex -----

    private static string AlphaTexOf(List<TabTrack> tracks, string title, int barEighths, int? pickupEighths)
    {
        RefuseBarsTooLong(barEighths);
        int barCount = tracks.Max(track => track.Bars.Count);
        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"\\title {Quote(title)} \\tempo {Tempo} . ");
        for (int index = 0; index < tracks.Count; index++)
        {
            var track = tracks[index];
            var instrument = InstrumentOf(track.Labels);
            var lettered = instrument is null ? TuningOf(track.Labels) : new LetteredTuning([.. instrument.LowToHigh.Reverse()], IsBass: false);
            int[] tuning = lettered.Strings;
            int program = instrument?.Program ?? (lettered.IsBass ? BassGuitar : AcousticGuitar);
            text.Append(CultureInfo.InvariantCulture, $"\\track {Quote(track.Name?.Text ?? $"Tab {index + 1}")} \\instrument {program} ");
            text.Append(CultureInfo.InvariantCulture, $"\\tuning {string.Join(" ", tuning.Select(NoteNames.ToName))} ");
            if (InstrumentFamilies.OfProgram(program) == InstrumentFamily.Bass)
            {
                // alphaTab gives no bass clef once the text names a tuning.
                text.Append("\\clef bass ");
            }

            for (int bar = 0; bar < barCount; bar++)
            {
                if (index == 0 && bar == 0)
                {
                    text.Append(SignatureOf(barEighths));
                    text.Append(pickupEighths is null ? "" : "\\ac ");
                }

                text.Append(":4 ");
                int eighths = bar == 0 ? pickupEighths ?? barEighths : barEighths;
                AppendBar(text, bar < track.Bars.Count ? track.Bars[bar] : new TabBar(eighths, 0, []), eighths, tuning, $"Bar {bar + 1}{(tracks.Count > 1 ? $" of track {index + 1}" : "")}");
                text.Append("| ");
            }
        }

        return text.ToString();
    }

    /// <summary>The bar length most bars have. A crowded bar says nothing about it.</summary>
    private static int BarEighthsOf(List<TabTrack> tracks)
    {
        var lengths = tracks.SelectMany(track => track.Bars).Where(bar => bar.HoldsItsNotes).GroupBy(bar => bar.Eighths)
            .OrderByDescending(group => group.Count()).ThenBy(group => group.Key).Select(group => group.Key).ToList();
        return lengths.Count > 0 ? lengths[0] : PlainBarEighths;
    }

    /// <summary>
    /// The length of a short first bar that is a pickup: it is as long in every track, holds its notes, and at least half of the other bars have the
    /// usual length (uneven hand-made widths say nothing); null when the song has no pickup.
    /// </summary>
    private static int? PickupEighthsOf(List<TabTrack> tracks, int barEighths)
    {
        var firstBars = tracks.Select(track => track.Bars.FirstOrDefault()).ToList();
        int eighths = firstBars[0]?.Eighths ?? barEighths;
        if (eighths >= barEighths || firstBars.Any(bar => bar is null || bar.Eighths != eighths || !bar.HoldsItsNotes))
        {
            return null;
        }

        var otherBars = tracks.SelectMany(track => track.Bars.Skip(1)).ToList();
        bool mostAreUsual = otherBars.Count > 0 && otherBars.Count(bar => bar.Eighths == barEighths) * 2 >= otherBars.Count;
        return mostAreUsual ? eighths : null;
    }

    /// <summary>A long row without bar lines is one bar with more beats than a time signature can have.</summary>
    private static void RefuseBarsTooLong(int eighths)
    {
        int beats = eighths % 2 == 0 ? eighths / 2 : eighths;
        if (beats > MostBeatsInABar)
        {
            throw new InvalidDataException($"The bars of this tab are too long ({eighths} eighths). Put bar lines | into the rows. Nothing was opened.");
        }
    }

    /// <summary>"\ts 4 4 " for eight eighths: an even number of eighths is quarter notes, an odd one is eighths.</summary>
    private static string SignatureOf(int eighths) =>
        eighths % 2 == 0 ? $"\\ts {eighths / 2} 4 " : $"\\ts {eighths} 8 ";

    private sealed record LetteredTuning(int[] Strings, bool IsBass);

    /// <summary>
    /// The tuning from the letters of the first row; a line without a letter keeps its standard string. A letter says the note, not the octave: a
    /// string starts nearest to the standard string of its line and then moves down where the whole tab shows that it is tuned down.
    /// </summary>
    private static LetteredTuning TuningOf(string?[] labels)
    {
        var (standard, isBass) = StandardOf(labels);
        int[] distances = DistancesTo(standard, labels);
        // C G D A E is the usual bass with a high C: against the five-string bass every string stays at the nearest note.
        if (!(isBass && labels.Length == MostBassLines))
        {
            LowerFarStrings(distances);
        }

        int[] tuning = [.. standard.Zip(distances, (pitch, distance) => pitch + distance)];
        LowerUntilEachIsBelowTheOneAbove(tuning);
        return new LetteredTuning(tuning, isBass);
    }

    private static int[] DistancesTo(int[] standard, string?[] labels) =>
        [.. labels.Select((label, line) => label is null ? 0 : DistanceOf(label, standard[line]))];

    /// <summary>The standard tuning the letters are compared with, the highest string first. Four or five lines are a bass and more a guitar, unless the letters say otherwise.</summary>
    private static LetteredTuning StandardOf(string?[] labels)
    {
        if (IsBassOfSixStrings(labels))
        {
            return new LetteredTuning(SixStringBass, IsBass: true);
        }

        if (GuitarWithOneStringLess(labels) is { } guitar)
        {
            return new LetteredTuning(guitar, IsBass: false);
        }

        return new LetteredTuning(StandardTunings[labels.Length - FewestLines], labels.Length is >= FewestBassLines and <= MostBassLines);
    }

    /// <summary>Six letters in fourths (the last step may be a fifth) fit a guitar and a bass; the bass is taken only when its strings are nearer to the letters.</summary>
    private static bool IsBassOfSixStrings(string?[] labels)
    {
        var steps = StepsDownOf(labels);
        if (labels.Length != SixStrings || steps is null || steps.SkipLast(1).Any(step => step != FourthUp) || steps[^1] is not (FourthUp or FifthUp))
        {
            return false;
        }

        return DistancesTo(SixStringBass, labels).Sum(Math.Abs) < DistancesTo(SixStringGuitar, labels).Sum(Math.Abs);
    }

    /// <summary>Five letters with a guitar's major third: the guitar without its high or without its low string; null for any other tab.</summary>
    private static int[]? GuitarWithOneStringLess(string?[] labels)
    {
        var steps = StepsDownOf(labels);
        if (labels.Length != MostBassLines || steps is null || steps[^1] is not (FourthUp or FifthUp))
        {
            return null;
        }

        if (steps[0] == MajorThird && steps[1] == FourthUp && steps[2] == FourthUp)
        {
            return SixStringGuitar[1..];
        }

        return steps[0] == FourthUp && steps[1] == MajorThird && steps[2] == FourthUp ? SixStringGuitar[..^1] : null;
    }

    /// <summary>The half tones from each letter down to the letter of the next line; null when a line has no letter.</summary>
    private static int[]? StepsDownOf(string?[] labels)
    {
        var pitches = new List<int>();
        foreach (var label in labels)
        {
            if (label is null || !TryReadLetter(label, out int pitch))
            {
                return null;
            }

            pitches.Add(pitch);
        }

        return [.. pitches.Zip(pitches.Skip(1), (upper, lower) => KeyNames.Modulo(upper - lower, MusicLimits.SemitonesPerOctave))];
    }

    /// <summary>The half tones from the standard string to the nearest note of the letter, from -5 to 6; 0 for a letter that is no note.</summary>
    private static int DistanceOf(string label, int standardPitch)
    {
        if (!TryReadLetter(label, out int sample))
        {
            return 0;
        }

        int distance = KeyNames.Modulo(sample - standardPitch, MusicLimits.SemitonesPerOctave);
        return distance > HalfOctave ? distance - MusicLimits.SemitonesPerOctave : distance;
    }

    /// <summary>
    /// Half an octave goes down when most strings are that far off. A fourth up is a fifth down only when every string but the lowest is
    /// a fourth up (E down to A): a guitar with a high A has most of its strings a fourth up and is tuned up.
    /// </summary>
    private static void LowerFarStrings(int[] distances)
    {
        if (distances.Count(distance => distance == HalfOctave) * 2 > distances.Length)
        {
            LowerStringsAt(distances, HalfOctave);
        }

        if (distances.SkipLast(1).All(distance => distance == FourthUp))
        {
            LowerStringsAt(distances, FourthUp);
        }
    }

    private static void LowerStringsAt(int[] distances, int distance)
    {
        for (int line = 0; line < distances.Length; line++)
        {
            distances[line] -= distances[line] == distance ? MusicLimits.SemitonesPerOctave : 0;
        }
    }

    /// <summary>The mandolin, ukulele or banjo whose string letters these are; null for any other tab.</summary>
    private static InstrumentSetup? InstrumentOf(string?[] labels)
    {
        var letters = NoteClassesOf(labels).ToList();
        return InstrumentSetups.All.Where(setup => setup.Name is "Ukulele" or "Banjo" or "Mandolin")
            .FirstOrDefault(setup => setup.LowToHigh.Reverse().Select(NoteClassOf).SequenceEqual(letters));
    }

    private static int NoteClassOf(int pitch) => KeyNames.Modulo(pitch, MusicLimits.SemitonesPerOctave);

    /// <summary>The lines run from the highest string down.</summary>
    private static void LowerUntilEachIsBelowTheOneAbove(int[] tuning)
    {
        for (int line = 1; line < tuning.Length; line++)
        {
            while (tuning[line] >= tuning[line - 1] && tuning[line] - MusicLimits.SemitonesPerOctave >= LowestStringPitch)
            {
                tuning[line] -= MusicLimits.SemitonesPerOctave;
            }
        }
    }

    private static void AppendBar(StringBuilder text, TabBar bar, int barEighths, int[] tuning, string where)
    {
        int barSixteenths = barEighths * SixteenthsPerEighth;
        var starts = StartsOf(bar, barEighths);
        int cursor = 0;
        for (int index = 0; index < bar.Onsets.Count; index++)
        {
            int start = starts[index];
            AppendRests(text, start - cursor);
            int end = index + 1 < starts.Count ? starts[index + 1] : barSixteenths;
            // A note behind the end of an overfull bar still gets an eighth.
            var pieces = Split(end > start ? end - start : SixteenthsPerEighth);
            AppendNotes(text, bar.Onsets[index], pieces[0], tuning, where);
            foreach (var piece in pieces.Skip(1))
            {
                AppendRest(text, piece);
            }

            cursor = start + pieces.Sum(piece => piece.Sixteenths);
        }

        AppendRests(text, barSixteenths - cursor);
    }

    /// <summary>
    /// Where each chord starts, in sixteenths: its eighth. A bar with more notes than eighths is spread over its own width in sixteenths instead,
    /// when all its notes fit that way.
    /// </summary>
    private static List<int> StartsOf(TabBar bar, int barEighths)
    {
        List<int> onEighths = [.. bar.Onsets.Select(onset => onset.Eighth * SixteenthsPerEighth)];
        if (bar.Onsets.Count == 0 || bar.Onsets[^1].Eighth < barEighths)
        {
            return onEighths;
        }

        int barSixteenths = barEighths * SixteenthsPerEighth;
        var onSixteenths = SpreadOverTheWidth(bar, barSixteenths);
        return onSixteenths[^1] < barSixteenths ? onSixteenths : onEighths;
    }

    private static List<int> SpreadOverTheWidth(TabBar bar, int barSixteenths)
    {
        // Most tabs have a dash in front of the first note; a note in the very first column says that this one has none.
        int origin = bar.Onsets[0].Column == 0 ? 0 : 1;
        var starts = new List<int>();
        int previous = -1;
        foreach (var onset in bar.Onsets)
        {
            double place = (onset.Column - origin) / (double)(bar.Width - origin) * barSixteenths;
            previous = Math.Max(previous + 1, (int)Math.Round(place));
            starts.Add(previous);
        }

        return starts;
    }

    /// <summary>A length in sixteenths as the longest note lengths that add up to it.</summary>
    private static List<(int Sixteenths, int Duration, bool Dotted)> Split(int sixteenths)
    {
        var pieces = new List<(int Sixteenths, int Duration, bool Dotted)>();
        while (sixteenths > 0)
        {
            var piece = Lengths.First(length => length.Sixteenths <= sixteenths);
            pieces.Add(piece);
            sixteenths -= piece.Sixteenths;
        }

        return pieces;
    }

    private static void AppendRests(StringBuilder text, int sixteenths) => Split(Math.Max(0, sixteenths)).ForEach(piece => AppendRest(text, piece));

    private static void AppendRest(StringBuilder text, (int Sixteenths, int Duration, bool Dotted) piece) =>
        text.Append(CultureInfo.InvariantCulture, $"r.{piece.Duration} {(piece.Dotted ? "{d} " : "")}");

    private static void AppendNotes(StringBuilder text, Onset onset, (int Sixteenths, int Duration, bool Dotted) piece, int[] tuning, string where)
    {
        var notes = onset.Notes.Select(note => NoteText(note, tuning, where));
        text.Append(CultureInfo.InvariantCulture, $"({string.Join(" ", notes)}).{piece.Duration} {(piece.Dotted ? "{d} " : "")}");
    }

    /// <summary>"5.3{h}": the fret, the string (alphaTex counts from the highest string, as the lines do) and the marks. A note that cannot be played stops the whole song.</summary>
    private static string NoteText(TabNote note, int[] tuning, string where)
    {
        if (note.Fret > MusicLimits.HighestFret || tuning[note.Line] + note.Fret > MusicLimits.HighestMidiNumber)
        {
            throw new InvalidDataException($"{where}, line {note.Line + 1}: fret {note.Fret} cannot be played (the highest fret is {MusicLimits.HighestFret}). Nothing was opened.");
        }

        var effects = new List<string>();
        AddIf(effects, note.IsGhost, "g");
        AddIf(effects, note.IsHammer, "h");
        AddIf(effects, note.IsVibrato, "v");
        int bendSteps = note.BendHalfTones * BendStepsPerHalfTone;
        effects.Add(note.Bend switch { 'b' => $"b (0 {bendSteps})", 'r' => $"b (0 {bendSteps} 0)", _ => "" });
        effects.Add(note.SlideIn switch { '/' => "sib", '\\' => "sia", _ => "" });
        effects.Add(SlideOutEffect(note));
        string braces = string.Join(" ", effects.Where(effect => effect.Length > 0));
        string fret = note.IsDead ? "x" : note.Fret.ToString(CultureInfo.InvariantCulture);
        return $"{fret}.{note.Line + 1}{(braces.Length > 0 ? "{" + braces + "}" : "")}";
    }

    /// <summary>A slide to the next note on the line is a shift slide (its direction is the notes' own); any other slides out up or down (<see cref="LinkSlides"/>).</summary>
    private static string SlideOutEffect(TabNote note) => note.SlideOut switch
    {
        '\0' => "",
        _ when note.SlidesToNote => "ss",
        '/' => "sou",
        _ => "sod",
    };

    private static void AddIf(List<string> effects, bool condition, string effect)
    {
        if (condition)
        {
            effects.Add(effect);
        }
    }

    private static string Quote(string text) => "\"" + text.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
}
