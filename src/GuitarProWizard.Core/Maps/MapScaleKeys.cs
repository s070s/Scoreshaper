using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Maps;

/// <summary>
/// Gives the bars in which the scale changed the key signature that fits it. A change inside a bar counts from the start of that bar, and of several changes
/// in one bar the last one counts. Without a scale of its own the bar follows the scale before, or the bar before when there is none. The signature goes up
/// to the next scale, or to the next key signature that is another one already.
/// </summary>
internal sealed class MapScaleKeys(Score score)
{
    private readonly List<KeySignatureCommand> written = [];

    /// <summary>Returns every bar that changed: the given ones and those that got another signature.</summary>
    public IReadOnlyList<int> Write(IReadOnlyList<int> bars)
    {
        var map = SongMap.Read(score);
        var changed = new SortedSet<int>(bars);
        foreach (int bar in bars)
        {
            if (KeyOf(map, bar) is not { } key)
            {
                continue;
            }

            var nextScale = map.Scales.FirstOrDefault(scale => scale.Place.Bar > bar);
            var command = new KeySignatureCommand(bar, new MusicalKey(KeyNames.ClassOfSignature(key.Signature), key.Signature), key.IsMinor) { EndBar = nextScale?.Place.Bar };
            var result = command.Apply(score);
            if (result.Success)
            {
                written.Add(command);
                changed.UnionWith(result.ChangedBars);
            }
        }

        return [.. changed];
    }

    public void Undo()
    {
        for (int index = written.Count - 1; index >= 0; index--)
        {
            written[index].Undo(score);
        }
    }

    private (int Signature, bool IsMinor)? KeyOf(SongMap map, int bar)
    {
        if (map.ScaleAt(new MapPlace(bar, int.MaxValue)) is { } scale)
        {
            return (MapKeySignature.For(scale.Choice), MapKeySignature.IsMinor(scale.Choice));
        }

        if (bar == 0)
        {
            return null;
        }

        var before = score.MasterBars[bar - 1];
        return ((int)before.KeySignature, before.KeySignatureType == KeySignatureType.Minor);
    }
}
