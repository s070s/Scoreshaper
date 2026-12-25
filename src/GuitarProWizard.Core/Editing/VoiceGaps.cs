using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Takes voices out of bars for Remove voice and Delete empty rests, and closes the gaps: the voices after a removed one move up. A tie finds its start in
/// the voice of the same number, so where moving up would cut a held note or join it to another line, the bar keeps a voice it does not use in the place.
/// </summary>
internal sealed class VoiceGaps
{
    private readonly List<(Bar Bar, int Index, Voice Voice, bool IsKept)> taken = [];
    private List<Bar> bars = [];

    /// <summary>Takes out the voices at the places (voice 2 to 4 of a bar of the staff).</summary>
    public void Close(Staff staff, IReadOnlyList<(Bar Bar, int Index)> going, IdSource ids)
    {
        taken.Clear();
        bars = [.. going.Select(place => place.Bar).Distinct()];
        var kept = PlacesToKeep(staff, [.. going]);
        // Last voice first, so the numbers of the places still to look at do not move.
        foreach (var (bar, index) in going.OrderByDescending(place => place.Index))
        {
            var voice = bar.Voices[index];
            if (!kept.Contains((bar, index)))
            {
                taken.Add((bar, index, voice, false));
                bar.Voices.RemoveAt(index);
            }
            else if (!voice.IsEmpty)
            {
                var unused = AddVoiceCommand.AddEmptyVoice(bar, ids);
                bar.Voices.Remove(unused);
                taken.Add((bar, index, voice, true));
                bar.Voices[index] = unused;
            }
        }

        bars.ForEach(Renumber);
    }

    /// <summary>Puts the voices back in their places.</summary>
    public void Reopen()
    {
        foreach (var (bar, index, voice, isKept) in taken.AsEnumerable().Reverse())
        {
            if (isKept)
            {
                bar.Voices[index] = voice;
            }
            else
            {
                bar.Voices.Insert(index, voice);
            }
        }

        bars.ForEach(Renumber);
    }

    /// <summary>The places that stay, found one at a time: each one can move another held note out of line.</summary>
    private static HashSet<(Bar Bar, int Index)> PlacesToKeep(Staff staff, HashSet<(Bar Bar, int Index)> going)
    {
        var kept = new HashSet<(Bar Bar, int Index)>();
        var ties = HeldOverBarLines(staff);
        bool isFound = true;
        while (isFound)
        {
            isFound = false;
            foreach (var tie in ties)
            {
                if (PlaceToKeep(staff, tie, going, kept) is { } place)
                {
                    kept.Add(place);
                    isFound = true;
                }
            }
        }

        return kept;
    }

    /// <summary>Voices 2 to 4 that hold a note from one bar into a later one, with the first and last of those bars.</summary>
    private static List<(int Voice, int FirstBar, int LastBar)> HeldOverBarLines(Staff staff) =>
        [.. staff.Bars.SelectMany(bar => bar.Voices.Skip(1)).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes)
            .Where(note => note.IsTieDestination && note.TieOrigin is { } start && start.Beat.Voice.Bar != note.Beat.Voice.Bar)
            .Select(note => ((int)note.Beat.Voice.Index, (int)note.TieOrigin!.Beat.Voice.Bar.Index, (int)note.Beat.Voice.Bar.Index))
            .Distinct()];

    /// <summary>A place that must stay for this held note and does not stay yet; null when the note is fine.</summary>
    private static (Bar Bar, int Index)? PlaceToKeep(
        Staff staff, (int Voice, int FirstBar, int LastBar) tie, HashSet<(Bar Bar, int Index)> going, HashSet<(Bar Bar, int Index)> kept)
    {
        var (voice, firstBar, lastBar) = tie;
        var held = staff.Bars.Skip(firstBar).Take(lastBar - firstBar + 1).ToList();
        bool Leaves(Bar bar, int index) => going.Contains((bar, index)) && !kept.Contains((bar, index));
        bool startGoes = going.Contains((held[0], voice));
        bool endGoes = going.Contains((held[^1], voice));
        if (startGoes || endGoes)
        {
            // The voice of the start is removed: the next voice must not take its number, or the held note would be tied to it.
            bool isTakenOver = !endGoes && Leaves(held[0], voice)
                && Enumerable.Range(voice + 1, held[0].Voices.Count - voice - 1).Any(index => !held[0].Voices[index].IsEmpty && !going.Contains((held[0], index)));
            return isTakenOver ? (held[0], voice) : null;
        }

        // A bar between, whose rests the note is held over, keeps them their place.
        if (held.FirstOrDefault(bar => Leaves(bar, voice)) is { } between)
        {
            return (between, voice);
        }

        int MovesUp(Bar bar) => Enumerable.Range(1, voice - 1).Count(index => Leaves(bar, index));
        int least = held.Min(MovesUp);
        var further = held.FirstOrDefault(bar => MovesUp(bar) > least);
        return further is null ? null : (further, Enumerable.Range(1, voice - 1).Last(index => Leaves(further, index)));
    }

    /// <summary>alphaTab numbers a voice when it is added to a bar and does not renumber when one goes.</summary>
    private static void Renumber(Bar bar)
    {
        for (int index = 0; index < bar.Voices.Count; index++)
        {
            bar.Voices[index].Index = index;
        }
    }
}
