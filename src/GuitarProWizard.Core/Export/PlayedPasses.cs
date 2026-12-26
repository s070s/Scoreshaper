using AlphaTab.Midi;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;

namespace GuitarProWizard.Core.Export;

/// <summary>
/// The times the notes of a written bar are heard: each pass of the bar itself and of every bar that plays it by a "repeat the previous bar" sign. Those bars hold
/// no notes, so a step that looks for a note only at its own bar misses them.
/// </summary>
internal sealed class PlayedPasses(MidiTickLookup lookup)
{
    // Worked out once per staff, so a long song is not gone through for every note.
    private readonly Dictionary<Staff, ILookup<Bar, MasterBarTickLookup>> staves = [];

    public IEnumerable<MasterBarTickLookup> Of(Bar bar)
    {
        if (!staves.TryGetValue(bar.Staff, out var passes))
        {
            passes = lookup.MasterBars.ToLookup(pass => SimileWriter.PlayedBar(bar.Staff.Bars[(int)pass.MasterBar.Index]));
            staves[bar.Staff] = passes;
        }

        return passes[bar];
    }
}
