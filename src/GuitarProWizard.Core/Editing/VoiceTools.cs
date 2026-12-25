using AlphaTab.Model;
using GuitarProWizard.Core.Building;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Add voice: every selected bar of the first selected track's staff gets one more voice of whole-bar rests, up to four voices on a staff. A bar's voices are those
/// up to its last voice that holds music or rests, so a bar may have fewer voices than its neighbour; the bars without it keep an empty voice (never drawn or
/// played), because alphaTab needs every bar of a staff to hold the same number of voice slots. A fifth voice is refused. Undo takes the added voices out and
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
        var full = changedBars.FirstOrDefault(bar => VoiceCount(bar) >= MostVoices);
        if (full is not null)
        {
            return EditResult.Refused($"A staff has at most four voices: bar {full.Index + 1} has four already.");
        }

        // A command that adds a voice bar by bar hands its source down, so the song is not scanned for each bar.
        var ids = sharedIds ?? new IdSource(score);
        foreach (var bar in changedBars)
        {
            int number = VoiceCount(bar);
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
                var voice = new Voice { Id = ids.TakeVoiceId() };
                bar.AddVoice(voice);
                ScoreFacts.AddEmptyBeat(voice);
                voice.Beats[0].Id = -1; // alphaTab numbers a new beat from a shared counter: take the next free id instead
                voice.Beats[0].Id = ids.TakeBeatId();
                padded.Add((bar, voice));
            }
        }

        return padded;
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
/// Remove voice: voice <paramref name="number"/> (2 to 4) goes from every selected bar of the first selected track's staff that has music or rests in it, with its notes;
/// the voices after it move up one number. Voice 1 stays. Undo puts the voices back in their places.
/// </summary>
public sealed class RemoveVoiceCommand(BeatPosition start, int barCount, int number) : IEditCommand
{
    private readonly List<(Bar Bar, Voice Voice)> removedVoices = [];
    private List<(Bar Bar, Voice Voice)> paddedVoices = [];
    private List<Bar> changedBars = [];
    private NoteMarks? marks;

    public string Description => $"Remove voice {number}";

    public EditResult Apply(Score score)
    {
        removedVoices.Clear();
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
        var withVoice = changedBars.Where(bar => bar.Voices.Count > index && !bar.Voices[index].IsEmpty).ToList();
        if (withVoice.Count == 0)
        {
            return EditResult.Refused($"The selected bars have no voice {number}.");
        }

        marks = NoteMarks.Take(changedBars);
        foreach (var bar in withVoice)
        {
            removedVoices.Add((bar, bar.Voices[index]));
            bar.Voices.RemoveAt(index);
            Renumber(bar);
        }

        paddedVoices = AddVoiceCommand.PadToSameCount(staff, new IdSource(score));
        AddVoiceCommand.Finish(changedBars.Concat(paddedVoices.Select(padded => padded.Bar)).Distinct().ToList());
        return EditResult.Done([.. removedVoices.Select(removed => (int)removed.Bar.Index)]);
    }

    public void Undo(Score score)
    {
        foreach (var (bar, voice) in paddedVoices)
        {
            bar.Voices.Remove(voice);
        }

        int index = number - 1;
        foreach (var (bar, voice) in removedVoices)
        {
            bar.Voices.Insert(index, voice);
            Renumber(bar);
        }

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

/// <summary>The settings and the runs of the Bar menu's Add voice (no window) and Remove voice (asks which voice).</summary>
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
        GeneratorSpan.From(screen.Score, screen.Selection.Items, out string problem) is { } span
            ? screen.Apply(new DeleteEmptyRestsCommand(span.Start, span.BarTicks.Count))
            : EditResult.Refused(problem);

    public static EditResult RemoveRun(EditorScreen screen, ToolValues values) =>
        GeneratorSpan.From(screen.Score, screen.Selection.Items, out string problem) is { } span
            ? screen.Apply(new RemoveVoiceCommand(span.Start, span.BarTicks.Count, values.Int(NumberKey)))
            : EditResult.Refused(problem);
}
