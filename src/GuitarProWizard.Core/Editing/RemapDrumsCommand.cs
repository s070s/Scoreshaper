using AlphaTab.Model;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Remap pitches on drum notes: a selected drum hit becomes the drum its sound number has in the table's drum rules (Snare 38 > Kick 36 is
/// "drum 38>36"; see <see cref="PitchRemap.DrumTarget"/> for a table without them); rules for every octave and interval rules do not touch drums. A hit whose new drum the track's kit lacks, or that would give its
/// beat the same drum twice, stays and is named.
/// </summary>
public sealed class RemapDrumsCommand(IReadOnlyList<SelectedItem> items, PitchRemap table) : IEditCommand
{
    private const int MostNamed = 5;

    private readonly List<(Note Note, double OldIndex)> changed = [];

    public string Description => "Remap drum sounds";

    /// <summary>The drum sounds of the selected notes on drum staves, lowest first, each once.</summary>
    public static IReadOnlyList<int> FoundSounds(Score score, IReadOnlyList<SelectedItem> items) =>
        [.. DrumNotes(score, items).SelectMany(entry => entry.Value).Select(MusicReader.SoundingPitch).Distinct().Order()];

    public EditResult Apply(Score score)
    {
        changed.Clear();
        var (planned, skipped) = Plan(score);
        foreach (var (note, index) in planned)
        {
            changed.Add((note, note.PercussionArticulation));
            note.PercussionArticulation = index;
        }

        if (changed.Count == 0)
        {
            return EditResult.Refused(skipped.Count == 0 ? "No selected drum hit changes with this table." : SkippedSentence(skipped));
        }

        var bars = changed.Select(entry => (int)entry.Note.Beat.Voice.Bar.Index).Distinct().Order().ToList();
        return EditResult.Done(bars) with { Message = skipped.Count == 0 ? "" : SkippedSentence(skipped) };
    }

    /// <summary>What a run would do, without changing the song: how many drum hits change and the sentence about those that stay ("" when none).</summary>
    public (int Changing, string Skipped) Preview(Score score)
    {
        var (planned, skipped) = Plan(score);
        return (planned.Count, skipped.Count == 0 ? "" : SkippedSentence(skipped));
    }

    /// <summary>The kit place each changing drum hit gets, and the hits that stay.</summary>
    private (List<(Note Note, int Index)> Planned, List<string> Skipped) Plan(Score score)
    {
        var changes = new List<(Note Note, int Index)>();
        var skipped = new List<string>();
        bool drumsAlone = RemapRows.FoundPitches(score, items).Count == 0;
        foreach (var (beat, notes) in DrumNotes(score, items))
        {
            var staff = beat.Voice.Bar.Staff;
            var planned = notes.Select(note => (Note: note, Sound: table.DrumTarget(MusicReader.SoundingPitch(note), drumsAlone) ?? MusicReader.SoundingPitch(note))).ToList();
            var after = beat.Notes.Select(note => planned.FirstOrDefault(plan => plan.Note == note) is { Note: not null } plan ? plan.Sound : MusicReader.SoundingPitch(note)).ToList();
            bool isTwice = after.Distinct().Count() < after.Count;
            foreach (var (note, sound) in planned.Where(plan => plan.Sound != MusicReader.SoundingPitch(plan.Note)))
            {
                int index = DrumKit.IndexOf(staff, sound);
                if (isTwice || index < 0)
                {
                    skipped.Add($"bar {beat.Voice.Bar.Index + 1} ({DrumKit.NameOf(MusicReader.SoundingPitch(note))})");
                    continue;
                }

                changes.Add((note, index));
            }
        }

        return (changes, skipped);
    }

    public void Undo(Score score)
    {
        foreach (var (note, oldIndex) in changed)
        {
            note.PercussionArticulation = oldIndex;
        }
    }

    private static string SkippedSentence(List<string> skipped)
    {
        string more = skipped.Count > MostNamed ? $" and {skipped.Count - MostNamed} more" : "";
        return $"Skipped {skipped.Count} drum {(skipped.Count == 1 ? "hit" : "hits")}: {string.Join(", ", skipped.Take(MostNamed))}{more}. "
            + "The track's kit has no such drum, or the beat would have the same drum twice: choose another drum.";
    }

    private static IEnumerable<KeyValuePair<Beat, List<Note>>> DrumNotes(Score score, IReadOnlyList<SelectedItem> items)
    {
        var notesByBeat = new Dictionary<Beat, List<Note>>();
        return MovePlanner.CollectNotes(score, items, notesByBeat).Length > 0 ? [] : notesByBeat.Where(entry => entry.Key.Voice.Bar.Staff.IsPercussion);
    }
}
