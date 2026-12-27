using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Lengthen into gaps (legato): each selected note or chord lasts until the next note of its voice starts. The rests right after it (over bar lines,
/// up to the next note; to the end of its own bar only when no note follows or a repeat sign, ending or jump lies first) are taken into its length, so notes stay where they are and the rests disappear; a length that is
/// not one written note value is cut into tied pieces (and at a bar line). Each voice is changed on its own, from its first selected beat. A rest
/// before a selected note stays, as does the rest after a note that is not selected. Refused: a voice with a tuplet or a grace note in the changed
/// range, a tie that reaches into it behind its first beat (a note held over either edge stays held), and a selection with no rest after any selected note (a voice without one stays as it is). Built on <see cref="DisplaceCommand"/>; undo puts every beat back.
/// </summary>
public sealed class LengthenIntoGapsCommand(IReadOnlyList<SelectedItem> selected) : DisplaceCommand(selected, 0, DisplaceEdge.Cut)
{
    private const int MostBarsNamed = 3;
    private const string NoNote = "";

    /// <summary>The bars (0-based) of the notes held to the end of their own bar only, by the sign that stopped them.</summary>
    private readonly SortedDictionary<string, SortedSet<int>> cutShort = [];

    protected override bool IsBehindLongNotes => true;

    protected override bool KeepsFirstBeat => true;

    // It makes notes longer beat by beat, so it takes plain beats only.
    protected override bool MovesGroupsWhole => false;

    public override string Description => "Lengthen into gaps";

    protected override string Verb => "lengthened";

    protected override bool HandsOverRestMarks => true;

    public override EditResult Apply(Score score)
    {
        cutShort.Clear();
        return base.Apply(score);
    }

    protected override string CheckSettings() => "";

    protected override string CheckShift(int total) => "";

    /// <summary>The range goes on over the plain rests after the last selected beat that it may take.</summary>
    protected override Beat LastBeatOf(Beat lastSelected) => HeldUntil(lastSelected).Last;

    /// <summary>
    /// The last beat a note may be held over: the plain rests as far as the next note of its voice. When there is no next note, or a repeat sign, ending
    /// or jump lies before it, only the rests of the note's own bar; <c>Stop</c> then says why, and is null when no rest beyond that bar was left out.
    /// </summary>
    private static (Beat Last, string? Stop) HeldUntil(Beat note)
    {
        var ownBar = note.Voice.Bar;
        var beat = note;
        var lastOfOwnBar = note;
        while (beat.NextBeat is { } next && IsPlainRest(next))
        {
            if (SignBetween(beat, next, ownBar.MasterBar) is { } sign)
            {
                return (lastOfOwnBar, sign);
            }

            beat = next;
            lastOfOwnBar = beat.Voice.Bar == ownBar ? beat : lastOfOwnBar;
        }

        var following = beat.NextBeat;
        bool isNote = following is not null && !following.IsEmpty && !following.Voice.IsEmpty;
        string? stop = isNote ? SignBetween(beat, following!, ownBar.MasterBar) : NoNote;
        if (stop is null)
        {
            return (beat, null);
        }

        return (lastOfOwnBar, beat == lastOfOwnBar ? null : stop);
    }

    /// <summary>The sign on the bar line between two neighbouring beats that the music does not simply go over; null when there is none.</summary>
    private static string? SignBetween(Beat before, Beat after, MasterBar noteBar)
    {
        if (before.Voice.Bar == after.Voice.Bar)
        {
            return null;
        }

        var left = before.Voice.Bar.MasterBar;
        var right = after.Voice.Bar.MasterBar;
        if (left.RepeatCount > 0 || right.IsRepeatStart)
        {
            return "repeat sign";
        }

        if (right.AlternateEndings != 0 && right.AlternateEndings != noteBar.AlternateEndings)
        {
            return "ending bracket";
        }

        bool hasJump = left.Directions?.Any(JoinBarsCommand.IsAtBarEnd) == true || right.Directions?.Any(direction => !JoinBarsCommand.IsAtBarEnd(direction)) == true;
        return hasJump ? "jump" : null;
    }

    protected override List<Span> Spans(List<Beat> beats, int total)
    {
        var score = beats[0].Voice.Bar.Staff.Track.Score;
        var selectedBeats = Items.Select(item => Selection.Find(score, item.Position)).OfType<Beat>().ToHashSet();
        var spans = new List<Span>();
        Beat? heldUntil = null;
        int start = 0;
        int filled = 0;
        foreach (var beat in beats)
        {
            int length = (int)Math.Round(beat.DisplayDuration);
            if (heldUntil is not null && IsPlainRest(beat))
            {
                // A rest with a text, chord name or lyrics keeps its place: the note goes on there as a tied piece.
                if (HeldRestMarks.HasMarks(beat))
                {
                    spans.Add(new Span(spans[^1].Source, start, length, GoesOn: true));
                }
                else
                {
                    spans[^1] = spans[^1] with { Length = spans[^1].Length + length };
                }

                filled++;
                heldUntil = beat == heldUntil ? null : heldUntil;
            }
            else
            {
                spans.Add(new Span(beat, start, length));
                heldUntil = beat.Notes.Count > 0 && selectedBeats.Contains(beat) ? HeldBy(beat) : null;
            }

            start += length;
        }

        if (filled == 0)
        {
            NothingToDo = "No selected note has a rest after it to fill.";
        }

        Note = string.Join(" ", cutShort.Select(entry => CutShortSentence(entry.Key, entry.Value)));

        return spans;
    }

    /// <summary>The last rest the selected note takes in, or null when it takes none; a note that was stopped early is remembered for the message.</summary>
    private Beat? HeldBy(Beat note)
    {
        var (last, stop) = HeldUntil(note);
        if (stop is not null)
        {
            if (!cutShort.TryGetValue(stop, out var barsOfStop))
            {
                barsOfStop = [];
                cutShort[stop] = barsOfStop;
            }

            barsOfStop.Add((int)note.Voice.Bar.Index);
        }

        return last == note ? null : last;
    }

    /// <summary>"Bar 30: …" or "Bars 1, 3, 5 and 2 more: …".</summary>
    private static string CutShortSentence(string sign, SortedSet<int> bars)
    {
        string named = string.Join(", ", bars.Take(MostBarsNamed).Select(bar => bar + 1));
        string more = bars.Count > MostBarsNamed ? $" and {bars.Count - MostBarsNamed} more" : "";
        string where = $"{(bars.Count == 1 ? "Bar" : "Bars")} {named}{more}";
        if (sign != NoNote)
        {
            return $"{where}: held to the {sign} only.";
        }

        string held = bars.Count == 1 ? "the note was held to the end of its bar" : "the notes were held to the end of their bars";
        return $"{where}: no note follows, so {held} only.";
    }

    internal static bool IsPlainRest(Beat beat) =>
        HasNothingToPlay(beat) && !beat.IsEmpty && !beat.Voice.IsEmpty && beat.TupletNumerator <= 1 && beat.TupletDenominator <= 1;

    /// <summary>No notes and no dead slap: a dead slap has no notes but is heard, so it counts like a note.</summary>
    internal static bool HasNothingToPlay(Beat beat) => beat.Notes.Count == 0 && !beat.DeadSlapped;
}
