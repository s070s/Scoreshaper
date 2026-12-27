using AlphaTab.Model;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Tracks;

/// <summary>
/// Reorder: tracks whose family is in the family order come first, in that family order; all other tracks keep
/// their order after them. It works on every track and ignores the Tracks rule (the row shows no Tracks box).
/// </summary>
internal sealed class ReorderOperation : ITrackOperation
{
    private const char FamilySeparator = ',';

    public string Validate(TrackOperationSettings settings)
    {
        _ = TryParseFamilyOrder(settings.FamilyOrder, out _, out string error);
        return error;
    }

    public void Apply(Score score, TrackOperationSettings settings, List<string> warnings)
    {
        _ = TryParseFamilyOrder(settings.FamilyOrder, out var familyOrder, out _);
        var selected = Enumerable.Range(0, score.Tracks.Count).ToHashSet();
        var placed = new HashSet<int>();
        var tracks = new List<Track>();
        foreach (var family in familyOrder)
        {
            AddFamilyTracks(score, family, selected, placed, tracks);
        }

        for (int index = 0; index < score.Tracks.Count; index++)
        {
            if (!placed.Contains(index))
            {
                tracks.Add(score.Tracks[index]);
            }
        }

        TrackListEditor.SetTracks(score, tracks, settings.Kind);
    }

    private static void AddFamilyTracks(
        Score score, InstrumentFamily family, HashSet<int> selected, HashSet<int> placed, List<Track> tracks)
    {
        for (int index = 0; index < score.Tracks.Count; index++)
        {
            var track = score.Tracks[index];
            bool belongs = selected.Contains(index) && SongFamilies.Of(track) == family;
            if (belongs && placed.Add(index))
            {
                tracks.Add(track);
            }
        }
    }

    private static bool TryParseFamilyOrder(string text, out List<InstrumentFamily> families, out string error)
    {
        families = [];
        error = "";
        if (string.IsNullOrWhiteSpace(text))
        {
            error = $"Enter a family order, for example: Vocals, Guitars, Keys, Bass, Drums.";
            return false;
        }

        foreach (string part in text.Split(FamilySeparator))
        {
            if (string.IsNullOrWhiteSpace(part))
            {
                error = TrackRule.EmptyPartProblem;
                return false;
            }

            if (!InstrumentFamilies.TryParse(part, out var family))
            {
                error = $"\"{part.Trim()}\" is not a family. Use: {InstrumentFamilies.NameList()}.";
                return false;
            }

            families.Add(family);
        }

        return true;
    }
}
