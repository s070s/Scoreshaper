using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>What counts as an empty rest voice, for Hide empty rests (the screen) and Delete empty rests (the song).</summary>
public static class VoiceRests
{
    /// <summary>A voice that holds only rests (the whole-bar rests Add voice makes, or any rests that fill the bar): no note or dead slap in any of its beats, and at least one beat.</summary>
    public static bool IsRestOnly(Voice voice) => !voice.IsEmpty && voice.Beats.All(LengthenIntoGapsCommand.HasNothingToPlay);
}

/// <summary>
/// Delete empty rests: every voice 2 to 4 that holds only rests goes from every selected bar of every selected track and staff, so the voices after it move up
/// one number, except where that would cut a held note (<see cref="VoiceGaps"/>). A voice whose rests hold a text, chord name, syllable or sound change, and one
/// with a dead slap, stays, and the message names it. Voice 1 stays (its rests are the bar), so the bar keeps its full length. Hide
/// empty rests (View) only stops drawing them and leaves them in the song. Undo puts the voices back in their places.
/// </summary>
public sealed class DeleteEmptyRestsCommand(IReadOnlyList<SelectedItem> items) : IEditCommand
{
    private const int MostBarsNamed = 5;

    private readonly List<VoiceGaps> gaps = [];
    private List<(Bar Bar, Voice Voice)> paddedVoices = [];
    private List<Bar> changedBars = [];
    private NoteMarks? marks;

    public string Description => "Delete empty rests";

    public EditResult Apply(Score score)
    {
        paddedVoices = [];
        gaps.Clear();
        if (items.Count == 0 || BarChoice.Find(score, items) is not { } bars)
        {
            return EditResult.Refused("Select the bars the empty rests are deleted from.");
        }

        changedBars = bars;
        var withoutNotes = changedBars.SelectMany(bar => Enumerable.Range(0, bar.Voices.Count).Skip(1)
            .Where(index => HasNoNotes(bar.Voices[index])).Select(index => (bar, index))).ToList();
        var kept = withoutNotes.Where(place => SaysSomething(place.bar.Voices[place.index])).ToList();
        var going = withoutNotes.Except(kept).ToList();
        string keptSentence = KeptSentence(kept);
        if (going.Count == 0)
        {
            return EditResult.Refused(keptSentence.Length > 0 ? keptSentence : "The selected bars have no voice 2, 3 or 4 that holds only rests.");
        }

        marks = NoteMarks.Take(changedBars);
        var ids = new IdSource(score);
        foreach (var ofStaff in going.GroupBy(place => place.bar.Staff))
        {
            var staffGaps = new VoiceGaps();
            staffGaps.Close(ofStaff.Key, [.. ofStaff], ids);
            gaps.Add(staffGaps);
            paddedVoices.AddRange(AddVoiceCommand.PadToSameCount(ofStaff.Key, ids));
        }

        AddVoiceCommand.Finish(changedBars.Concat(paddedVoices.Select(padded => padded.Bar)).Distinct().ToList());
        return EditResult.Done([.. going.Select(place => (int)place.bar.Index).Distinct()]) with { Message = keptSentence };
    }

    private static bool HasNoNotes(Voice voice) => !voice.IsEmpty && voice.Beats.All(beat => beat.Notes.Count == 0);

    /// <summary>A dead slap is heard, and a text, chord name, syllable or sound change on a rest would be lost with its voice.</summary>
    private static bool SaysSomething(Voice voice) => voice.Beats.Any(beat => beat.DeadSlapped || HeldRestMarks.HasMarks(beat) || beat.Automations.Any(HeldRunMarks.IsKept));

    /// <summary>"" when no voice was kept for what stands on it, else which voices stay and where, with at most five bars.</summary>
    private static string KeptSentence(List<(Bar Bar, int Index)> kept)
    {
        if (kept.Count == 0)
        {
            return "";
        }

        var voices = kept.Select(place => place.Index + 1).Distinct().Order().ToList();
        var bars = kept.Select(place => (int)place.Bar.Index + 1).Distinct().Order().ToList();
        bool isOneVoice = voices.Count == 1;
        string named = isOneVoice ? $"Voice {voices[0]} stays" : $"Voices {string.Join(", ", voices.SkipLast(1))} and {voices[^1]} stay";
        string list = (bars.Count == 1 ? "bar " : "bars ") + string.Join(", ", bars.Take(MostBarsNamed));
        string more = bars.Count > MostBarsNamed ? $" and {bars.Count - MostBarsNamed} more" : "";
        return $"{named} in {list}{more}: texts, chord names or sound changes stand on {(isOneVoice ? "its" : "their")} rests.";
    }

    public void Undo(Score score)
    {
        foreach (var (bar, voice) in paddedVoices)
        {
            bar.Voices.Remove(voice);
        }

        gaps.ForEach(staffGaps => staffGaps.Reopen());
        marks?.Restore();
        AddVoiceCommand.Finish(changedBars.Concat(paddedVoices.Select(padded => padded.Bar)).Distinct().ToList());
    }
}
