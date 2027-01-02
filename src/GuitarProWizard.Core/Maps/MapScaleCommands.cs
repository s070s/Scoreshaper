using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Maps;

/// <summary>What the three scale commands share: they write or take off the scale's text and give the bars the key signature that fits, as one undo step.</summary>
public abstract class MapScaleCommand : IEditCommand
{
    protected const string NoScaleHere = "No scale starts here.";

    private MapTextEdit? texts;
    private MapScaleKeys? keys;

    public abstract string Description { get; }

    public EditResult Apply(Score score)
    {
        var map = SongMap.Read(score);
        string problem = ProblemIn(map);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        var marks = MapAnchor.Read(score, map.Ruler, MapScaleText.Parse);
        texts = new MapTextEdit(score);
        var bars = Change(marks, map.Ruler, texts);
        keys = new MapScaleKeys(score);
        bars = keys.Write(bars);
        return EditResult.Done(bars);
    }

    public void Undo(Score score)
    {
        keys?.Undo();
        texts?.Undo();
    }

    /// <summary>"" when the change can be made, else the sentence that says why not.</summary>
    private protected abstract string ProblemIn(SongMap map);

    /// <summary>Makes the change in the texts and returns the bars whose scale is another one now.</summary>
    private protected abstract IReadOnlyList<int> Change(List<MapMark<ScaleChoice>> marks, MapRuler ruler, MapTextEdit edit);

    private protected static string ProblemOf(MapRuler ruler, MapPlace place) => ruler.Holds(place) ? "" : "The song has no such place.";

    private protected static void TakeOffAt(List<MapMark<ScaleChoice>> marks, MapPlace place, MapTextEdit edit) =>
        marks.Where(mark => mark.Place == place).ToList().ForEach(mark => edit.TakeOff(mark.Beat, mark.Part));

    private protected static void PutAt(MapPlace place, ScaleChoice choice, MapRuler ruler, MapTextEdit edit) =>
        edit.Put(ruler, place, beat => MapScaleText.Format(choice, beat));
}

/// <summary>Starts a scale at a place; a scale that starts there already is replaced.</summary>
public sealed class SetMapScaleCommand(MapPlace place, ScaleChoice choice) : MapScaleCommand
{
    public override string Description => $"Set scale {MapKeySignature.RootName(choice)} {choice.Scale.Name}";

    private protected override string ProblemIn(SongMap map)
    {
        string problem = ProblemOf(map.Ruler, place);
        bool isThere = map.Scales.Any(scale => scale.Place == place && MapScaleText.Format(scale.Choice) == MapScaleText.Format(choice));
        return problem.Length == 0 && isThere ? "This scale starts here already." : problem;
    }

    private protected override IReadOnlyList<int> Change(List<MapMark<ScaleChoice>> marks, MapRuler ruler, MapTextEdit edit)
    {
        TakeOffAt(marks, place, edit);
        PutAt(place, choice, ruler, edit);
        return [place.Bar];
    }
}

/// <summary>Moves a scale to another place; a scale that starts there already is replaced.</summary>
public sealed class MoveMapScaleCommand(MapPlace from, MapPlace to) : MapScaleCommand
{
    public override string Description => "Move scale";

    private protected override string ProblemIn(SongMap map)
    {
        string problem = ProblemOf(map.Ruler, to);
        if (problem.Length == 0 && map.Scales.All(scale => scale.Place != from))
        {
            problem = NoScaleHere;
        }

        return problem.Length == 0 && from == to ? "The scale is at this place already." : problem;
    }

    private protected override IReadOnlyList<int> Change(List<MapMark<ScaleChoice>> marks, MapRuler ruler, MapTextEdit edit)
    {
        var choice = marks.First(mark => mark.Place == from).Value;
        TakeOffAt(marks, from, edit);
        TakeOffAt(marks, to, edit);
        PutAt(to, choice, ruler, edit);
        return [.. new[] { from.Bar, to.Bar }.Distinct().Order()];
    }
}

/// <summary>Takes a scale off, so the scale before it goes on.</summary>
public sealed class RemoveMapScaleCommand(MapPlace place) : MapScaleCommand
{
    public override string Description => "Delete scale";

    private protected override string ProblemIn(SongMap map) => map.Scales.Any(scale => scale.Place == place) ? "" : NoScaleHere;

    private protected override IReadOnlyList<int> Change(List<MapMark<ScaleChoice>> marks, MapRuler ruler, MapTextEdit edit)
    {
        TakeOffAt(marks, place, edit);
        return [place.Bar];
    }
}
