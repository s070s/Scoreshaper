using System.Globalization;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Makes the first bar a pickup bar of the given length in sixteenths (shorter than the time signature), for every track, or (0) takes the pickup away and completes the bar
/// with rests. Notes of the bar that reach past the new end are cut off (the Pickup bar window asks first, naming them); the rest of the bar is filled with rests. Only the
/// first bar can be a pickup: a Guitar Pro file keeps the flag of that bar only. One undo step.
/// </summary>
public sealed class PickupBarCommand(int sixteenths) : IEditCommand, ICarriesMarks
{
    /// <summary>The length of one sixteenth note in ticks.</summary>
    public const int TicksPerSixteenth = BeatChunker.TicksPerWhole / 16;

    private const double TickTolerance = 0.5;
    private const string TieProblem = "A tied note leaves the first bar after the pickup's end: take the tie off first.";

    private bool wasPickup;
    private List<(Voice Voice, List<Beat> Beats)> oldVoices = [];
    private BeatSnapshot? beatsBefore;
    private NoteMarks? marks;

    /// <summary>Valid after Apply: the undo list shows only commands that were applied.</summary>
    public string Description => sixteenths == 0 ? "Remove pickup bar" : "Set pickup bar";

    /// <summary>How long the first bar is now, in sixteenths: 0 when it is no pickup bar (a pickup that is no whole number of sixteenths is rounded).</summary>
    public static int CurrentSixteenths(Score score) =>
        score.MasterBars.Count > 0 && score.MasterBars[0].IsAnacrusis ? (int)Math.Round(score.MasterBars[0].CalculateDuration() / TicksPerSixteenth) : 0;

    /// <summary>The notes the first bar would lose with a pickup of this length, by track name (a track with none is not listed).</summary>
    public static List<(string Track, int Notes)> Lost(Score score, int sixteenths)
    {
        if (score.MasterBars.Count == 0 || sixteenths <= 0)
        {
            return [];
        }

        int newTicks = sixteenths * TicksPerSixteenth;
        var lost = new List<(string, int)>();
        foreach (var track in score.Tracks)
        {
            var voices = track.Staves.SelectMany(staff => staff.Bars[0].Voices).Where(voice => !voice.IsEmpty);
            int notes = voices.SelectMany(voice => voice.Beats.Skip(KeptBeats(voice, newTicks))).Sum(beat => beat.Notes.Count);
            if (notes > 0)
            {
                lost.Add((track.Name, notes));
            }
        }

        return lost;
    }

    public EditResult Apply(Score score)
    {
        if (score.MasterBars.Count == 0)
        {
            return EditResult.Refused(BarLayout.NoSuchBar(score));
        }

        var first = score.MasterBars[0];
        int fullTicks = (int)(first.TimeSignatureNumerator * BeatChunker.TicksPerWhole / first.TimeSignatureDenominator);
        int newTicks = sixteenths == 0 ? fullTicks : sixteenths * TicksPerSixteenth;
        if (sixteenths < 0 || (sixteenths > 0 && newTicks >= fullTicks))
        {
            return EditResult.Refused($"A pickup bar is shorter than the bar: type 1 to {(fullTicks - 1) / TicksPerSixteenth} sixteenths, or 0 for none.");
        }

        if (sixteenths == 0 ? !first.IsAnacrusis : CurrentSixteenths(score) == sixteenths)
        {
            return EditResult.Refused(sixteenths == 0 ? "The first bar is not a pickup bar." : $"The first bar is a pickup of {sixteenths} sixteenths already.");
        }

        var voices = BarLayout.StavesOf(score).SelectMany(staff => staff.Bars[0].Voices).Where(voice => !voice.IsEmpty).ToList();
        if (voices.SelectMany(voice => voice.Beats.Skip(KeptBeats(voice, newTicks))).SelectMany(beat => beat.Notes).Any(note => note.IsTieOrigin))
        {
            return EditResult.Refused(TieProblem);
        }

        wasPickup = first.IsAnacrusis;
        oldVoices = voices.Select(voice => (voice, voice.Beats.ToList())).ToList();
        // A later command may change these beats and its undo may swap them for copies, so undo puts back copies of what they held now, not the beats themselves.
        beatsBefore = BeatSnapshot.Take(oldVoices.SelectMany(entry => entry.Beats));
        marks = NoteMarks.Take(BarLayout.Neighbourhood(score, 0, 1), keepsLinks: true);
        var held = HeldNotes.At(BarLayout.Neighbourhood(score, 0, 1).Where(bar => bar.Index == 1));
        first.IsAnacrusis = sixteenths > 0;
        var ids = new IdSource(score);
        foreach (var voice in voices)
        {
            CutAfter(voice, newTicks);
            TimeSignatureCommand.FitVoice(voice, newTicks, ids);
        }

        BarLayout.Settle(score, 0, 1);
        return EditResult.Done([0]) with { Message = HeldNotes.StruckSentence(held.Count(note => !note.IsTieDestination)) };
    }

    public void Undo(Score score)
    {
        score.MasterBars[0].IsAnacrusis = wasPickup;
        foreach (var (voice, beats) in oldVoices)
        {
            voice.Beats.Clear();
            foreach (var beat in beats)
            {
                voice.Beats.Add(beat);
            }

            RhythmCommand.Renumber(voice, 0);
        }

        beatsBefore?.Restore();
        BarLayout.Settle(score, 0, 1);
        marks?.RestoreAfterFinishing();
    }

    /// <summary>How many beats from the start of the voice end inside the new length (a beat that reaches over the end is not kept).</summary>
    private static int KeptBeats(Voice voice, int newTicks)
    {
        double end = 0;
        int kept = 0;
        foreach (var beat in voice.Beats)
        {
            end += BarRules.WrittenLength(beat);
            if (end - newTicks > TickTolerance)
            {
                break;
            }

            kept++;
        }

        // A grace note belongs to the note behind it: it goes when that note is cut.
        while (kept > 0 && kept < voice.Beats.Count && voice.Beats[kept - 1].GraceType != GraceType.None)
        {
            kept--;
        }

        return kept;
    }

    private static void CutAfter(Voice voice, int newTicks)
    {
        int kept = KeptBeats(voice, newTicks);
        while (voice.Beats.Count > kept)
        {
            voice.Beats.RemoveAt(voice.Beats.Count - 1);
        }
    }
}

/// <summary>The settings, the question and the run of the Pickup bar window (Bar menu): the length of the first bar in sixteenths, 0 for none.</summary>
public static class PickupTool
{
    internal const string PickupKey = "pickup";

    private const int MostSixteenths = 511;

    /// <summary>The settings of the window.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Number(PickupKey, "Pickup in 1/16", 0, 0, MostSixteenths)
            .Explained("How long the first bar is, in sixteenth notes, shorter than the time signature (4 is one beat of 4/4). 0 makes it a full bar again."),
    ];

    /// <summary>The window opens with the pickup the song has now (0 for none), never with what was typed last.</summary>
    public static IReadOnlyList<string> ForgottenKeys { get; } = [PickupKey];

    public static IReadOnlyList<(string Key, string Text)> StartWith(EditorScreen screen) =>
        [(PickupKey, PickupBarCommand.CurrentSixteenths(screen.Score).ToString(CultureInfo.InvariantCulture))];

    /// <summary>The question before notes are cut off: it names the tracks and how many notes each loses; none when only rests go.</summary>
    public static (string Question, string Button)? Question(EditorScreen screen, ToolValues values)
    {
        var lost = PickupBarCommand.Lost(screen.Score, values.Int(PickupKey));
        if (lost.Count == 0)
        {
            return null;
        }

        string list = string.Join("\n", lost.Select(entry => $"{entry.Track}: {entry.Notes} {(entry.Notes == 1 ? "note" : "notes")}"));
        return ($"These notes of the first bar are longer than the pickup and are cut off:\n\n{list}\n\nUndo brings them back.", "Cut them off");
    }

    public static EditResult Run(EditorScreen screen, ToolValues values) => screen.Apply(new PickupBarCommand(values.Int(PickupKey)));
}
