using AlphaTab.Model;

namespace GuitarProWizard.Core.Music;

/// <summary>
/// Track rule (spec 7.1): empty or "All" = all tracks; families (Guitars, Bass, Drums, Keys, Vocals, Strings,
/// Winds, Synth, Other); track numbers "#1", "#2-4" (1-based); name text in quotes "Lead" (contains, any case);
/// combined with commas. OWNER: module C.
/// </summary>
public sealed class TrackRule
{
    public bool IsAll { get; private set; }

    public static bool TryParse(string? text, out TrackRule rule, out string error)
    {
        throw new NotImplementedException();
    }

    /// <summary>Parses or throws FormatException with a clear message.</summary>
    public static TrackRule Parse(string? text)
    {
        if (!TryParse(text, out var rule, out string error))
        {
            throw new FormatException(error);
        }

        return rule;
    }

    public bool Matches(Track track)
    {
        throw new NotImplementedException();
    }

    /// <summary>0-based indexes of matching tracks, in score order.</summary>
    public IReadOnlyList<int> Select(Score score)
    {
        var indexes = new List<int>();
        for (int index = 0; index < score.Tracks.Count; index++)
        {
            if (Matches(score.Tracks[index]))
            {
                indexes.Add(index);
            }
        }

        return indexes;
    }
}
