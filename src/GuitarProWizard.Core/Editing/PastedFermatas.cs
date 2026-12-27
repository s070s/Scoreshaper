using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The hold signs a paste brings along. A fermata belongs to a time in a bar and shows on every track there, so it is written the way the Fermata
/// tool writes it, where the bar pasted into has none at that time.
/// </summary>
internal sealed class PastedFermatas
{
    private readonly List<(int MasterBar, double Offset)> added = [];

    /// <summary>Writes the fermatas of the pasted beats, after the bars were finished; returns the bars that got one.</summary>
    public List<int> Place(Score score, Dictionary<Beat, ClipBeat> written)
    {
        foreach (var (beat, clip) in written)
        {
            // The later pieces of a cut beat would repeat the sign.
            if (clip.Fermata is not { } fermata || clip.IsHeldPiece || beat.GraceType != GraceType.None)
            {
                continue;
            }

            int masterBar = (int)beat.Voice.Bar.Index;
            double offset = beat.DisplayStart;
            if (!FermataCommand.FileCanKeep(offset) || FermataCommand.FermataAt(score.MasterBars[masterBar], offset) is not null)
            {
                continue;
            }

            FermataCommand.Set(score, masterBar, offset, new Fermata { Type = fermata.Type, Length = fermata.Length });
            added.Add((masterBar, offset));
        }

        var bars = AddedBars();
        FermataCommand.Refinish(score, bars);
        return bars;
    }

    /// <summary>Takes the fermatas off again, while the pasted beats still stand; the caller finishes the returned bars after its own undo.</summary>
    public List<int> Undo(Score score)
    {
        var bars = AddedBars();
        foreach (var (masterBar, offset) in added)
        {
            FermataCommand.Set(score, masterBar, offset, null);
        }

        added.Clear();
        return bars;
    }

    private List<int> AddedBars() => [.. added.Select(entry => entry.MasterBar).Distinct()];
}
