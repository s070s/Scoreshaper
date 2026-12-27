using AlphaTab.Model;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Remap pitches on drum notes: a selected drum hit becomes the drum its sound number has in the table's drum rules (Snare 38 > Kick 36 is
/// "drum 38>36"; see <see cref="PitchRemap.DrumTarget"/> for a table without them); rules for every octave and interval rules do not touch drums. A hit whose new drum the track's kit lacks, or whose new drum a hit of
/// another drum plays in its beat already, stays and is named. Hits of a drum that was doubled before move together and stay doubled.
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
        string sentence = skipped.Sentence();
        foreach (var (note, index) in planned)
        {
            changed.Add((note, note.PercussionArticulation));
            note.PercussionArticulation = index;
        }

        if (changed.Count == 0)
        {
            return EditResult.Refused(sentence.Length == 0 ? "No selected drum hit changes with this table." : sentence);
        }

        var bars = changed.Select(entry => (int)entry.Note.Beat.Voice.Bar.Index).Distinct().Order().ToList();
        return EditResult.Done(bars) with { Message = sentence };
    }

    /// <summary>What a run would do, without changing the song: how many drum hits change and the sentence about those that stay ("" when none).</summary>
    public (int Changing, string Skipped) Preview(Score score)
    {
        var (_, hits, skipped) = Plan(score);
        return (hits, skipped.Sentence());
    }

    /// <summary>A held drum hit (all the parts of its tie) and the sound it is to get.</summary>
    private sealed record Hit(List<Note> Parts, int Sound)
    {
        public bool Changes => Sound != MusicReader.SoundingPitch(Parts[0]);
    }

    /// <summary>The hits that stay, each as "bar 1 (Snare)", by their reason.</summary>
    private sealed record Skips(List<string> NoSuchDrum, List<string> InTheBeat)
    {
        /// <summary>One sentence per reason; "" when no hit stays.</summary>
        public string Sentence()
        {
            var sentences = new List<string>();
            if (NoSuchDrum.Count > 0)
            {
                sentences.Add($"Skipped {Count(NoSuchDrum)}: {Named(NoSuchDrum)}. The track's kit has no such drum: choose another drum.");
            }

            if (InTheBeat.Count > 0)
            {
                bool isOne = InTheBeat.Count == 1;
                string them = isOne ? "it" : "them";
                sentences.Add($"Skipped {Count(InTheBeat)}, because {(isOne ? "its" : "their")} new drum is played in the same beat already: {Named(InTheBeat)}. "
                    + $"If one hit is enough there, select {them} with Select by pitch and delete {them}.");
            }

            return string.Join(" ", sentences);
        }

        private static string Count(List<string> hits) => $"{hits.Count} drum {(hits.Count == 1 ? "hit" : "hits")}";

        private static string Named(List<string> hits)
        {
            string more = hits.Count > MostNamed ? $" and {hits.Count - MostNamed} more" : "";
            return string.Join(", ", hits.Take(MostNamed)) + more;
        }
    }

    private static string NameOf(Hit hit, Note part) => $"bar {part.Beat.Voice.Bar.Index + 1} ({DrumKit.NameOf(part.Beat.Voice.Bar.Staff, MusicReader.SoundingPitch(hit.Parts[0]))})";

    /// <summary>The kit place each part of a changing drum hit gets, how many hits change, and the hits that stay.</summary>
    private (List<(Note Note, int Index)> Planned, int Hits, Skips Skipped) Plan(Score score)
    {
        bool drumsAlone = RemapRows.FoundPitches(score, items).Count == 0;
        var changing = DrumNotes(score, items).SelectMany(entry => entry.Value).Select(DrumVariantCommand.PartsOf).DistinctBy(parts => parts[0])
            .Select(parts => new Hit(parts, table.DrumTarget(MusicReader.SoundingPitch(parts[0]), drumsAlone) ?? MusicReader.SoundingPitch(parts[0])))
            .Where(hit => hit.Changes).ToList();
        var lacking = changing.Where(hit => DrumKit.IndexOf(hit.Parts[0].Beat.Voice.Bar.Staff, hit.Sound) < 0).ToList();
        changing.RemoveAll(lacking.Contains);
        var skipped = new Skips([.. lacking.Select(hit => NameOf(hit, hit.Parts[0]))], []);
        // A hit that stays keeps its old drum, which can leave another one without room, so the check runs until every hit left fits.
        while (FirstCrowded(changing) is { } crowded)
        {
            var together = changing.Where(hit => AreTwins(hit, crowded.Hit)).ToList();
            changing.RemoveAll(together.Contains);
            skipped.InTheBeat.AddRange(together.Select(hit => NameOf(hit, crowded.Part)));
        }

        var planned = changing.SelectMany(hit => hit.Parts.Select(part => (part, DrumKit.IndexOf(part.Beat.Voice.Bar.Staff, hit.Sound)))).ToList();
        return (planned, changing.Count, skipped);
    }

    /// <summary>The first hit whose new drum a hit that played another drum before would play in the same beat too, with that beat's note; null when all fit.</summary>
    private static (Hit Hit, Note Part)? FirstCrowded(List<Hit> changing)
    {
        var newSounds = changing.SelectMany(hit => hit.Parts.Select(part => (part, hit.Sound))).ToDictionary(entry => entry.part, entry => entry.Sound);
        foreach (var hit in changing)
        {
            foreach (var part in hit.Parts)
            {
                int oldSound = MusicReader.SoundingPitch(part);
                bool isCrowded = part.Beat.Notes.Any(other => MusicReader.SoundingPitch(other) != oldSound
                    && (newSounds.TryGetValue(other, out int sound) ? sound : MusicReader.SoundingPitch(other)) == hit.Sound);
                if (isCrowded)
                {
                    return (hit, part);
                }
            }
        }

        return null;
    }

    /// <summary>True for two hits of one drum that share a beat (a drum written twice); a hit is its own twin.</summary>
    private static bool AreTwins(Hit first, Hit second) =>
        MusicReader.SoundingPitch(first.Parts[0]) == MusicReader.SoundingPitch(second.Parts[0])
            && first.Parts.Any(part => second.Parts.Any(other => other.Beat == part.Beat));

    public void Undo(Score score)
    {
        foreach (var (note, oldIndex) in changed)
        {
            note.PercussionArticulation = oldIndex;
        }
    }

    private static IEnumerable<KeyValuePair<Beat, List<Note>>> DrumNotes(Score score, IReadOnlyList<SelectedItem> items)
    {
        var notesByBeat = new Dictionary<Beat, List<Note>>();
        return MovePlanner.CollectNotes(score, items, notesByBeat).Length > 0 ? [] : notesByBeat.Where(entry => entry.Key.Voice.Bar.Staff.IsPercussion);
    }
}
