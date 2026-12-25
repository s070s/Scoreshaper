using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// What belongs to a whole beat and goes along when its notes join another beat (Merge voices into chords): text, chord name, lyrics and the techniques.
/// Each mark is carried by itself, so the marks the other beat has stay.
/// </summary>
internal static class JoinedBeatMarks
{
    /// <summary>One mark: its value on a beat (null when the beat does not have it), and how it is given to another beat.</summary>
    private sealed record Mark(Func<Beat, object?> ValueOn, Action<Beat, Beat> Copy);

    private static readonly Mark[] Marks =
    [
        new(beat => string.IsNullOrEmpty(beat.Text) ? null : beat.Text, (from, to) => to.Text = from.Text),
        new(beat => string.IsNullOrEmpty(beat.ChordId) ? null : beat.ChordId, (from, to) => to.ChordId = from.ChordId),
        new(LyricsOf, (from, to) => to.Lyrics = [.. from.Lyrics!]),
        new(
            beat => beat.TremoloPicking is { } picking ? (picking.Marks, picking.Style) : null,
            (from, to) => to.TremoloPicking = new TremoloPickingEffect { Marks = from.TremoloPicking!.Marks, Style = from.TremoloPicking.Style }),
        new(WhammyOf, CopyWhammy),
        new(beat => Unless(beat.Vibrato, VibratoType.None), (from, to) => to.Vibrato = from.Vibrato),
        new(
            beat => beat.BrushType == BrushType.None ? null : (beat.BrushType, beat.BrushDuration),
            (from, to) => (to.BrushType, to.BrushDuration) = (from.BrushType, from.BrushDuration)),
        new(beat => Unless(beat.PickStroke, PickStroke.None), (from, to) => to.PickStroke = from.PickStroke),
        // Tap, slap and pop are one mark: the way the beat is struck.
        new(
            beat => Unless((beat.Tap, beat.Slap, beat.Pop), (false, false, false)),
            (from, to) => (to.Tap, to.Slap, to.Pop) = (from.Tap, from.Slap, from.Pop)),
        new(beat => Unless(beat.Fade, FadeType.None), (from, to) => to.Fade = from.Fade),
        new(beat => Unless(beat.Crescendo, CrescendoType.None), (from, to) => to.Crescendo = from.Crescendo),
        new(beat => Unless(beat.Golpe, GolpeType.None), (from, to) => to.Golpe = from.Golpe),
        new(beat => Unless(beat.Rasgueado, Rasgueado.None), (from, to) => to.Rasgueado = from.Rasgueado),
        new(beat => Unless(beat.WahPedal, WahPedal.None), (from, to) => to.WahPedal = from.WahPedal),
        new(
            beat => beat.BarreShape == BarreShape.None ? null : (beat.BarreShape, beat.BarreFret),
            (from, to) => (to.BarreShape, to.BarreFret) = (from.BarreShape, from.BarreFret)),
        new(beat => Unless(beat.Slashed, false), (from, to) => to.Slashed = from.Slashed),
        new(beat => Unless(beat.DeadSlapped, false), (from, to) => to.DeadSlapped = from.DeadSlapped),
    ];

    /// <summary>Both beats have a mark, and not the same one: joining them would lose one.</summary>
    public static bool Differ(Beat from, Beat to) =>
        Marks.Any(mark => mark.ValueOn(from) is { } value && mark.ValueOn(to) is { } other && !value.Equals(other));

    /// <summary>Gives the beat every mark of the other one that it does not have itself.</summary>
    public static void Give(Beat from, Beat to)
    {
        foreach (var mark in Marks.Where(mark => mark.ValueOn(from) is not null && mark.ValueOn(to) is null))
        {
            mark.Copy(from, to);
        }
    }

    private static object? Unless<T>(T value, T none)
        where T : notnull => value.Equals(none) ? null : value;

    private static string? LyricsOf(Beat beat) =>
        beat.Lyrics is { } lines && lines.Any(line => line.Length > 0) ? string.Join("\n", lines) : null;

    private static string? WhammyOf(Beat beat)
    {
        if (beat.WhammyBarType == WhammyType.None)
        {
            return null;
        }

        var points = beat.WhammyBarPoints?.Select(point => $"{point.Offset}:{point.Value}") ?? [];
        return $"{beat.WhammyBarType} {beat.WhammyStyle} {string.Join(",", points)}";
    }

    private static void CopyWhammy(Beat from, Beat to)
    {
        to.WhammyBarType = from.WhammyBarType;
        to.WhammyStyle = from.WhammyStyle;
        to.WhammyBarPoints = from.WhammyBarPoints?.Select(point => new BendPoint(point.Offset, point.Value)).ToList();
    }
}
