using System.Globalization;
using System.Text;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Export;

/// <summary>The text of a tab, and the sentences that name what the text does not hold (empty when nothing was left out).</summary>
public sealed record TextTabResult(string Text, IReadOnlyList<string> Notices);

/// <summary>
/// A string track as a text tab (File menu, Export as text tab…): rows of at most 80 characters (a bar that is wider than that has a row of its own), each with a line of bar numbers,
/// the chord names above the bars that have them, and one line of dashes and fret numbers per string, the highest string first, starting with the string's letter. The notes
/// stand where they fall in the bar, three columns for an eighth; the spacing is the only rhythm the text holds. Marks follow a fret: h hammer-on, p pull-off, b bend, r bend and release,
/// ~ vibrato, / slide up and \ slide down (also in front of a fret: slide in); x is a dead note and (5) a ghost note. A beat of empty space is written as blanks. A note that is tied
/// from the note before it has no text of its own: the note before it lasts until the next note, and the marks of the tied parts stand with it. Of two voices on one string
/// only the first is written. A track with several staves with strings has one tab for each staff that holds notes, under a line with its name. The text has CRLF line ends; <see cref="ToBytes"/> makes the file's bytes.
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
    private const int BarsSearchedForSlideTarget = 3;

    private static readonly UTF8Encoding Utf8WithoutBom = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>The first staff of the track with strings; null for a drum, keyboard or other track without strings, which has no text tab.</summary>
    public static Staff? StringedStaff(Track track) => track.Staves.FirstOrDefault(HasStrings);

    private static bool HasStrings(Staff staff) => staff.IsStringed && staff.Tuning.Count > 0;

    /// <summary>The staves a tab is written from: those with strings that hold a note, or the first with strings when none does.</summary>
    private static List<Staff> WrittenStaves(Track track)
    {
        var stringed = track.Staves.Where(HasStrings).ToList();
        var withNotes = stringed.Where(staff => staff.Bars.Any(bar => bar.Voices.Any(voice => voice.Beats.Any(beat => beat.Notes.Count > 0)))).ToList();
        return withNotes.Count > 0 ? withNotes : [.. stringed.Take(1)];
    }

    /// <summary>The file's bytes: UTF-8 without a byte order mark.</summary>
    public static byte[] ToBytes(string text) => Utf8WithoutBom.GetBytes(text);

    /// <summary>
    /// The text tabs of every track with strings, one after the other, each under a line with the name of its track ("" for a song without such a track); the file of a whole song.
    /// </summary>
    /// <param name="songBars">The song's own number (1-based) of each bar of a part a run writes; null = the score's own numbers.</param>
    public static TextTabResult WriteAll(Score score, IReadOnlyList<int>? songBars = null)
    {
        var tracks = score.Tracks.Where(track => StringedStaff(track) is not null).ToList();
        var barsOfSong = BarsOfSong(score, songBars);
        bool hasGap = barsOfSong is not null && barsOfSong.Zip(barsOfSong.Skip(1)).Any(pair => pair.Second != pair.First + 1);
        // The reader joins the rows of a track by their numbers, so these always count on.
        int firstNumber = barsOfSong is null || hasGap ? 1 : barsOfSong[0];
        var lostNotes = new TextTabLostNotes { SongBars = barsOfSong };
        var written = new List<Staff>();
        var sections = new StringBuilder();
        if (hasGap && tracks.Count > 0)
        {
            sections.Append(BarsOfSongLines(barsOfSong!));
        }

        foreach (var track in tracks)
        {
            var staves = WrittenStaves(track);
            written.AddRange(staves);
            sections.Append(TabsOf(track, staves, HeadingOf(track) + LineEnd, firstNumber, lostNotes));
        }

        var notices = new List<string>();
        var leftOut = score.Tracks.Where(track => StringedStaff(track) is null).Select(HeadingOf).ToList();
        if (leftOut.Count > 0)
        {
            notices.Add($"Tracks without strings are not in the text tab: {string.Join(", ", leftOut)}.");
        }

        notices.AddRange(TextTabNotices.For(score, written, lostNotes));
        return new TextTabResult(sections.ToString(), notices);
    }

    /// <summary>The list of the song's bars for every bar of the score, which holds the part several times when practice speeds are written out.</summary>
    private static List<int>? BarsOfSong(Score score, IReadOnlyList<int>? songBars)
    {
        if (songBars is not { Count: > 0 } || score.MasterBars.Count % songBars.Count != 0)
        {
            return null;
        }

        return [.. Enumerable.Range(0, score.MasterBars.Count).Select(index => songBars[index % songBars.Count])];
    }

    /// <summary>"Bars of the song: 1-10, 7-10, 7-22", broken at a comma to lines of a row's width, and an empty line.</summary>
    private static string BarsOfSongLines(List<int> barsOfSong)
    {
        var ranges = BarRanges.Format([.. barsOfSong.Select(number => number - 1)]).Split(", ");
        var lines = new StringBuilder();
        string line = $"Bars of the song: {ranges[0]}";
        foreach (string range in ranges.Skip(1))
        {
            // Two characters for the comma and the space, one for the comma that ends a broken line.
            if (line.Length + range.Length + 3 > RowWidth)
            {
                lines.Append(line).Append(',').Append(LineEnd);
                line = range;
                continue;
            }

            line = $"{line}, {range}";
        }

        return lines.Append(line).Append(LineEnd).Append(LineEnd).ToString();
    }

    internal static string HeadingOf(Track track)
    {
        string name = string.Concat(track.Name.Where(letter => !char.IsControl(letter))).Trim();
        return name.Length > 0 ? name : $"Track {track.Index + 1}";
    }

    /// <summary>The text tab of the track: every bar, in rows. Throws <see cref="ArgumentException"/> for a track without strings (<see cref="StringedStaff"/> says which).</summary>
    public static TextTabResult Write(Track track)
    {
        var staves = WrittenStaves(track);
        if (staves.Count == 0)
        {
            throw new ArgumentException("The track has no strings.", nameof(track));
        }

        var lostNotes = new TextTabLostNotes();
        string text = TabsOf(track, staves, "", firstNumber: 1, lostNotes);
        return new TextTabResult(text, TextTabNotices.For(track.Score, staves, lostNotes));
    }

    /// <summary>The track's tab under <paramref name="headingOfOneStaff"/>; with several staves each tab has a line with the track's name and its number.</summary>
    private static string TabsOf(Track track, List<Staff> staves, string headingOfOneStaff, int firstNumber, TextTabLostNotes lostNotes)
    {
        if (staves.Count == 1)
        {
            return headingOfOneStaff + TextOf(staves[0], firstNumber, lostNotes);
        }

        return string.Concat(staves.Select((staff, index) => $"{HeadingOf(track)}, staff {index + 1}{LineEnd}{TextOf(staff, firstNumber, lostNotes)}"));
    }

    private static string TextOf(Staff staff, int firstNumber, TextTabLostNotes lostNotes)
    {
        var labels = LabelsOf(staff);
        int labelWidth = labels.Max(label => label.Length);
        var bars = staff.Bars.Select(bar => WriteBar(bar, lostNotes)).ToList();
        var text = new StringBuilder();
        int next = 0;
        while (next < bars.Count)
        {
            int first = next;
            int rowLength = labelWidth + 1 + bars[next].Width + 1;
            next++;
            // A chord name can reach past its bar, so the names count for the length of the row too.
            while (next < bars.Count && rowLength + bars[next].Width + 1 <= RowWidth
                && labelWidth + 1 + NamesLength(bars.GetRange(first, next + 1 - first)) <= RowWidth)
            {
                rowLength += bars[next].Width + 1;
                next++;
            }

            AppendRow(text, labels, labelWidth, bars.GetRange(first, next - first), firstNumber + first);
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

    private static void AppendRow(StringBuilder text, List<string> labels, int labelWidth, List<BarText> rowBars, int firstNumber)
    {
        string margin = new(Blank, labelWidth + 1);
        string chordLine = margin;
        string numberLine = margin;
        var stringLines = labels.Select(label => label.PadRight(labelWidth) + BarLine).ToList();
        // All names of the row at once, so a name is not cut by one of the next bar.
        chordLine = PutAt(chordLine, margin.Length, NamesOf(rowBars));
        for (int index = 0; index < rowBars.Count; index++)
        {
            var bar = rowBars[index];
            numberLine = PutAt(numberLine, margin.Length + StartOf(rowBars, index), [(0, (firstNumber + index).ToString(CultureInfo.InvariantCulture))]);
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

    /// <summary>The chord names of the row's bars, with their columns counted from the start of the row's first bar.</summary>
    private static IEnumerable<(int Column, string Text)> NamesOf(List<BarText> rowBars) =>
        rowBars.SelectMany((bar, index) => bar.ChordNames.Select(name => (StartOf(rowBars, index) + name.Column, name.Text)));

    /// <summary>How far the chord names of the row reach, from the start of its first bar.</summary>
    private static int NamesLength(List<BarText> rowBars) => PutAt("", 0, NamesOf(rowBars)).Length;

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

    private static BarText WriteBar(Bar bar, TextTabLostNotes lostNotes)
    {
        int stringCount = bar.Staff.Tuning.Count;
        int nominalColumns = (int)Math.Round(bar.MasterBar.CalculateDuration() / TicksPerEighth * ColumnsPerEighth);
        // A bar marked "repeat the previous bar" shows the notes it plays; its width stays its own.
        var played = SimileWriter.PlayedBar(bar);
        // A voice nobody plays in can hold a placeholder beat (Guitar Pro 7 and 8 files do), which is no empty space.
        var beats = played.Voices.Where(voice => !voice.IsEmpty).SelectMany(voice => voice.Beats).ToList();
        var groups = NoteGroups(bar, beats, stringCount, lostNotes);
        var placed = Place(groups);
        int width = LeadingFillers + Math.Max(nominalColumns, placed.Count == 0 ? 0 : placed[^1].Column + placed[^1].Width + NoteGap);
        var lines = Enumerable.Range(0, stringCount).Select(_ => Enumerable.Repeat(Filler, width).ToArray()).ToArray();
        BlankEmptySpace(lines, played, beats);
        foreach (var (_, column, _, tokens) in placed)
        {
            foreach (var (line, token, _) in tokens)
            {
                token.CopyTo(0, lines[line], LeadingFillers + column, token.Length);
            }
        }

        return new BarText(width, lines, ChordNamesOf(beats, placed));
    }

    private sealed record Placed(long Start, int Column, int Width, List<(int Line, string Token, int Fret)> Tokens);

    /// <summary>
    /// The notes that start in the bar, grouped by the tick they start at (the beats of all voices; a note tied from the one before has no text). A note whose line
    /// another fret has taken, or whose fret lies below the open string, is left out and its bar's number goes into <paramref name="lostNotes"/>.
    /// </summary>
    private static SortedDictionary<long, List<(int Line, string Token, int Fret)>> NoteGroups(Bar bar, List<Beat> beats, int stringCount, TextTabLostNotes lostNotes)
    {
        var groups = new SortedDictionary<long, List<(int Line, string Token, int Fret)>>();
        foreach (var beat in beats.Where(beat => !beat.IsEmpty))
        {
            // By time, not by column: in a fast run two beats can fall on the same column and would pass for a chord.
            long start = (long)Math.Round(beat.PlaybackStart);
            foreach (var note in beat.Notes.Where(note => !PlayedTies.IsHeldFromBefore(bar, note)))
            {
                int line = stringCount - (int)note.String;
                var group = groups.TryGetValue(start, out var found) ? found : groups[start] = [];
                if (line < 0 || line >= stringCount)
                {
                    continue;
                }

                int fret = (int)note.Fret;
                // A tab has no sign for such a fret; a dead note is an x whatever its fret.
                if (fret < 0 && !note.IsDead)
                {
                    lostNotes.BelowOpenString.Add(lostNotes.NumberOf(bar));
                    continue;
                }

                if (group.All(item => item.Line != line))
                {
                    if (fret > MusicLimits.HighestFret && !note.IsDead)
                    {
                        lostNotes.AboveHighestFret.Add(bar.Staff.Track);
                    }

                    group.Add((line, TokenOf(bar, note), fret));
                }
                else if (group.Any(item => item.Line == line && item.Fret != fret))
                {
                    lostNotes.SecondVoice.Add(lostNotes.NumberOf(bar));
                }
            }
        }

        return groups;
    }

    /// <summary>Gives each group its column: where its beat falls, or further right when the notes before it need the room (a dash always stays between two notes).</summary>
    private static List<Placed> Place(SortedDictionary<long, List<(int Line, string Token, int Fret)>> groups)
    {
        var placed = new List<Placed>();
        int free = 0;
        foreach (var (start, tokens) in groups.Where(pair => pair.Value.Count > 0))
        {
            int column = Math.Max(ColumnOf(start), free);
            int width = tokens.Max(item => item.Token.Length);
            placed.Add(new Placed(start, column, width, tokens));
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

    private static List<(int Column, string Text)> ChordNamesOf(List<Beat> beats, List<Placed> placed) =>
        [.. beats.Where(beat => !string.IsNullOrWhiteSpace(beat.Chord?.Name))
            .Select(beat => (LeadingFillers + NameColumn((long)Math.Round(beat.PlaybackStart), placed), beat.Chord!.Name.Trim()))];

    /// <summary>
    /// A name stands over the notes of its time. A beat without notes of its own (a rest, or notes tied from before) keeps the column
    /// of its time, and moves right only as far as the notes before it reach.
    /// </summary>
    private static int NameColumn(long start, List<Placed> placed)
    {
        var own = placed.Find(group => group.Start == start);
        if (own is not null)
        {
            return own.Column;
        }

        var before = placed.FindLast(group => group.Start < start);
        int free = before is null ? 0 : before.Column + before.Width + NoteGap;
        return Math.Max(ColumnOf(start), free);
    }

    /// <summary>The note and the notes tied to it, which have no text of their own. In a bar with the percent sign the chain ends with the repeated bar.</summary>
    private static List<Note> HeldParts(Bar writtenBar, Note first)
    {
        var parts = new List<Note> { first };
        var firstBar = first.Beat.Voice.Bar;
        var next = first.TieDestination;
        while (next is not null && !parts.Contains(next) && (firstBar == writtenBar || next.Beat.Voice.Bar == firstBar)
            && PlayedTies.IsHeldFromBefore(next.Beat.Voice.Bar, next))
        {
            parts.Add(next);
            next = next.TieDestination;
        }

        return parts;
    }

    /// <summary>
    /// The text of one note: a slide-in sign, the fret (x for a dead note, (5) for a ghost note), then the marks of the whole held note: a mark often stands on
    /// a tied part, where it is played.
    /// </summary>
    private static string TokenOf(Bar bar, Note note)
    {
        var parts = HeldParts(bar, note);
        var token = new StringBuilder();
        token.Append(note.SlideInType switch { SlideInType.IntoFromBelow => "/", SlideInType.IntoFromAbove => "\\", _ => "" });
        string fret = note.IsDead ? "x" : ((int)note.Fret).ToString(CultureInfo.InvariantCulture);
        token.Append(note.IsGhost ? $"({fret})" : fret);
        if (parts.LastOrDefault(part => part.IsHammerPullOrigin) is { } hammered)
        {
            var target = TargetAfter(parts, hammered.HammerPullDestination);
            token.Append(target is not null && target.Fret < note.Fret ? 'p' : 'h');
        }

        var bend = parts.SelectMany(part => part.BendPoints ?? []).ToList();
        if (bend.Count > 0)
        {
            token.Append(bend[^1].Value < bend.Max(point => point.Value) ? 'r' : 'b');
        }

        if (parts.Any(part => part.Vibrato != VibratoType.None || part.Beat.Vibrato != VibratoType.None))
        {
            token.Append('~');
        }

        token.Append(SlideOutSign(parts));
        return token.ToString();
    }

    /// <summary>The note a hammer-on or slide of the held note goes to: never one of its own tied parts.</summary>
    private static Note? TargetAfter(List<Note> parts, Note? marked)
    {
        if (marked is not null && !parts.Contains(marked))
        {
            return marked;
        }

        var last = parts[^1];
        int lastSearchedBar = (int)last.Beat.Voice.Bar.Index + BarsSearchedForSlideTarget;
        for (var beat = last.Beat.NextBeat; beat is not null && (int)beat.Voice.Bar.Index <= lastSearchedBar; beat = beat.NextBeat)
        {
            var found = beat.Notes.FirstOrDefault(other => other.String == last.String);
            if (found is not null)
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>The sign of the slide out of the last part that has one; the direction is measured from the held fret.</summary>
    private static string SlideOutSign(List<Note> parts)
    {
        var slid = parts.LastOrDefault(part => part.SlideOutType is SlideOutType.OutUp or SlideOutType.OutDown or SlideOutType.Shift or SlideOutType.Legato);
        return slid?.SlideOutType switch
        {
            null => "",
            SlideOutType.OutUp => "/",
            SlideOutType.OutDown => "\\",
            _ => TargetAfter(parts, slid.SlideTarget) is { } target && target.Fret < parts[0].Fret ? "\\" : "/",
        };
    }
}
