using System.Runtime.CompilerServices;
using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The held drum hits of an opened song that do not go on from the last hit of their own drum: alphaTab links drums by their place in the chord, so the
/// start can be another drum, or a hit further back with the same drum struck between. No rule finds such a start again, so it is remembered here with
/// the two drums. When a command changes one of them, the tie is no longer the one of the file.
/// </summary>
internal static class OpenedDrumTies
{
    private static readonly ConditionalWeakTable<Note, OpenedTie> Table = [];

    public static void Remember(Note held, Note start) => Table.AddOrUpdate(held, new OpenedTie(start, start.PercussionArticulation, held.PercussionArticulation));

    /// <summary>The start the held hit had in the file, while the two are still tied and both still play their drum; else null.</summary>
    public static Note? StartOf(Note held)
    {
        bool isKnown = Table.TryGetValue(held, out var tie) && held.TieOrigin == tie.Start;
        return isKnown && held.PercussionArticulation == tie!.HeldDrum && tie.Start.PercussionArticulation == tie.StartDrum ? tie.Start : null;
    }

    private sealed record OpenedTie(Note Start, double StartDrum, double HeldDrum);
}
