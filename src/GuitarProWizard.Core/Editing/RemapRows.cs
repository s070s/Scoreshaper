using AlphaTab.Model;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>One row of the Remap pitches dialog: a pitch or drum found in the selection and what it becomes (the same number: it stays).</summary>
public sealed record RemapRow(int From, int To, bool IsDrum = false);

/// <summary>
/// The Remap pitches table as rows: one row per exact pitch and per drum found in the selection ("D2 becomes G2"), plus the rules the rows do not show
/// (rules for a note in every octave, interval rules and rules for pitches not in the selection), which are kept as they are. The rows are
/// written back as exact-pitch rules (D2>G2) in front of the kept rules, so a table saved in 2.1 still loads and means the same.
/// </summary>
public static class RemapRows
{
    /// <summary>The pitches of the selected notes on staves that are not drum staves, lowest first, each once.</summary>
    public static IReadOnlyList<int> FoundPitches(Score score, IReadOnlyList<SelectedItem> items)
    {
        var notesByBeat = new Dictionary<Beat, List<Note>>();
        if (MovePlanner.CollectNotes(score, items, notesByBeat).Length > 0)
        {
            return [];
        }

        return [.. notesByBeat.Where(entry => !entry.Key.Voice.Bar.Staff.IsPercussion)
            .SelectMany(entry => entry.Value).Select(note => (int)note.RealValue).Distinct().Order()];
    }

    /// <summary>
    /// The rows for the found pitches and then for the found drums, as the rules text says, and the text of the rules the rows do not show.
    /// A drum row reads exact rules only, as the run does.
    /// </summary>
    public static (IReadOnlyList<RemapRow> Rows, string KeptText) Read(string rulesText, IReadOnlyList<int> found, IReadOnlyList<int>? drums = null)
    {
        _ = PitchRemap.TryParse(rulesText, out var table, out _);
        drums ??= [];
        bool drumsAlone = found.Count == 0;
        var noteRows = found.Select(pitch => new RemapRow(pitch, ExactTarget(table.Rules, pitch) ?? ClassTarget(table.Rules, pitch)));
        var drumRows = drums.Select(sound => new RemapRow(sound, table.DrumTarget(sound, drumsAlone) ?? sound, true));
        // The exact rules of an old table on drums alone are shown by the drum rows, which write them back with the drum mark.
        var oldDrums = drumsAlone && !table.HasDrumRules ? drums : [];
        var kept = table.Rules.Where(rule => !IsShownByARow(rule, [.. found, .. oldDrums], drums)).ToList();
        return ([.. noteRows, .. drumRows], RulesText(kept));
    }

    private static bool IsShownByARow(RemapRule rule, IReadOnlyList<int> exact, IReadOnlyList<int> drums) => rule.Kind switch
    {
        RemapRuleKind.ExactPitch => exact.Contains(rule.From),
        RemapRuleKind.Drum => drums.Contains(rule.From),
        _ => false,
    };

    /// <summary>The rules text of the rows and the kept rules: a row is written only when the kept rules alone would not give its pitch.</summary>
    public static string Write(IReadOnlyList<RemapRow> rows, string keptText)
    {
        var kept = PitchRemap.TryParse(keptText, out var table, out _) ? table.Rules : [];
        var written = rows.Where(row => row.To != (row.IsDrum ? row.From : ExactTarget(kept, row.From) ?? ClassTarget(kept, row.From)))
            .Select(row => PitchRemap.NameOf(new RemapRule(row.IsDrum ? RemapRuleKind.Drum : RemapRuleKind.ExactPitch, row.From, row.To)));
        return string.Join(", ", written.Concat(keptText.Trim().Length == 0 ? [] : [keptText.Trim()]));
    }

    private static int? ExactTarget(IReadOnlyList<RemapRule> rules, int pitch) =>
        rules.FirstOrDefault(rule => rule.Kind == RemapRuleKind.ExactPitch && rule.From == pitch)?.To;

    private static int ClassTarget(IReadOnlyList<RemapRule> rules, int pitch)
    {
        int pitchClass = KeyNames.Modulo(pitch, MusicLimits.SemitonesPerOctave);
        var rule = rules.FirstOrDefault(rule => rule.Kind == RemapRuleKind.PitchClass && rule.From == pitchClass);
        return rule is null ? pitch : pitch - pitchClass + rule.To;
    }

    private static string RulesText(List<RemapRule> rules) => string.Join(", ", rules.Select(PitchRemap.NameOf));
}
