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
        var (planned, _, skipped) = Plan(score);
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
        var (_, hits, skipped) = Plan(score);
        return (hits, skipped.Count == 0 ? "" : SkippedSentence(skipped));
    }

    /// <summary>A held drum hit (all the parts of its tie) and the sound it is to get.</summary>
    private sealed record Hit(List<Note> Parts, int Sound)
    {
        public bool Changes => Sound != MusicReader.SoundingPitch(Parts[0]);
    }

    /// <summary>The kit place each part of a changing drum hit gets, how many hits change, and the hits that stay.</summary>
    private (List<(Note Note, int Index)> Planned, int Hits, List<string> Skipped) Plan(Score score)
    {
        bool drumsAlone = RemapRows.FoundPitches(score, items).Count == 0;
        var changing = DrumNotes(score, items).SelectMany(entry => entry.Value).Select(DrumVariantCommand.PartsOf).DistinctBy(parts => parts[0])
            .Select(parts => new Hit(parts, table.DrumTarget(MusicReader.SoundingPitch(parts[0]), drumsAlone) ?? MusicReader.SoundingPitch(parts[0])))
            .Where(hit => hit.Changes).ToList();
        var skipped = new List<string>();
        // A hit that stays can leave another one without room, so the check runs until every hit left fits.
        while (FirstMisfit(changing) is { } misfit)
        {
            changing.Remove(misfit.Hit);
            skipped.Add($"bar {misfit.Bar} ({DrumKit.NameOf(MusicReader.SoundingPitch(misfit.Hit.Parts[0]))})");
        }

        var planned = changing.SelectMany(hit => hit.Parts.Select(part => (part, DrumKit.IndexOf(part.Beat.Voice.Bar.Staff, hit.Sound)))).ToList();
        return (planned, changing.Count, skipped);
    }

    /// <summary>The first hit whose new drum the kit lacks or a beat of it would then have twice, with that beat's bar; null when all fit.</summary>
    private static (Hit Hit, int Bar)? FirstMisfit(List<Hit> changing)
    {
        var newSounds = changing.SelectMany(hit => hit.Parts.Select(part => (part, hit.Sound))).ToDictionary(entry => entry.part, entry => entry.Sound);
        foreach (var hit in changing)
        {
            foreach (var part in hit.Parts)
            {
                int bar = (int)part.Beat.Voice.Bar.Index + 1;
                int count = part.Beat.Notes.Count(other => (newSounds.TryGetValue(other, out int sound) ? sound : MusicReader.SoundingPitch(other)) == hit.Sound);
                if (count > 1 || DrumKit.IndexOf(part.Beat.Voice.Bar.Staff, hit.Sound) < 0)
                {
                    return (hit, bar);
                }
            }
        }

        return null;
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
