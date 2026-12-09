using System.Reflection;
using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Copies of the beats a command will change, taken before the change. Restore puts the copies back in their voices
/// and positions. Only those beats are kept, so the undo history needs no limit. It is for changes inside a beat
/// (notes, duration); a command that adds or removes beats keeps its own record of that.
/// </summary>
public sealed class BeatSnapshot
{
    // alphaTab 1.8.4 has no public Beat.Clone; its own copy code (used by its beat finishing) is an internal class.
    private const string BeatClonerType = "AlphaTab.Generated.Model.BeatCloner, AlphaTab";

    private static readonly MethodInfo CloneMethod = FindCloneMethod();

    private readonly List<(Voice Voice, int Index, double Id, double[] NoteIds, Beat Copy)> saved = [];

    private BeatSnapshot()
    {
    }

    /// <summary>The bars the saved beats belong to, each once.</summary>
    public IReadOnlyList<Bar> Bars => saved.Select(entry => entry.Voice.Bar).Distinct().ToList();

    /// <summary>The 0-based indexes of <see cref="Bars"/>.</summary>
    public IReadOnlyList<int> BarIndexes => Bars.Select(bar => (int)bar.Index).ToList();

    /// <summary>Copies the beats; each must be in a voice of the song.</summary>
    public static BeatSnapshot Take(IEnumerable<Beat> beats)
    {
        var snapshot = new BeatSnapshot();
        foreach (var beat in beats)
        {
            snapshot.saved.Add((beat.Voice, (int)beat.Index, beat.Id, beat.Notes.Select(note => note.Id).ToArray(), Copy(beat)));
        }

        return snapshot;
    }

    /// <summary>Puts a copy of every saved beat back where it was. The bars need BarRules.Finish afterwards.</summary>
    public void Restore()
    {
        foreach (var (voice, index, id, noteIds, copy) in saved)
        {
            // A new copy each time, so the snapshot can restore again after the command ran again.
            var beat = Copy(copy);
            beat.Voice = voice;
            beat.Index = index;
            // The saved file numbers beats and notes by id, so the old ids keep the file the same.
            beat.Id = id;
            for (int noteIndex = 0; noteIndex < noteIds.Length; noteIndex++)
            {
                beat.Notes[noteIndex].Id = noteIds[noteIndex];
            }

            voice.Beats[index] = beat;
        }
    }

    /// <summary>A detached copy of the beat; the copy's notes carry the same per-note MIDI values (<see cref="NotePerformances"/>).</summary>
    internal static Beat Copy(Beat beat)
    {
        var copy = (Beat)CloneMethod.Invoke(null, [beat])!;
        NotePerformances.CopyAll(beat, copy);
        return copy;
    }

    private static MethodInfo FindCloneMethod()
    {
        var method = Type.GetType(BeatClonerType)?.GetMethod("Clone", BindingFlags.Public | BindingFlags.Static);
        return method ?? throw new InvalidOperationException("alphaTab's beat copy was not found; the editor needs alphaTab 1.8.4.");
    }
}
