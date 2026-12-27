using AlphaTab.Model;
using GuitarProWizard.Core.Building;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Keeps the sound, volume and pan changes of bars at their time while a command replaces, reorders or lengthens beats: a change belongs to a time of
/// the track, and a file keeps it on a beat. <see cref="Take"/> before the beats change, <see cref="Place"/> after, <see cref="Undo"/> before the beats go back.
/// </summary>
internal sealed class HeldChanges
{
    private sealed record Change(Bar Bar, Automation Mark, int Start, string? Name);

    private sealed record Landing(Change Change, Beat Target, bool IsBehindANote);

    private readonly List<Change> changes;
    private readonly List<(Beat Beat, List<Automation> Automations, string? Text)> before = [];

    private HeldChanges(List<Change> changes) => this.changes = changes;

    /// <param name="keptVoice">The voice (0 = the first) whose own change wins over another voice's at the same time; -1 takes the voices in their order.</param>
    public static HeldChanges Take(IEnumerable<Bar> bars, int keptVoice = -1) => new([.. bars.Distinct()
        .SelectMany(bar => bar.Voices.OrderBy(voice => (int)voice.Index == keptVoice)).SelectMany(voice => voice.Beats)
        .SelectMany(beat => beat.Automations.Select(mark => new Change(beat.Voice.Bar, mark, VoiceSlots.Span(beat).Start, NameOf(beat, mark))))]);

    /// <summary>
    /// Puts each change on the heard beat that starts at its time, else on the nearest earlier one. With <paramref name="isBehindLongNotes"/> a change whose
    /// time now lies under a note goes on the first beat behind that note instead, so the longer note keeps its sound; with no beat behind, the change goes.
    /// </summary>
    public void Place(bool isBehindLongNotes)
    {
        if (changes.Count == 0)
        {
            return;
        }

        foreach (var bar in changes.Select(change => change.Bar).Distinct())
        {
            TakeOff(bar);
        }

        var places = changes.OrderBy(change => change.Bar.Index).ThenBy(change => change.Start)
            .Select(change => PlaceOf(change, isBehindLongNotes)).OfType<Landing>().ToList();
        // Changes at their own time first, the later one winning. A moved one gives way to what its beat has already.
        foreach (var place in places.Where(place => !place.IsBehindANote))
        {
            Put(place, replaces: true);
        }

        foreach (var place in places.Where(place => place.IsBehindANote).Reverse())
        {
            Put(place, replaces: false);
        }
    }

    public void Undo()
    {
        foreach (var (beat, automations, text) in Enumerable.Reverse(before))
        {
            beat.Automations.Clear();
            automations.ForEach(beat.Automations.Add);
            beat.Text = text;
        }

        before.Clear();
    }

    private static string? NameOf(Beat beat, Automation mark) =>
        SoundChangeSpot.IsSoundChange(mark) && !string.IsNullOrEmpty(beat.Text) && SoundChangeSpot.IsOurText(beat, mark) ? beat.Text : null;

    private void Remember(Beat beat) => before.Add((beat, beat.Automations.ToList(), beat.Text));

    private void TakeOff(Bar bar)
    {
        var ofBar = changes.Where(change => change.Bar == bar).ToList();
        foreach (var beat in bar.Voices.SelectMany(voice => voice.Beats))
        {
            var found = ofBar.Where(change => beat.Automations.Contains(change.Mark)).ToList();
            if (found.Count == 0)
            {
                continue;
            }

            Remember(beat);
            found.ForEach(change => beat.Automations.Remove(change.Mark));
            if (found.Any(change => change.Name is not null && change.Name == beat.Text))
            {
                beat.Text = null;
            }
        }
    }

    private static Landing? PlaceOf(Change change, bool isBehindLongNotes)
    {
        if (SoundPlace.HeardBeat(change.Bar)?.Voice is not { } voice)
        {
            return null;
        }

        // A change at the bar start goes to the very first beat, also a grace note: the sound is read and heard from there.
        var exact = change.Start == 0 ? voice.Beats.FirstOrDefault()
            : voice.Beats.FirstOrDefault(beat => beat.GraceType == GraceType.None && VoiceSlots.Span(beat).Start == change.Start);
        if (exact is not null)
        {
            return new Landing(change, exact, false);
        }

        var earlier = voice.Beats.LastOrDefault(beat => VoiceSlots.Span(beat).Start < change.Start) ?? voice.Beats[0];
        bool isUnderNote = isBehindLongNotes && earlier.Notes.Count > 0 && VoiceSlots.Span(earlier).End > change.Start;
        if (!isUnderNote)
        {
            return new Landing(change, earlier, false);
        }

        var behind = voice.Beats.SkipWhile(beat => beat != earlier).Skip(1).FirstOrDefault()
            ?? (change.Bar.NextBar is { } next ? SoundPlace.HeardBeat(next) : null);
        return behind is null ? null : new Landing(change, behind, true);
    }

    private void Put(Landing place, bool replaces)
    {
        var (change, target, _) = place;
        var same = target.Automations.FirstOrDefault(mark => mark.Type == change.Mark.Type);
        if (same is not null && !replaces)
        {
            return;
        }

        Remember(target);
        if (same is not null)
        {
            if (NameOf(target, same) is not null)
            {
                target.Text = null;
            }

            target.Automations.Remove(same);
        }

        target.Automations.Add(change.Mark);
        if (change.Name is not null && string.IsNullOrEmpty(target.Text))
        {
            target.Text = change.Name;
        }
    }
}
