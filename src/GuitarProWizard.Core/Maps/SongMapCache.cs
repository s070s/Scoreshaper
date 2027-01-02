using System.Runtime.CompilerServices;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Core.Maps;

/// <summary>Keeps the map that was read from an open song until the song changes, so the lanes and the tools do not each read the song again.</summary>
public static class SongMapCache
{
    private sealed record Kept(int Revision, SongMap Map);

    private static readonly ConditionalWeakTable<EditHistory, Kept> maps = new();

    public static SongMap Of(EditHistory history, Score score)
    {
        if (maps.TryGetValue(history, out var kept) && kept.Revision == history.SongRevision)
        {
            return kept.Map;
        }

        var map = SongMap.Read(score);
        maps.AddOrUpdate(history, new Kept(history.SongRevision, map));
        return map;
    }
}
