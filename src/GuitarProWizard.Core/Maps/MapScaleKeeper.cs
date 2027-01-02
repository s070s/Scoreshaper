using AlphaTab.Model;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Maps;

/// <summary>Keeps the scales of the song when the track that carries their texts is taken out: the tracks that are left carry them instead.</summary>
internal sealed class MapScaleKeeper
{
    private readonly Score score;
    private readonly MapRuler ruler;
    private readonly IReadOnlyList<MapMark<ScaleChoice>> marks;
    private MapTextEdit? edit;

    /// <summary>Made while the track is still in the song.</summary>
    public MapScaleKeeper(Score score, Track track)
    {
        this.score = score;
        ruler = new MapRuler(score);
        marks = [.. MapAnchor.ReadTrack(track, ruler, MapScaleText.Parse).DistinctBy(mark => mark.Place)];
    }

    /// <summary>Called when the track is out of the song; returns the bars that got a text.</summary>
    public IReadOnlyList<int> PutBack()
    {
        edit = new MapTextEdit(score);
        if (marks.Count == 0)
        {
            return [];
        }

        var left = SongMap.Read(score).Scales.Select(scale => scale.Place).ToHashSet();
        var lost = marks.Where(mark => !left.Contains(mark.Place)).ToList();
        lost.ForEach(mark => edit.Put(ruler, mark.Place, beat => MapScaleText.Format(mark.Value, beat)));
        return [.. lost.Select(mark => mark.Place.Bar).Distinct().Order()];
    }

    public void Undo() => edit?.Undo();
}
