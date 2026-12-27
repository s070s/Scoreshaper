using AlphaTab.Model;
using GuitarProWizard.Core.Building;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Add voice: every selected bar of the first selected track's staff gets one more voice of whole-bar rests, up to four voices on a staff. A bar's voices are those
/// up to its last voice that holds music or rests, so a bar may have fewer voices than its neighbour; the bars without it keep an empty voice (never drawn or
/// played), because alphaTab needs every bar of a staff to hold the same number of voice slots. With <see cref="Slot"/>, a bar that does not use that voice slot
/// but uses a later one gets the voice there instead. A fifth voice is refused. Undo takes the added voices out and
/// gives the bars their empty voice back.
/// </summary>
public sealed class AddVoiceCommand(BeatPosition start, int barCount, IdSource? sharedIds = null) : IEditCommand
{
    public const int MostVoices = 4;

    private readonly List<(Bar Bar, Voice Voice)> addedVoices = [];
    private readonly List<(Voice Voice, List<Beat> Beats)> restFilled = [];
    private List<(Bar Bar, Voice Voice)> paddedVoices = [];
    private List<Bar> changedBars = [];

    /// <summary>The time in the bar (ticks) at which a new voice's rests are cut, so that a beat starts there; 0 cuts nothing.</summary>
    internal int SplitAt { get; init; }

    /// <summary>The voice slot (0-based) wanted: filled when it is empty below a later voice; else the next voice is added.</summary>
    internal int? Slot { get; init; }

    public string Description => "Add voice";

    public EditResult Apply(Score score)
    {
        addedVoices.Clear();
        restFilled.Clear();
        paddedVoices = [];
        if (Selection.Find(score, start) is not { } source)
        {
            return EditResult.Refused("Select the bars the voice goes into.");
        }

        var staff = source.Voice.Bar.Staff;
        changedBars = [.. staff.Bars.Skip(start.Bar).Take(barCount)];
        var full = changedBars.FirstOrDefault(bar => NextSlot(bar) >= MostVoices);
        if (full is not null)
        {
            return EditResult.Refused($"A staff has at most four voices: bar {full.Index + 1} has four already.");
        }

        // A command that adds a voice bar by bar hands its source down, so the song is not scanned for each bar.
        var ids = sharedIds ?? new IdSource(score);
        foreach (var bar in changedBars)
        {
            int number = NextSlot(bar);
            if (number < bar.Voices.Count)
            {
                var emptyVoice = bar.Voices[number];
                restFilled.Add((emptyVoice, [.. emptyVoice.Beats]));
                FillWithRests(emptyVoice, ids, SplitAt);
                continue;
            }

            var voice = new Voice { Id = ids.TakeVoiceId() };
            bar.AddVoice(voice);
            addedVoices.Add((bar, voice));
            FillWithRests(voice, ids, SplitAt);
        }

        paddedVoices = PadToSameCount(staff, ids);
        Finish(changedBars.Concat(paddedVoices.Select(padded => padded.Bar)).Distinct().ToList());
        return EditResult.Done([.. changedBars.Select(bar => (int)bar.Index)]);
    }

    public void Undo(Score score)
    {
        foreach (var (bar, voice) in paddedVoices)
        {
            bar.Voices.Remove(voice);
        }

        foreach (var (voice, beats) in restFilled)
        {
            voice.Beats.Clear();
            beats.ForEach(voice.Beats.Add);
        }

        foreach (var (bar, voice) in addedVoices)
        {
            bar.Voices.Remove(voice);
        }

        Finish(changedBars.Concat(paddedVoices.Select(padded => padded.Bar)).Distinct().ToList());
    }

    private int NextSlot(Bar bar)
    {
        int count = VoiceCount(bar);
        return Slot is { } slot && slot < count && bar.Voices[slot].IsEmpty ? slot : count;
    }

    /// <summary>How many voices the bar has: up to the last one that is not empty, and at least one.</summary>
    internal static int VoiceCount(Bar bar) => Math.Max(1, bar.Voices.Select((voice, index) => voice.IsEmpty ? 0 : index + 1).DefaultIfEmpty(0).Max());

    internal static double NextVoiceId(Score score) => ScoreFacts.AllBars(score).SelectMany(bar => bar.Voices).Select(voice => voice.Id).DefaultIfEmpty(-1).Max() + 1;

    /// <summary>
    /// Gives every bar of the staff empty voices up to the most voices any bar has (an opened song has them too), and at least up to
    /// <paramref name="atLeast"/>; returns the voices it added.
    /// </summary>
    internal static List<(Bar Bar, Voice Voice)> PadToSameCount(Staff staff, IdSource ids, int atLeast = 0)
    {
        var padded = new List<(Bar, Voice)>();
        int most = Math.Max(atLeast, staff.Bars.Max(bar => bar.Voices.Count));
        foreach (var bar in staff.Bars)
        {
            while (bar.Voices.Count < most)
            {
                padded.Add((bar, AddEmptyVoice(bar, ids)));
            }
        }

        return padded;
    }

    /// <summary>Puts a voice the bar does not use (never drawn or played) after its voices.</summary>
    internal static Voice AddEmptyVoice(Bar bar, IdSource ids)
    {
        var voice = new Voice { Id = ids.TakeVoiceId() };
        bar.AddVoice(voice);
        ScoreFacts.AddEmptyBeat(voice);
        voice.Beats[0].Id = -1; // alphaTab numbers a new beat from a shared counter: take the next free id instead
        voice.Beats[0].Id = ids.TakeBeatId();
        return voice;
    }

    /// <summary>Links the bars and the bars around them again (a voice is tied to the same voice of the next bar only).</summary>
    internal static void Finish(IReadOnlyList<Bar> bars)
    {
        var around = bars.SelectMany(bar => new[] { bar.PreviousBar, bar, bar.NextBar }).OfType<Bar>().Distinct().ToList();
        BarRules.Finish(around);
        NoteCommand.RefreshBars(around);
    }

    internal static void FillWithRests(Voice voice, IdSource ids, int splitAt = 0)
    {
        voice.Beats.Clear();
        int length = (int)BarRules.LengthOf(voice.Bar.MasterBar);
        foreach (var piece in BeatChunker.RestPieces(splitAt).Concat(BeatChunker.RestPieces(length - splitAt)))
        {
            RhythmCommand.InsertRest(voice, voice.Beats.Count, piece.Duration, piece.Dots, ids);
        }
    }
}

/// <summary>
/// Remove voice: voice <paramref name="number"/> (2 to 4) goes from every selected bar of the first selected track's staff that has it, with its notes; the voices
/// after it move up one number, also in a selected bar that does not use the chosen voice, except where that would cut a held note (<see cref="VoiceGaps"/>).
/// Voice 1 stays. Undo puts the voices back in their places.
/// </summary>
public sealed class RemoveVoiceCommand(BeatPosition start, int barCount, int number) : IEditCommand
{
    private readonly VoiceGaps gaps = new();
    private List<(Bar Bar, Voice Voice)> paddedVoices = [];
    private List<Bar> changedBars = [];
    private NoteMarks? marks;
    private CutTies? ties;
    private HeldChanges? heldChanges;

    public string Description => $"Remove voice {number}";

    public EditResult Apply(Score score)
    {
        paddedVoices = [];
        if (number < 2 || number > AddVoiceCommand.MostVoices)
        {
            return EditResult.Refused("Choose voice 2, 3 or 4: voice 1 stays.");
        }

        if (Selection.Find(score, start) is not { } source)
        {
            return EditResult.Refused("Select the bars the voice goes from.");
        }

        var staff = source.Voice.Bar.Staff;
        changedBars = [.. staff.Bars.Skip(start.Bar).Take(barCount)];
        int index = number - 1;
        if (!changedBars.Any(bar => VoiceSlots.Exists(bar, index)))
        {
            return EditResult.Refused($"The selected bars have no voice {number}.");
        }

        var going = changedBars.Where(bar => bar.Voices.Skip(index).Any(voice => !voice.IsEmpty)).Select(bar => (bar, index)).ToList();
        marks = NoteMarks.Take(changedBars);
        List<Voice> leaving = [.. changedBars.Where(bar => VoiceSlots.Exists(bar, index)).Select(bar => bar.Voices[index])];
        var ids = new IdSource(score);
        heldChanges = HeldChanges.Take(changedBars, keptVoice: 0);
        gaps.Close(staff, going, ids);
        // After the gaps: a place kept because of such a tie stays kept, so the voices behind keep their numbers.
        ties = CutTies.ReleaseAround(leaving);
        paddedVoices = AddVoiceCommand.PadToSameCount(staff, ids);
        // A sound, volume or pan change of a removed voice stays with the track, on a voice that is heard.
        heldChanges.Place(isBehindLongNotes: false);
        AddVoiceCommand.Finish(changedBars.Concat(paddedVoices.Select(padded => padded.Bar)).Distinct().ToList());
        return EditResult.Done([.. going.Select(place => (int)place.bar.Index)]);
    }

    public void Undo(Score score)
    {
        heldChanges?.Undo();
        foreach (var (bar, voice) in paddedVoices)
        {
            bar.Voices.Remove(voice);
        }

        gaps.Reopen();
        marks?.Restore();
        ties?.Undo();
        AddVoiceCommand.Finish(changedBars.Concat(paddedVoices.Select(padded => padded.Bar)).Distinct().ToList());
    }
}

/// <summary>The settings and the runs of the Voice menu's Add voice (no window) and Remove voice (asks which voice).</summary>
public static class VoiceTool
{
    public const string NumberKey = "voice";

    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Number(NumberKey, "Voice", 2, 2, AddVoiceCommand.MostVoices).Explained("The voice that goes from the selected bars; the voices after it move up one number."),
    ];

    public static EditResult AddRun(EditorScreen screen, ToolValues values) =>
        GeneratorSpan.From(screen.Score, screen.Selection.Items, out string problem) is { } span
            ? screen.Apply(new AddVoiceCommand(span.Start, span.BarTicks.Count))
            : EditResult.Refused(problem);

    public static EditResult DeleteEmptyRestsRun(EditorScreen screen, ToolValues values) =>
        screen.Apply(new DeleteEmptyRestsCommand(screen.Selection.Items.ToList()));

    public static EditResult RemoveRun(EditorScreen screen, ToolValues values) =>
        GeneratorSpan.From(screen.Score, screen.Selection.Items, out string problem) is { } span
            ? screen.Apply(new RemoveVoiceCommand(span.Start, span.BarTicks.Count, values.Int(NumberKey)))
            : EditResult.Refused(problem);
}
