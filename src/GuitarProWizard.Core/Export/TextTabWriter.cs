using System.Globalization;
using System.Text;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Export;

/// <summary>The text of a tab, and the sentences that name what the text does not hold (empty when nothing was left out).</summary>
public sealed record TextTabResult(string Text, IReadOnlyList<string> Notices);

/// <summary>
/// A string track as a text tab (File menu, Export as text tab…): rows of at most 80 characters (a bar that is wider than that has a row of its own), each with a line of bar numbers,
/// the chord names above the bars that have them, and one line of dashes and fret numbers per string, the highest string first, starting with the string's letter. The notes
/// stand where they fall in the bar, three columns for an eighth; the spacing is the only rhythm the text holds. Marks follow a fret: h hammer-on, p pull-off, b bend, r bend and release,
/// ~ vibrato, / slide up and \ slide down (also in front of a fret: slide in); x is a dead note and (5) a ghost note. A beat of empty space is written as blanks. A note that is tied
/// from the note before it has no text of its own: the note before it lasts until the next note. The text has CRLF line ends; <see cref="ToBytes"/> makes the file's bytes.
/// <see cref="TextTabReader"/> reads the text back.
/// </summary>
public static class TextTabWriter
{
    public const string Extension = ".txt";

    /// <summary>The most characters of a row; a single bar wider than this stands alone in its row.</summary>
    public const int RowWidth = 80;

    public const int ColumnsPerEighth = 3;

    /// <summary>The tick length of an eighth note in alphaTab (a quarter note is 960).</summary>
    public const int TicksPerEighth = 480;

    public const string LineEnd = "\r\n";

    private const char Filler = '-';
    private const char BarLine = '|';
    private const char Blank = ' ';
    private const int LeadingFillers = 1;
    private const int NoteGap = 1;

    private static readonly UTF8Encoding Utf8WithoutBom = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>The staff of the track the tab is written from (the first one with strings); null for a drum, keyboard or other track without strings.</summary>
    public static Staff? StringedStaff(Track track) => track.Staves.FirstOrDefault(staff => staff.IsStringed && staff.Tuning.Count > 0);

    /// <summary>The file's bytes: UTF-8 without a byte order mark.</summary>
    public static byte[] ToBytes(string text) => Utf8WithoutBom.GetBytes(text);

    /// <summary>
    /// The text tabs of every track with strings, one after the other, each under a line with the name of its track ("" for a song without such a track); the file of a whole song.
    /// </summary>
    public static TextTabResult WriteAll(Score score)
    {
        var tracks = score.Tracks.Where(track => StringedStaff(track) is not null).ToList();
        var sections = tracks.Select(track => HeadingOf(track) + LineEnd + TextOf(track));
        var notices = new List<string>();
        var leftOut = score.Tracks.Where(track => StringedStaff(track) is null).Select(HeadingOf).ToList();
        if (leftOut.Count > 0)
        {
            notices.Add($"Tracks without strings are not in the text tab: {string.Join(", ", leftOut)}.");
        }

        notices.AddRange(TextTabNotices.For(score, tracks.Select(track => StringedStaff(track)!).ToList()));
        return new TextTabResult(string.Concat(sections), notices);
    }

    private static string HeadingOf(Track track)
    {
        string name = string.Concat(track.Name.Where(letter => !char.IsControl(letter))).Trim();
        return name.Length > 0 ? name : $"Track {track.Index + 1}";
    }

    /// <summary>The text tab of the track: every bar, in rows. Throws <see cref="ArgumentException"/> for a track without strings (<see cref="StringedStaff"/> says which).</summary>
    public static TextTabResult Write(Track track)
    {
        string text = TextOf(track);
        return new TextTabResult(text, TextTabNotices.For(track.Score, [StringedStaff(track)!]));
    }

    private static string TextOf(Track track)
    {
        var staff = StringedStaff(track) ?? throw new ArgumentException("The track has no strings.", nameof(track));
        var labels = LabelsOf(staff);
        int labelWidth = labels.Max(label => label.Length);
        var bars = staff.Bars.Select(WriteBar).ToList();
        var text = new StringBuilder();
        int next = 0;
        while (next < bars.Count)
        {
            int first = next;
            int rowLength = labelWidth + 1 + bars[next].Width + 1;
            next++;
            while (next < bars.Count && rowLength + bars[next].Width + 1 <= RowWidth)
            {
                rowLength += bars[next].Width + 1;
                next++;
            }

            AppendRow(text, labels, labelWidth, bars.GetRange(first, next - first), first);
        }

        return text.ToString();
    }

    /// <summary>The letters at the left of the lines, the highest string first; the highest string is written small when the lowest has the same letter (e and E).</summary>
    private static List<string> LabelsOf(Staff staff)
    {
        var labels = staff.Tuning.Select(pitch => KeyNames.PitchClassName((int)pitch, useFlats: false)).ToList();
        if (labels.Count > 1 && labels[0] == labels[^1])
        {
            labels[0] = labels[0].ToLowerInvariant();
        }

        return labels;
    }

    private static void AppendRow(StringBuilder text, List<string> labels, int labelWidth, List<BarText> rowBars, int firstBar)
    {
        string margin = new(Blank, labelWidth + 1);
        string chordLine = margin;
        string numberLine = margin;
        var stringLines = labels.Select(label => label.PadRight(labelWidth) + BarLine).ToList();
        for (int index = 0; index < rowBars.Count; index++)
        {
            var bar = rowBars[index];
            chordLine = PutAt(chordLine, margin.Length + StartOf(rowBars, index), bar.ChordNames);
            numberLine = PutAt(numberLine, margin.Length + StartOf(rowBars, index), [(0, (firstBar + index + 1).ToString(CultureInfo.InvariantCulture))]);
            for (int line = 0; line < stringLines.Count; line++)
            {
                stringLines[line] += new string(bar.Lines[line]) + BarLine;
            }
        }

        if (chordLine.Trim().Length > 0)
        {
            text.Append(chordLine.TrimEnd()).Append(LineEnd);
        }

        text.Append(numberLine.TrimEnd()).Append(LineEnd);
        stringLines.ForEach(line => text.Append(line).Append(LineEnd));
        text.Append(LineEnd);
    }

    /// <summary>The column of a bar's first character inside the row's bars (after the row's start and the bar lines before it).</summary>
    private static int StartOf(List<BarText> rowBars, int index) => rowBars.Take(index).Sum(bar => bar.Width + 1);

    /// <summary>The line with each text written over it at its column (the line grows when a text reaches past its end; a name never runs into the one before it).</summary>
    private static string PutAt(string line, int start, IEnumerable<(int Column, string Text)> texts)
    {
        var characters = new StringBuilder(line);
        int free = start;
        foreach (var (column, text) in texts.OrderBy(item => item.Column))
        {
            int at = Math.Max(start + column, free);
            characters.Append(Blank, Math.Max(0, at - characters.Length));
            characters.Remove(at, Math.Min(text.Length, characters.Length - at));
            characters.Insert(at, text);
            free = at + text.Length + 1;
        }

        return characters.ToString();
    }

    /// <summary>One bar: its width, the characters of each string line and the chord names with their columns.</summary>
    private sealed record BarText(int Width, char[][] Lines, List<(int Column, string Text)> ChordNames);

    private static BarText WriteBar(Bar bar)
    {
        int stringCount = bar.Staff.Tuning.Count;
        int nominalColumns = (int)Math.Round(bar.MasterBar.CalculateDuration() / TicksPerEighth * ColumnsPerEighth);
        // A bar marked "repeat the previous bar" shows the notes it plays; its width stays its own.
        var played = SimileWriter.PlayedBar(bar);
        // A voice nobody plays in can hold a placeholder beat (Guitar Pro 7 and 8 files do), which is no empty space.
        var beats = played.Voices.Where(voice => !voice.IsEmpty).SelectMany(voice => voice.Beats).ToList();
        var groups = NoteGroups(bar, beats, stringCount);
        var placed = Place(groups);
        int width = LeadingFillers + Math.Max(nominalColumns, placed.Count == 0 ? 0 : placed[^1].Column + placed[^1].Width + NoteGap);
        var lines = Enumerable.Range(0, stringCount).Select(_ => Enumerable.Repeat(Filler, width).ToArray()).ToArray();
        BlankEmptySpace(lines, played, beats);
        foreach (var (column, _, tokens) in placed)
        {
            foreach (var (line, token) in tokens)
            {
                token.CopyTo(0, lines[line], LeadingFillers + column, token.Length);
            }
        }

        return new BarText(width, lines, ChordNamesOf(beats));
    }

    private sealed record Placed(int Column, int Width, List<(int Line, string Token)> Tokens);

    /// <summary>The notes that start in the bar, grouped by the tick they start at (the beats of all voices; a note tied from the one before has no text).</summary>
    private static SortedDictionary<long, List<(int Line, string Token)>> NoteGroups(Bar bar, List<Beat> beats, int stringCount)
    {
        var groups = new SortedDictionary<long, List<(int Line, string Token)>>();
        foreach (var beat in beats.Where(beat => !beat.IsEmpty))
        {
            // By time, not by column: in a fast run two beats can fall on the same column and would pass for a chord.
            long start = (long)Math.Round(beat.PlaybackStart);
            foreach (var note in beat.Notes.Where(note => !PlayedTies.IsHeldFromBefore(bar, note)))
            {
                int line = stringCount - (int)note.String;
                var group = groups.TryGetValue(start, out var found) ? found : groups[start] = [];
                if (line >= 0 && line < stringCount && group.All(item => item.Line != line))
                {
                    group.Add((line, TokenOf(note)));
                }
            }
        }

        return groups;
    }

    /// <summary>Gives each group its column: where its beat falls, or further right when the notes before it need the room (a dash always stays between two notes).</summary>
    private static List<Placed> Place(SortedDictionary<long, List<(int Line, string Token)>> groups)
    {
        var placed = new List<Placed>();
        int free = 0;
        foreach (var (start, tokens) in groups.Where(pair => pair.Value.Count > 0))
        {
            int column = Math.Max(ColumnOf(start), free);
            int width = tokens.Max(item => item.Token.Length);
            placed.Add(new Placed(column, width, tokens));
            free = column + width + NoteGap;
        }

        return placed;
    }

    private static int ColumnOf(double ticks) => (int)Math.Round(ticks / TicksPerEighth * ColumnsPerEighth);

    /// <summary>
    /// Writes empty space as blanks, only where no other voice has a beat. A bar in which no voice has anything is blank only when its first voice
    /// is empty space from start to end; a shorter beat there is a placeholder.
    /// </summary>
    private static void BlankEmptySpace(char[][] lines, Bar bar, List<Beat> beats)
    {
        int width = lines[0].Length;
        var gaps = beats.Where(beat => beat.IsEmpty);
        if (beats.Count == 0 && bar.Voices.Count > 0 && EmptySpaceFile.IsWholeBarGap(bar.Voices[0]))
        {
            gaps = bar.Voices[0].Beats;
        }

        var taken = beats.Where(beat => !beat.IsEmpty).SelectMany(beat => ColumnsOf(beat, width)).ToHashSet();
        foreach (int column in gaps.SelectMany(beat => ColumnsOf(beat, width)).Where(column => !taken.Contains(column)))
        {
            foreach (var line in lines)
            {
                line[column] = Blank;
            }
        }
    }

    /// <summary>The columns of a bar's lines that the beat lasts over.</summary>
    private static IEnumerable<int> ColumnsOf(Beat beat, int width)
    {
        int from = LeadingFillers + ColumnOf(beat.PlaybackStart);
        int to = Math.Min(LeadingFillers + ColumnOf(beat.PlaybackStart + beat.PlaybackDuration), width);
        return Enumerable.Range(from, Math.Max(0, to - from));
    }

    private static List<(int Column, string Text)> ChordNamesOf(List<Beat> beats) =>
        [.. beats.Where(beat => !string.IsNullOrWhiteSpace(beat.Chord?.Name))
            .Select(beat => (LeadingFillers + ColumnOf(beat.PlaybackStart), beat.Chord!.Name.Trim()))];

    /// <summary>The text of one note: a slide-in sign, the fret (x for a dead note, (5) for a ghost note), then its marks.</summary>
    private static string TokenOf(Note note)
    {
        var token = new StringBuilder();
        token.Append(note.SlideInType switch { SlideInType.IntoFromBelow => "/", SlideInType.IntoFromAbove => "\\", _ => "" });
        string fret = note.IsDead ? "x" : ((int)note.Fret).ToString(CultureInfo.InvariantCulture);
        token.Append(note.IsGhost ? $"({fret})" : fret);
        if (note.IsHammerPullOrigin)
        {
            bool goesDown = note.HammerPullDestination is { } target && target.Fret < note.Fret;
            token.Append(goesDown ? 'p' : 'h');
        }

        if (note.BendPoints is { Count: > 0 } bend)
        {
            token.Append(bend[^1].Value < bend.Max(point => point.Value) ? 'r' : 'b');
        }

        if (note.Vibrato != VibratoType.None || note.Beat.Vibrato != VibratoType.None)
        {
            token.Append('~');
        }

        token.Append(SlideOutSign(note));
        return token.ToString();
    }

    private static string SlideOutSign(Note note) => note.SlideOutType switch
    {
        SlideOutType.OutUp => "/",
        SlideOutType.OutDown => "\\",
        SlideOutType.Shift or SlideOutType.Legato => note.SlideTarget is { } target && target.Fret < note.Fret ? "\\" : "/",
        _ => "",
    };
}
