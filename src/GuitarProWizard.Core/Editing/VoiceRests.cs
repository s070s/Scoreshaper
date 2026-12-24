using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>What counts as an empty rest voice, for Hide empty rests (the screen) and Delete empty rests (the song).</summary>
public static class VoiceRests
{
    /// <summary>A voice that holds only rests (the whole-bar rests Add voice makes, or any rests that fill the bar): no note in any of its beats, and at least one beat.</summary>
    public static bool IsRestOnly(Voice voice) => !voice.IsEmpty && voice.Beats.All(beat => beat.Notes.Count == 0);
}

/// <summary>
/// Delete empty rests: every voice 2 to 4 that holds only rests goes from every selected bar of the first selected track's staff, so the voices after it move up
/// one number. Voice 1 stays (its rests are the bar), so the bar keeps its full length. Hide empty rests (View) only stops drawing them and leaves them in the
/// song. Undo puts the voices back in their places.
/// </summary>
public sealed class DeleteEmptyRestsCommand(BeatPosition start, int barCount) : IEditCommand
{
    private readonly List<(Bar Bar, int Index, Voice Voice)> removedVoices = [];
    private List<(Bar Bar, Voice Voice)> paddedVoices = [];
    private List<Bar> changedBars = [];
    private NoteMarks? marks;

    public string Description => "Delete empty rests";

    public EditResult Apply(Score score)
    {
        removedVoices.Clear();
        paddedVoices = [];
        if (Selection.Find(score, start) is not { } source)
        {
            return EditResult.Refused("Select the bars the empty rests are deleted from.");
        }

        var staff = source.Voice.Bar.Staff;
        changedBars = [.. staff.Bars.Skip(start.Bar).Take(barCount)];
        marks = NoteMarks.Take(changedBars);
        foreach (var bar in changedBars)
        {
            // Last voice first, so the numbers of the voices still to look at do not move.
            for (int index = bar.Voices.Count - 1; index >= 1; index--)
            {
                if (VoiceRests.IsRestOnly(bar.Voices[index]))
                {
                    removedVoices.Add((bar, index, bar.Voices[index]));
                    bar.Voices.RemoveAt(index);
                }
            }

            Renumber(bar);
        }

        if (removedVoices.Count == 0)
        {
            return EditResult.Refused("The selected bars have no voice 2, 3 or 4 that holds only rests.");
        }

        paddedVoices = AddVoiceCommand.PadToSameCount(staff, AddVoiceCommand.NextVoiceId(score));
        AddVoiceCommand.Finish(changedBars.Concat(paddedVoices.Select(padded => padded.Bar)).Distinct().ToList());
        return EditResult.Done([.. removedVoices.Select(removed => (int)removed.Bar.Index).Distinct()]);
    }

    public void Undo(Score score)
    {
        foreach (var (bar, voice) in paddedVoices)
        {
            bar.Voices.Remove(voice);
        }

        foreach (var (bar, index, voice) in removedVoices.AsEnumerable().Reverse())
        {
            bar.Voices.Insert(index, voice);
        }

        changedBars.ForEach(Renumber);
        marks?.Restore();
        AddVoiceCommand.Finish(changedBars.Concat(paddedVoices.Select(padded => padded.Bar)).Distinct().ToList());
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
