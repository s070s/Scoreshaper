using AlphaTab.Model;
using GuitarProWizard.Core.Building;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Makes sure the second voice of a staff can be written into, from the staff of <paramref name="start"/> for <paramref name="barCount"/> bars: every bar of the staff
/// that has no second voice gets one (an empty voice, as an opened song has), and a second voice with no music in those bars gets whole-bar rests, so a
/// pattern can be written over it. A second voice that has music is left as it is. Undo takes the added voices out and gives the rests' bars their empty voice back.
/// </summary>
public sealed class AddSecondVoiceCommand(BeatPosition start, int barCount) : IEditCommand
{
    private const int SecondVoice = 1;

    private readonly List<(Bar Bar, Voice Voice)> addedVoices = [];
    private readonly List<(Voice Voice, List<Beat> Beats)> restFilled = [];
    private List<Bar> changedBars = [];

    public string Description => "Add second voice";

    public EditResult Apply(Score score)
    {
        addedVoices.Clear();
        restFilled.Clear();
        var source = Selection.Find(score, start);
        if (source is null)
        {
            return EditResult.Refused("Select the bars the pattern goes into.");
        }

        var bars = source.Voice.Bar.Staff.Bars;
        double nextVoiceId = ScoreFacts.AllBars(score).SelectMany(bar => bar.Voices).Select(voice => voice.Id).DefaultIfEmpty(-1).Max() + 1;
        foreach (var bar in bars.Where(bar => bar.Voices.Count <= SecondVoice))
        {
            var voice = new Voice { Id = nextVoiceId++ };
            bar.AddVoice(voice);
            addedVoices.Add((bar, voice));
            if (bar.Index < start.Bar || bar.Index >= start.Bar + barCount)
            {
                ScoreFacts.AddEmptyBeat(voice);
                voice.Beats[0].Id = -1; // alphaTab numbers a new beat from a shared counter: take the next free id instead
                voice.Beats[0].Id = RhythmCommand.NextBeatId(voice);
            }
        }

        changedBars = [.. bars.Skip(start.Bar).Take(barCount)];
        foreach (var voice in changedBars.Select(bar => bar.Voices[SecondVoice]).Where(voice => voice.IsEmpty && !addedVoices.Any(added => added.Voice == voice)))
        {
            restFilled.Add((voice, [.. voice.Beats]));
        }

        foreach (var voice in changedBars.Select(bar => bar.Voices[SecondVoice]).Where(voice => voice.IsEmpty))
        {
            FillWithRests(voice);
        }

        BarRules.Finish(bars);
        NoteCommand.RefreshBars(bars);
        return EditResult.Done([.. changedBars.Select(bar => (int)bar.Index)]);
    }

    public void Undo(Score score)
    {
        foreach (var (voice, beats) in restFilled)
        {
            voice.Beats.Clear();
            beats.ForEach(voice.Beats.Add);
        }

        var bars = changedBars.Concat(addedVoices.Select(added => added.Bar)).Distinct().ToList();
        foreach (var (bar, voice) in addedVoices)
        {
            bar.Voices.Remove(voice);
        }

        BarRules.Finish(bars);
        NoteCommand.RefreshBars(bars);
    }

    private static void FillWithRests(Voice voice)
    {
        voice.Beats.Clear();
        foreach (var piece in BeatChunker.RestPieces((int)voice.Bar.MasterBar.CalculateDuration()))
        {
            RhythmCommand.InsertRest(voice, voice.Beats.Count, piece.Duration, piece.Dots);
        }
    }
}
