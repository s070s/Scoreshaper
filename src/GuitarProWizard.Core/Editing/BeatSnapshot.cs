using System.Reflection;
using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The saved values of the beats a command will change, taken before the change. Restore puts the same beat, note and
/// automation objects back in their places and gives them those values, because older undo steps still hold the objects.
/// Only those beats are kept (and the <see cref="NoteMarks"/> of the bars around them), so the undo history needs no limit. It is for changes inside a beat (notes, duration);
/// a command that adds or removes beats keeps its own record of that.
/// </summary>
public sealed class BeatSnapshot
{
    // alphaTab 1.8.4 has no public Beat.Clone; its own copy code (used by its beat finishing) is an internal class.
    private const string BeatClonerType = "AlphaTab.Generated.Model.BeatCloner, AlphaTab";

    private static readonly MethodInfo CloneMethod = FindCloneMethod();

    // What is not given back as a plain value: the places, ids and lists are put back by hand, a beat or note keeps its
    // own Style object, and TremoloSpeed and FadeIn are computed (TremoloPicking and Fade hold the real values).
    private static readonly PropertyInfo[] BeatValues = SettableProperties(
        typeof(Beat),
        nameof(Beat.Voice), nameof(Beat.Notes), nameof(Beat.Automations), nameof(Beat.Index), nameof(Beat.Id), nameof(Beat.Style), nameof(Beat.TremoloSpeed), nameof(Beat.FadeIn));

    private static readonly PropertyInfo[] NoteValues = SettableProperties(typeof(Note), nameof(Note.Beat), nameof(Note.Index), nameof(Note.Id), nameof(Note.Style));

    private static readonly PropertyInfo[] AutomationValues = SettableProperties(typeof(Automation));

    private readonly List<SavedBeat> saved = [];
    private NoteMarks? marks;

    private BeatSnapshot()
    {
    }

    /// <summary>The bars the saved beats belong to, each once.</summary>
    public IReadOnlyList<Bar> Bars => saved.Select(entry => entry.Voice.Bar).Distinct().ToList();

    /// <summary>The 0-based indexes of <see cref="Bars"/>.</summary>
    public IReadOnlyList<int> BarIndexes => Bars.Select(bar => (int)bar.Index).ToList();

    /// <summary>The length of the song's pickup bar when the beats were saved, before the change; null when there is none.</summary>
    public double? PickupTicks { get; private set; }

    /// <summary>What was odd about <see cref="Bars"/> when the beats were saved.</summary>
    public BarFaults Faults { get; private set; } = null!;

    /// <summary>Saves the beats; each must be in a voice of the song.</summary>
    public static BeatSnapshot Take(IEnumerable<Beat> beats)
    {
        var snapshot = new BeatSnapshot();
        foreach (var beat in beats)
        {
            snapshot.PickupTicks ??= BarRules.PickupLength(beat.Voice.Bar.Staff.Track.Score);
            var notes = beat.Notes.ToArray();
            var noteIds = notes.Select(note => note.Id).ToArray();
            var ties = notes.Select(note => (note.TieOrigin, note.TieDestination)).ToArray();
            var slurs = notes.Select(note => (note.SlurOrigin, note.SlurDestination)).ToArray();
            snapshot.saved.Add(new SavedBeat(beat.Voice, (int)beat.Index, beat.Id, beat, notes, noteIds, ties, slurs, beat.Automations.ToArray(), Copy(beat)));
        }

        snapshot.marks = NoteMarks.Take(snapshot.Bars);
        snapshot.Faults = BarFaults.Of(snapshot.Bars);
        return snapshot;
    }

    /// <summary>Puts every saved beat back where it was, with the values it had. The bars need BarRules.Finish afterwards.</summary>
    public void Restore()
    {
        foreach (var entry in saved)
        {
            // A new copy each time, so no list of values is shared with the snapshot and it can restore again.
            var values = Copy(entry.Values);
            var beat = entry.Beat;
            GiveValues(values, beat, BeatValues);
            beat.Voice = entry.Voice;
            beat.Index = entry.Index;
            // The saved file numbers beats and notes by id, so the old ids keep the file the same.
            beat.Id = entry.Id;
            RestoreNotes(entry, values);
            RestoreAutomations(entry, values);
            entry.Voice.Beats[entry.Index] = beat;
        }

        // After all beats: the copies have no links, and finishing cannot find again the start of a tie that reaches further back than one beat.
        saved.ForEach(RestoreTies);
        saved.ForEach(RestoreSlurs);
        marks?.Restore();
    }

    private static void RestoreTies(SavedBeat entry)
    {
        for (int index = 0; index < entry.Notes.Length; index++)
        {
            var note = entry.Notes[index];
            (note.TieOrigin, note.TieDestination) = entry.Ties[index];
            if (note.TieOrigin is not null)
            {
                note.TieOrigin.TieDestination = note;
            }

            if (note.TieDestination is not null)
            {
                note.TieDestination.TieOrigin = note;
            }
        }
    }

    /// <summary>A slur that ends or starts on a saved note is linked again, to the same notes as before (a song from MusicXML has such slurs).</summary>
    private static void RestoreSlurs(SavedBeat entry)
    {
        for (int index = 0; index < entry.Notes.Length; index++)
        {
            var note = entry.Notes[index];
            (note.SlurOrigin, note.SlurDestination) = entry.Slurs[index];
            if (note.SlurOrigin is not null)
            {
                note.IsSlurDestination = true;
                note.SlurOrigin.SlurDestination = note;
            }

            if (note.SlurDestination is not null)
            {
                note.SlurDestination.IsSlurDestination = true;
                note.SlurDestination.SlurOrigin = note;
            }
        }
    }

    /// <summary>A detached copy of the beat; the copy's notes carry the same per-note MIDI values (<see cref="NotePerformances"/>).</summary>
    internal static Beat Copy(Beat beat)
    {
        var copy = (Beat)CloneMethod.Invoke(null, [beat])!;
        NotePerformances.CopyAll(beat, copy);
        // alphaTab's copy keeps the flag "a slur ends here" but not the note it starts on, and such a note cannot be drawn.
        foreach (var note in copy.Notes)
        {
            note.IsSlurDestination = false;
        }

        for (int index = 0; index < copy.Notes.Count; index++)
        {
            NoteHeads.Copy(beat.Notes[index], copy.Notes[index]);
        }

        return copy;
    }

    private static void RestoreNotes(SavedBeat entry, Beat values)
    {
        var beat = entry.Beat;
        // AddNote fills the two lookups of the beat again, which have no setter.
        beat.Notes.Clear();
        beat.NoteStringLookup.Clear();
        beat.NoteValueLookup.Clear();
        for (int index = 0; index < entry.Notes.Length; index++)
        {
            var note = entry.Notes[index];
            GiveValues(values.Notes[index], note, NoteValues);
            NotePerformances.Copy(values.Notes[index], note);
            NoteHeads.Restore(values.Notes[index], note);
            note.Id = entry.NoteIds[index];
            beat.AddNote(note);
        }
    }

    private static void RestoreAutomations(SavedBeat entry, Beat values)
    {
        var automations = entry.Beat.Automations;
        automations.Clear();
        for (int index = 0; index < entry.Automations.Length; index++)
        {
            GiveValues(values.Automations[index], entry.Automations[index], AutomationValues);
            automations.Add(entry.Automations[index]);
        }
    }

    private static PropertyInfo[] SettableProperties(Type type, params string[] leftOut) =>
        type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(property => property.CanWrite && !leftOut.Contains(property.Name)).ToArray();

    private static void GiveValues(object from, object to, PropertyInfo[] properties)
    {
        foreach (var property in properties)
        {
            property.SetValue(to, property.GetValue(from));
        }
    }

    private static MethodInfo FindCloneMethod()
    {
        var method = Type.GetType(BeatClonerType)?.GetMethod("Clone", BindingFlags.Public | BindingFlags.Static);
        return method ?? throw new InvalidOperationException("alphaTab's beat copy was not found; the editor needs alphaTab 1.8.4.");
    }

    /// <summary>One beat of the snapshot: where it was, the objects it held, and a copy that keeps their values.</summary>
    private sealed record SavedBeat(
        Voice Voice, int Index, double Id, Beat Beat, Note[] Notes, double[] NoteIds, (Note? Origin, Note? Destination)[] Ties,
        (Note? Origin, Note? Destination)[] Slurs, Automation[] Automations, Beat Values);
}
