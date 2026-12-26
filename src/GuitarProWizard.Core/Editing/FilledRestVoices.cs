using AlphaTab.Model;
using GuitarProWizard.Core.Building;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// A bar that does not use a voice is a bar of rests for the tools that lay music over several bars: <see cref="Fill"/> gives such bars their rests first,
/// <see cref="GiveBack"/> takes them away again where nothing but rests landed, <see cref="Reopen"/> and <see cref="Undo"/> are for the tool's Undo.
/// </summary>
internal sealed class FilledRestVoices
{
    private sealed class Filled(Voice voice, List<Beat> standIn, bool wasEmpty)
    {
        public Voice Voice => voice;

        public List<Beat> StandIn => standIn;

        public bool WasEmpty => wasEmpty;

        /// <summary>The rests of a voice that was given back.</summary>
        public List<Beat>? Rests { get; set; }
    }

    private readonly List<Filled> filled = [];
    private readonly List<(Bar Bar, Voice Voice)> padded = [];

    /// <summary>Fills the voice with rests in the bars from the first to the last one where it is missing or empty.</summary>
    public void Fill(Staff staff, int voiceIndex, int firstBar, int lastBar)
    {
        var bars = staff.Bars.Skip(firstBar).Take(lastBar - firstBar + 1).ToList();
        var silent = bars.Where(bar => !VoiceSlots.Exists(bar, voiceIndex)).ToList();
        if (silent.Count == 0)
        {
            return;
        }

        var ids = new IdSource(staff.Track.Score);
        if (silent.Any(bar => bar.Voices.Count <= voiceIndex))
        {
            padded.AddRange(AddVoiceCommand.PadToSameCount(staff, ids, voiceIndex + 1));
        }

        foreach (var voice in silent.Select(bar => bar.Voices[voiceIndex]))
        {
            filled.Add(new Filled(voice, [.. voice.Beats], voice.IsEmpty));
            FillWithRests(voice, ids);
        }

        // Finishing tells the voices that they are used now.
        BarRules.Finish(silent);
    }

    /// <summary>Rests as long as the music of the bar: also in a bar that is too long, the voice then stays in step with the others.</summary>
    private static void FillWithRests(Voice voice, IdSource ids)
    {
        int barIndex = (int)voice.Bar.Index;
        double longest = voice.Bar.Staff.Track.Score.Tracks.SelectMany(track => track.Staves)
            .SelectMany(staff => staff.Bars[barIndex].Voices).Where(other => !other.IsEmpty)
            .Select(other => BarRules.WrittenLength(other)).Append(BarRules.LengthOf(voice.Bar.MasterBar)).Max();
        voice.Beats.Clear();
        foreach (var piece in BeatChunker.RestPieces((int)Math.Round(longest)))
        {
            RhythmCommand.InsertRest(voice, voice.Beats.Count, piece.Duration, piece.Dots, ids);
        }
    }

    public void GiveBack()
    {
        var unused = filled.Where(entry => entry.Voice.Beats.All(LengthenIntoGapsCommand.IsPlainRest)).ToList();
        foreach (var entry in unused)
        {
            entry.Rests = [.. entry.Voice.Beats];
            Put(entry.Voice, entry.StandIn, entry.WasEmpty);
        }

        BarRules.Finish(unused.Select(entry => entry.Voice.Bar).Distinct());
    }

    public void Reopen()
    {
        foreach (var entry in filled.Where(entry => entry.Rests is not null))
        {
            Put(entry.Voice, entry.Rests!, false);
            entry.Rests = null;
        }
    }

    public void Undo()
    {
        var bars = filled.Select(entry => entry.Voice.Bar).Distinct().ToList();
        filled.ForEach(entry => Put(entry.Voice, entry.StandIn, entry.WasEmpty));
        foreach (var (bar, voice) in padded)
        {
            bar.Voices.Remove(voice);
        }

        BarRules.Finish(bars);
        NoteCommand.RefreshBars(bars);
        filled.Clear();
        padded.Clear();
    }

    private static void Put(Voice voice, List<Beat> beats, bool isEmpty)
    {
        voice.Beats.Clear();
        foreach (var beat in beats)
        {
            voice.Beats.Add(beat);
        }

        EmptySpaceFile.MarkEmpty(voice, isEmpty);
    }
}
