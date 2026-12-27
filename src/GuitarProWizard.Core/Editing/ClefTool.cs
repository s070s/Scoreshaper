using System.Globalization;
using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Sets, replaces or removes (the bar takes the clef before it) the clef at a bar, for one staff of a track. It holds from that bar until the next bar with
/// another clef. Notes are frets, strings and sounding pitches, so no note changes; only the way the staff is drawn does. A drum track has no clef to choose.
/// </summary>
public sealed class SetClefCommand : IStretchCommand
{
    private const string DrumsProblem = "A drum track has no clef to change.";

    private readonly int track;
    private readonly int barIndex;
    private readonly int staffIndex;
    private readonly Clef clef;
    private readonly Ottavia ottava;
    private readonly bool remove;
    private List<(Bar Bar, Clef Clef, Ottavia Ottava)> before = [];

    public SetClefCommand(int track, int barIndex, Clef clef, Ottavia ottava, int staff = 0)
    {
        this.track = track;
        this.barIndex = barIndex;
        this.clef = clef;
        this.ottava = ottava;
        staffIndex = staff;
    }

    private SetClefCommand(int track, int barIndex, int staff)
    {
        this.track = track;
        this.barIndex = barIndex;
        staffIndex = staff;
        remove = true;
    }

    /// <summary>Valid after Apply: the undo list shows only commands that were applied.</summary>
    public string Description => remove ? "Remove clef change" : $"Set clef {ClefTool.WordsOf(clef, ottava)}";

    /// <summary>The bar takes the clef of the bar before it.</summary>
    public static SetClefCommand Remove(int track, int barIndex, int staff = 0) => new(track, barIndex, staff);

    int IStretchCommand.FirstBar => barIndex;

    public bool IsThereAlready { get; private set; }

    bool IStretchCommand.IsSamePlace(IEditCommand other) =>
        other is SetClefCommand command && command.barIndex == barIndex && command.track == track && command.staffIndex == staffIndex;

    object IStretchCommand.Chosen => (remove, clef, ottava);

    public EditResult Apply(Score score)
    {
        IsThereAlready = false;
        if (track < 0 || track >= score.Tracks.Count)
        {
            return EditResult.Refused("The song has no such track.");
        }

        if (barIndex < 0 || barIndex >= score.MasterBars.Count)
        {
            return EditResult.Refused(BarLayout.NoSuchBar(score));
        }

        var staves = score.Tracks[track].Staves;
        if (staves.Any(staff => staff.IsPercussion))
        {
            return EditResult.Refused(DrumsProblem);
        }

        if (remove && barIndex == 0)
        {
            return EditResult.Refused("The first bar needs a clef.");
        }

        if (staffIndex < 0 || staffIndex >= staves.Count)
        {
            return EditResult.Refused("The track has no such staff.");
        }

        var bars = staves[staffIndex].Bars;
        var run = RunOf(staves[staffIndex]).ToList();
        var (newClef, newOttava) = NewClefOf(staves[staffIndex]);
        bool HasNewClef(Bar bar) => bar.Clef == newClef && bar.ClefOttava == newOttava;
        var changes = run.Where(bar => !HasNewClef(bar)).ToList();
        if (changes.Count == 0)
        {
            IsThereAlready = true;
            return EditResult.Refused(remove ? $"Bar {barIndex + 1} has no clef change of its own." : $"Bar {barIndex + 1} has this clef already.");
        }

        bool runsIntoLater = bars.ElementAtOrDefault(barIndex + run.Count) is { } later && HasNewClef(later);
        before = changes.Select(bar => (bar, bar.Clef, bar.ClefOttava)).ToList();
        changes.ForEach(bar => (bar.Clef, bar.ClefOttava) = (newClef, newOttava));
        var result = EditResult.Done(changes.Select(bar => (int)bar.Index).ToList());
        if (!runsIntoLater)
        {
            return result;
        }

        int last = barIndex + bars.Skip(barIndex).TakeWhile(HasNewClef).Count();
        string name = $"the {ClefTool.WordsOf(newClef, newOttava).ToLowerInvariant()} clef";
        return result with { Message = StretchChoice.RunsOnSentence(barIndex, last, name, $"it stood at bar {barIndex + run.Count + 1}") };
    }

    public void Undo(Score score) => before.ForEach(old => (old.Bar.Clef, old.Bar.ClefOttava) = (old.Clef, old.Ottava));

    /// <summary>The bars of the staff from the bar to the next bar with another clef.</summary>
    private IEnumerable<Bar> RunOf(Staff staff)
    {
        var first = staff.Bars[barIndex];
        return staff.Bars.Skip(barIndex).TakeWhile(bar => bar.Clef == first.Clef && bar.ClefOttava == first.ClefOttava);
    }

    /// <summary>The chosen clef, or that of the bar before for a change that is taken off.</summary>
    private (Clef Clef, Ottavia Ottava) NewClefOf(Staff staff)
    {
        var source = remove ? staff.Bars[barIndex - 1] : null;
        return (source?.Clef ?? clef, source?.ClefOttava ?? ottava);
    }
}

/// <summary>
/// The settings and the runs of the two clef windows: Track clef… (the clef the track starts with, from the first bar to its first clef change) and Change clef at
/// this bar… (from a bar to the next change; "Same as before" takes the change away). Both are in the Bar menu.
/// </summary>
public static class ClefTool
{
    internal const string ClefKey = "clef";
    internal const string BarKey = "bar";
    internal const string SameAsBefore = "Same as before";

    /// <summary>The first line of both windows: what they open on for a clef they do not offer.</summary>
    private const string Keep = JumpTool.KeepChoice;

    private const string KeepKey = "keep";

    private const int MostBars = 99999;
    private const string Treble = "Treble";

    /// <summary>The clefs the windows offer, in the order of the drop-down: only the treble clef has octave shifts, as guitar music writes it.</summary>
    private static readonly (string Words, string Key, Clef Clef, Ottavia Ottava)[] Choices =
    [
        (Treble, "treble", Clef.G2, Ottavia.Regular),
        ("Treble 8vb", "treble-8vb", Clef.G2, Ottavia._8vb),
        ("Treble 8va", "treble-8va", Clef.G2, Ottavia._8va),
        ("Bass", "bass", Clef.F4, Ottavia.Regular),
        ("Alto", "alto", Clef.C3, Ottavia.Regular),
        ("Tenor", "tenor", Clef.C4, Ottavia.Regular),
    ];

    /// <summary>The settings of the Track clef window.</summary>
    public static IReadOnlyList<ToolField> TrackFields { get; } =
    [
        ToolField.Choice(ClefKey, "Clef", Treble, [Keep, .. Choices.Select(choice => choice.Words)]).WithKeys([KeepKey, .. Choices.Select(choice => choice.Key)])
            .Explained("The clef the track starts with, up to its first clef change. The notes keep their sound; only the staff is drawn differently."),
    ];

    /// <summary>The settings of the Change clef window.</summary>
    public static IReadOnlyList<ToolField> BarFields { get; } =
    [
        ToolField.Number(BarKey, "Bar", 1, 1, MostBars).Explained("The bar where the new clef starts."),
        ToolField.Choice(ClefKey, "Clef", SameAsBefore, [Keep, SameAsBefore, .. Choices.Select(choice => choice.Words)]).WithKeys([KeepKey, "same", .. Choices.Select(choice => choice.Key)])
            .Explained("The clef from this bar to the next clef change. Same as before takes a clef change away. The notes keep their sound."),
    ];

    /// <summary>Both windows open on the song's own clef, never on what was typed last, so a plain OK changes nothing by mistake.</summary>
    public static IReadOnlyList<string> ForgottenKeys { get; } = [ClefKey, BarKey];

    /// <summary>The words of a clef and octave shift as the windows name them; the written form ("G2 with 8vb") for one they do not offer.</summary>
    public static string WordsOf(Clef clef, Ottavia ottava) => OfferedWords(clef, ottava) ?? $"{clef} {ottava}";

    /// <summary>The Track clef window opens on the clef of the cursor's track at its first bar.</summary>
    public static IReadOnlyList<(string Key, string Text)> StartWithTrack(EditorScreen screen) =>
        [(ClefKey, ChoiceOf(BarOf(screen, 0)))];

    /// <summary>The Change clef window opens on the cursor's bar and the clef it has now.</summary>
    public static IReadOnlyList<(string Key, string Text)> StartWithBar(EditorScreen screen) =>
        [(BarKey, (screen.Cursor.BarInSong + 1).ToString(CultureInfo.InvariantCulture)), (ClefKey, ChoiceOf(BarOf(screen, screen.Cursor.BarInSong)))];

    public static EditResult RunTrack(EditorScreen screen, ToolValues values)
    {
        if (values.Text(ClefKey) == Keep)
        {
            return Unchanged(0);
        }

        var (clef, ottava) = Pick(values.Text(ClefKey));
        return screen.Apply(new SetClefCommand(screen.Cursor.Track, 0, clef, ottava, StaffOf(screen)));
    }

    public static EditResult RunBar(EditorScreen screen, ToolValues values)
    {
        int bar = values.Int(BarKey) - 1;
        string words = values.Text(ClefKey);
        if (words == Keep)
        {
            return Unchanged(bar);
        }

        if (words == SameAsBefore)
        {
            return screen.Apply(SetClefCommand.Remove(screen.Cursor.Track, bar, StaffOf(screen)));
        }

        var (clef, ottava) = Pick(words);
        return screen.Apply(new SetClefCommand(screen.Cursor.Track, bar, clef, ottava, StaffOf(screen)));
    }

    private static EditResult Unchanged(int bar) => EditResult.Refused($"Bar {bar + 1} has this clef already.");

    private static (Clef Clef, Ottavia Ottava) Pick(string words)
    {
        var choice = Choices.FirstOrDefault(offered => offered.Words == words);
        return choice.Words is null ? (Clef.G2, Ottavia.Regular) : (choice.Clef, choice.Ottava);
    }

    private static Bar BarOf(EditorScreen screen, int bar) => screen.Score.Tracks[screen.Cursor.Track].Staves[StaffOf(screen)].Bars[bar];

    /// <summary>The staff the windows work on: that of the selected beat of the cursor's track, else the cursor's.</summary>
    private static int StaffOf(EditorScreen screen) =>
        screen.Selection.Items.Select(item => item.Position).FirstOrDefault(position => position.Track == screen.Cursor.Track)?.Staff ?? screen.Cursor.StaffIndex;

    /// <summary>The window's words for the bar's clef; a clef the window does not offer is kept as it is.</summary>
    private static string ChoiceOf(Bar bar) => OfferedWords(bar.Clef, bar.ClefOttava) ?? Keep;

    private static string? OfferedWords(Clef clef, Ottavia ottava) =>
        Choices.Where(choice => choice.Clef == clef && choice.Ottava == ottava).Select(choice => choice.Words).FirstOrDefault();
}
