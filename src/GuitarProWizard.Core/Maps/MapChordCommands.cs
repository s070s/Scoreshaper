using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Maps;

/// <summary>What the three chord commands of the map share: they write the chord names printed above the notes, as one undo step.</summary>
public abstract class MapChordCommand : IEditCommand
{
    private protected const string NoChordHere = "No chord starts here.";

    private MapChordEdit? edit;

    public abstract string Description { get; }

    public EditResult Apply(Score score)
    {
        var ruler = new MapRuler(score);
        var marks = MapChordNames.Read(score, ruler);
        string problem = ProblemIn(marks, ruler);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        edit = new MapChordEdit(score, ruler, marks);
        return EditResult.Done(Change(edit));
    }

    public void Undo(Score score) => edit?.Undo();

    /// <summary>"" when the change can be made, else the sentence that says why not.</summary>
    private protected abstract string ProblemIn(List<ChordMark> marks, MapRuler ruler);

    /// <summary>Makes the change and returns its bars.</summary>
    private protected abstract IReadOnlyList<int> Change(MapChordEdit change);

    private protected static string ProblemOf(MapRuler ruler, MapPlace place) => ruler.Holds(place) ? "" : "The song has no such place.";
}

/// <summary>
/// Starts a chord at a place, by its name ("Am7"). Every track that shows the old name there gets the new one; when none does, the first track that has a beat
/// there gets it.
/// </summary>
public sealed class SetMapChordCommand(MapPlace place, string typedName) : MapChordCommand
{
    private readonly string name = ChordName.Normalised(typedName);

    public override string Description => $"Set chord {name}";

    private protected override string ProblemIn(List<ChordMark> marks, MapRuler ruler)
    {
        string problem = ProblemOf(ruler, place);
        if (problem.Length == 0 && (BarChords.Parse(name) is null || ChordName.Problem(name).Length > 0))
        {
            problem = $"{name} is not a chord: type a name such as Am7, F#m or C/E.";
        }

        bool isThere = marks.FirstOrDefault(mark => mark.Place == place)?.Name == name;
        return problem.Length == 0 && isThere ? "This chord starts here already." : problem;
    }

    private protected override IReadOnlyList<int> Change(MapChordEdit change)
    {
        change.Put(place, name);
        return [place.Bar];
    }
}

/// <summary>Moves a chord to another place; a chord that starts there already is replaced.</summary>
public sealed class MoveMapChordCommand(MapPlace from, MapPlace to) : MapChordCommand
{
    public override string Description => "Move chord";

    private protected override string ProblemIn(List<ChordMark> marks, MapRuler ruler)
    {
        string problem = ProblemOf(ruler, to);
        if (problem.Length == 0 && marks.All(mark => mark.Place != from))
        {
            problem = NoChordHere;
        }

        return problem.Length == 0 && from == to ? "The chord is at this place already." : problem;
    }

    private protected override IReadOnlyList<int> Change(MapChordEdit change)
    {
        string name = change.TakeOff(from);
        change.Put(to, name);
        return [.. new[] { from.Bar, to.Bar }.Distinct().Order()];
    }
}

/// <summary>Takes a chord off every track that shows it, with its chord box.</summary>
public sealed class RemoveMapChordCommand(MapPlace place) : MapChordCommand
{
    public override string Description => "Delete chord";

    private protected override string ProblemIn(List<ChordMark> marks, MapRuler ruler) => marks.Any(mark => mark.Place == place) ? "" : NoChordHere;

    private protected override IReadOnlyList<int> Change(MapChordEdit change)
    {
        change.TakeOff(place);
        return [place.Bar];
    }
}

/// <summary>Writes chord names above the beats and takes them off, and gives the song back as it was.</summary>
internal sealed class MapChordEdit(Score score, MapRuler ruler, List<ChordMark> marks)
{
    private readonly MapTextEdit texts = new(score);
    private readonly List<(Beat Beat, string? ChordId)> before = [];
    private readonly List<(Staff Staff, string Id)> addedChords = [];

    /// <summary>Takes the chord of the map at this place off every beat and text that says it, and returns its name.</summary>
    public string TakeOff(MapPlace place)
    {
        var (name, here) = ChordAt(place);
        foreach (var mark in here)
        {
            if (mark.TextPart is { } part)
            {
                texts.TakeOff(mark.Beat, part);
                continue;
            }

            SetId(mark.Beat, null);
        }

        return name;
    }

    /// <summary>The chord at this place has this name from now on.</summary>
    public void Put(MapPlace place, string name)
    {
        var (_, here) = ChordAt(place);
        var printed = here.Where(mark => mark.TextPart is null && !string.IsNullOrEmpty(mark.Beat.ChordId)).ToList();
        foreach (var mark in here.Where(mark => mark.TextPart is not null))
        {
            texts.TakeOff(mark.Beat, mark.TextPart!);
        }

        // The names there get the new one.
        if (printed.Count > 0)
        {
            printed.ForEach(mark => Write(mark.Beat, name));
            return;
        }

        // A chord name belongs above notes with a pitch: a drum track gets it only when nothing else has a beat in the bar.
        var (beat, beatNumber) = texts.AnchorAt(ruler, place, beat => !beat.Voice.Bar.Staff.IsPercussion);
        if (beatNumber is { } number)
        {
            texts.Add(beat, MapChordNames.TextOf(name, number));
            return;
        }

        Write(beat, name);
    }

    public void Undo()
    {
        for (int index = before.Count - 1; index >= 0; index--)
        {
            before[index].Beat.ChordId = before[index].ChordId;
        }

        addedChords.ForEach(added => added.Staff.Chords!.Delete(added.Id));
        texts.Undo();
    }

    /// <summary>The chord of the map at this place and all marks that say it: another name of another track at the same place is not the map's and stays.</summary>
    private (string Name, List<ChordMark> Marks) ChordAt(MapPlace place)
    {
        string name = marks.FirstOrDefault(mark => mark.Place == place)?.Name ?? "";
        return (name, [.. marks.Where(mark => mark.Place == place && mark.Name == name)]);
    }

    private void Write(Beat beat, string name) => SetId(beat, ChordNaming.IdFor(beat, name, addedChords));

    private void SetId(Beat beat, string? chordId)
    {
        before.Add((beat, beat.ChordId));
        beat.ChordId = chordId;
    }
}
