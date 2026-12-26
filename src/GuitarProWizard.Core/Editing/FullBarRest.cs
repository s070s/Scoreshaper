using AlphaTab.Model;
using GuitarProWizard.Core.Building;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// A whole-bar rest is written as a whole rest in every time signature, but with a note on it or a neighbour beside it alphaTab counts four beats.
/// Before a command writes on such a rest, the rest gets its real length: its own beat (with its text and marks) is the first rest of the bar,
/// the others follow it. An unused voice is not such a rest.
/// </summary>
internal sealed class FullBarRest
{
    private readonly Beat rest;
    private readonly Duration duration;
    private readonly double dots;
    private readonly List<Beat> added = [];

    private FullBarRest(Beat rest)
    {
        this.rest = rest;
        duration = rest.Duration;
        dots = rest.Dots;
    }

    /// <summary>A whole-bar rest whose written length is not the length of its bar.</summary>
    public static bool IsNeeded(Beat beat)
    {
        // The stand-in of empty space that an entry is still to make is in no voice yet, and is no whole-bar rest.
        if (beat.Voice is null)
        {
            return false;
        }

        var masterBar = beat.Voice.Bar.MasterBar;
        return beat.IsFullBarRest && !beat.IsEmpty && !masterBar.IsAnacrusis
            && RhythmCommand.Ticks(beat.Duration, (int)beat.Dots) != (int)BarRules.LengthOf(masterBar);
    }

    /// <summary>The length the rest's own beat gets.</summary>
    public static (Duration Duration, int Dots) FirstPiece(Beat beat)
    {
        var piece = BeatChunker.RestPieces((int)BarRules.LengthOf(beat.Voice.Bar.MasterBar))[0];
        return (piece.Duration, piece.Dots);
    }

    /// <summary>Writes the rest with its real length; null when it has it already.</summary>
    public static FullBarRest? Write(Beat beat, IdSource ids)
    {
        if (!IsNeeded(beat))
        {
            return null;
        }

        var written = new FullBarRest(beat);
        var pieces = BeatChunker.RestPieces((int)BarRules.LengthOf(beat.Voice.Bar.MasterBar));
        beat.Duration = pieces[0].Duration;
        beat.Dots = pieces[0].Dots;
        int at = (int)beat.Index + 1;
        foreach (var piece in pieces.Skip(1))
        {
            RhythmCommand.InsertRest(beat.Voice, at, piece.Duration, piece.Dots, ids, beat.Dynamics);
            written.added.Add(beat.Voice.Beats[at++]);
        }

        return written;
    }

    public void Undo()
    {
        added.ForEach(beat => rest.Voice.Beats.Remove(beat));
        RhythmCommand.Renumber(rest.Voice, 0);
        rest.Duration = duration;
        rest.Dots = dots;
    }
}

/// <summary>The first step of a note entry on a whole-bar rest: the rest gets its real length (<see cref="FullBarRest"/>).</summary>
public sealed class WriteFullBarRestCommand(BeatPosition position) : IEditCommand
{
    private FullBarRest? written;
    private Bar? bar;

    public string Description => "Write the rest of the bar";

    public EditResult Apply(Score score)
    {
        var beat = Selection.Find(score, position);
        if (beat is null)
        {
            return EditResult.Refused("There is no such beat in this song.");
        }

        bar = beat.Voice.Bar;
        written = FullBarRest.Write(beat, new IdSource(score));
        BarRules.Finish([bar]);
        NoteCommand.RefreshBars([bar]);
        return EditResult.Done([(int)bar.Index]);
    }

    public void Undo(Score score)
    {
        written?.Undo();
        BarRules.Finish([bar!]);
        NoteCommand.RefreshBars([bar!]);
    }
}
