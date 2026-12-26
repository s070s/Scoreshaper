using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// What was chosen before a length change, so that the selection can follow the changed beats: a beat chosen as a whole stays a whole beat,
/// a beat of which single notes were chosen keeps exactly these notes, also in the new pieces the change cut off it.
/// </summary>
internal sealed class FollowedSelection
{
    private readonly Score score;
    // The chosen notes of each chosen beat by string (without strings: by pitch); null for a beat chosen as a whole.
    private readonly Dictionary<Beat, HashSet<int>?> chosen = [];
    // Every beat of the voices with something chosen: a beat that is not in it was made by the change.
    private readonly HashSet<Beat> beatsBefore = [];
    private readonly HashSet<Staff> staves = [];

    private FollowedSelection(Score score) => this.score = score;

    public static FollowedSelection Capture(Score score, Selection selection)
    {
        var followed = new FollowedSelection(score);
        foreach (var item in selection.Items)
        {
            followed.Hold(item);
        }

        return followed;
    }

    /// <summary>Selects the changed beats, and the pieces a chosen note was cut into.</summary>
    public void Select(Selection selection, IReadOnlyList<BeatPosition> changedPositions)
    {
        var items = new List<SelectedItem>();
        foreach (var position in changedPositions)
        {
            if (Selection.Find(score, position) is not { } beat)
            {
                continue;
            }

            var keys = KeysOf(beat);
            items.AddRange(ItemsOf(beat, keys));
            items.AddRange(TiedPieces(beat, keys));
        }

        selection.Restore(items.Distinct().ToList(), changedPositions[0]);
    }

    private void Hold(SelectedItem item)
    {
        if (Selection.Find(score, item.Position) is not { } beat)
        {
            return;
        }

        // Each staff is read once: reading it again for every item takes seconds for a whole song.
        var staff = beat.Voice.Bar.Staff;
        if (staves.Add(staff))
        {
            beatsBefore.UnionWith(staff.Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats));
        }

        if (item.NoteKey is not { } key)
        {
            chosen[beat] = null;
            return;
        }

        if (!chosen.TryGetValue(beat, out var keys))
        {
            keys = [];
            chosen[beat] = keys;
        }

        keys?.Add(key);
    }

    /// <summary>The chosen notes of the beat, or of the beat a new piece was cut off; null for a whole beat.</summary>
    private HashSet<int>? KeysOf(Beat beat)
    {
        var source = beat;
        while (source is not null && !beatsBefore.Contains(source))
        {
            source = source.PreviousBeat;
        }

        return source is not null && chosen.TryGetValue(source, out var keys) ? keys : null;
    }

    private static IEnumerable<SelectedItem> ItemsOf(Beat beat, HashSet<int>? keys)
    {
        var position = BeatPosition.Of(beat);
        var notes = keys is null ? [] : beat.Notes.Select(Selection.NoteKey).Where(keys.Contains).ToList();
        // None of the chosen notes is there any more (a rest): the whole beat stays chosen.
        return notes.Count == 0 ? [new SelectedItem(position, null)] : notes.Select(key => new SelectedItem(position, key));
    }

    /// <summary>The new beats tied on to a chosen note, as a cut at a bar line makes them.</summary>
    private IEnumerable<SelectedItem> TiedPieces(Beat beat, HashSet<int>? keys)
    {
        if (keys is null)
        {
            yield break;
        }

        for (var next = beat.NextBeat; next is not null && !beatsBefore.Contains(next) && next.Notes.Any(note => note.IsTieDestination); next = next.NextBeat)
        {
            foreach (var item in ItemsOf(next, keys))
            {
                yield return item;
            }
        }
    }
}
