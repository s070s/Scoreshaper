using AlphaTab.Model;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>One row of the Remap Pitches dialog: a pitch found in the selection and the pitch it becomes (the same pitch: it stays).</summary>
public sealed record RemapRow(int From, int To);

/// <summary>
/// The Remap Pitches table as rows: one row per exact pitch found in the selection ("D2 becomes G2"), plus the rules the rows do not show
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

    /// <summary>The rows for the found pitches as the rules text says, and the text of the rules the rows do not show.</summary>
    public static (IReadOnlyList<RemapRow> Rows, string KeptText) Read(string rulesText, IReadOnlyList<int> found)
    {
        var rules = PitchRemap.TryParse(rulesText, out var table, out _) ? table.Rules : [];
        var rows = found.Select(pitch => new RemapRow(pitch, ExactTarget(rules, pitch) ?? ClassTarget(rules, pitch))).ToList();
        var kept = rules.Where(rule => rule.Kind != RemapRuleKind.ExactPitch || !found.Contains(rule.From)).ToList();
        return (rows, RulesText(kept));
    }

    /// <summary>The rules text of the rows and the kept rules: a row is written only when the kept rules alone would not give its pitch.</summary>
    public static string Write(IReadOnlyList<RemapRow> rows, string keptText)
    {
        var kept = PitchRemap.TryParse(keptText, out var table, out _) ? table.Rules : [];
        var written = rows.Where(row => row.To != (ExactTarget(kept, row.From) ?? ClassTarget(kept, row.From)))
            .Select(row => $"{NoteNames.ToName(row.From)}>{NoteNames.ToName(row.To)}");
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

    private static string RulesText(List<RemapRule> rules) =>
        rules.Count == 0 || !PitchRemap.TryParse(string.Join(", ", rules.Select(RuleText)), out var table, out _) ? "" : table.Text;

    private static string RuleText(RemapRule rule) => rule.Kind switch
    {
        RemapRuleKind.ExactPitch => $"{NoteNames.ToName(rule.From)}>{NoteNames.ToName(rule.To)}",
        RemapRuleKind.PitchClass => $"{KeyNames.PitchClassName(rule.From, false)}>{KeyNames.PitchClassName(rule.To, false)}",
        _ => PitchRemap.IntervalName(rule.From) + ">" + PitchRemap.IntervalName(rule.To),
    };
}
