using System.Globalization;
using AlphaTab.Model;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>What the mark above the nut of a string says: nothing, an open string or a muted string. A box stores a muted string and a string with nothing as "not played".</summary>
public enum NutMark
{
    None,
    Open,
    Muted,
}

/// <summary>
/// What the Chord box window holds for the beat it opened on: the name, the strings of the track (lowest first, the way the grid shows them), the dot (fret) of each string
/// or its mark above the nut, the fret the grid starts at (it shows <see cref="ChordBox.ShownFrets"/> frets) and one barre, the cell the keyboard is on, the "Looks like"
/// line and the "Hear" sound. Clicking above the nut cycles none, open, muted; clicking a cell sets the dot, and again removes it; the arrow keys move the cell and Space does
/// the same as a click. The window only shows this; OK writes <see cref="ToBox"/> with <see cref="SetChordBoxCommand"/>.
/// </summary>
public sealed class ChordBoxWindowState
{
    /// <summary>The row of the marks above the nut; the rows 1 to <see cref="ChordBox.ShownFrets"/> are the frets.</summary>
    public const int NutRow = 0;

    private readonly Beat beat;
    private readonly Staff staff;
    // 24, or more when the box of the beat already goes higher: its dots can be seen, moved and written again.
    private readonly int highestFret;
    private int[] frets;
    private NutMark[] marks;

    /// <param name="beat">The first beat the box goes on: the grid follows its track's strings, and "From notes" reads its notes.</param>
    /// <param name="concertPitch">Whether the view shows the sounding pitch.</param>
    public ChordBoxWindowState(Beat beat, bool concertPitch = false)
    {
        this.beat = beat;
        staff = beat.Voice.Bar.Staff;
        StringCount = staff.Tuning.Count;
        frets = Enumerable.Repeat(ChordBox.NotPlayed, StringCount).ToArray();
        marks = new NutMark[StringCount];
        Name = beat.Chord?.Name ?? "";
        WrittenKeyLine = WrittenKeySignature.BothKeys(beat.Voice.Bar, concertPitch);
        // A box that is switched off was never filled in (Guitar Pro keeps one standard shape in it), so it counts as a name only.
        var drawn = ChordBox.ShownOn(beat);
        highestFret = ChordBox.HighestFretFor(drawn);
        TuningChanged = ChordBoxTuning.IsDrawnForOtherStrings(beat.ChordId, staff) || (drawn is not null && drawn.Frets.Count != StringCount);
        Show(drawn ?? (Name.Length > 0 ? ChordBox.FromName(staff, Name) : ChordBox.Empty(Name, StringCount)));
    }

    public string Name { get; set; }

    /// <summary>The name is the one that sounds: both keys of a staff with a written pitch, "" for any other staff.</summary>
    public string WrittenKeyLine { get; }

    /// <summary>The number of strings of the track: the grid has a column for each.</summary>
    public int StringCount { get; }

    /// <summary>The fret of the top row of the grid (1 to 24).</summary>
    public int FirstFret { get; private set; }

    /// <summary>The fret of the barre, or null.</summary>
    public int? Barre { get; private set; }

    private IReadOnlyList<int> otherBarres = [];

    /// <summary>The frets of the barres the grid draws: the one of the list and the others of the song's box.</summary>
    public IReadOnlyList<int> DrawnBarres => Barre is { } barre ? [barre, .. otherBarres.Where(other => other != barre)] : otherBarres;

    /// <summary>The string the keyboard is on (0 = the lowest).</summary>
    public int CursorString { get; private set; }

    /// <summary>The row the keyboard is on: <see cref="NutRow"/> or a fret row.</summary>
    public int CursorRow { get; private set; }

    /// <summary>The track's name, for the window's title.</summary>
    public string TrackName => staff.Track.Name;

    /// <summary>True when the box was drawn for other strings than the track has now (the tuning changed after it was drawn): the window says so.</summary>
    public bool TuningChanged { get; }

    /// <summary>The fret a row of the grid stands for.</summary>
    public int FretOfRow(int row) => FirstFret + row - 1;

    /// <summary>The row of the dot on a string, or null when it has none (an open, muted or empty string, or a dot above or below the five frets shown).</summary>
    public int? DotRow(int stringIndex)
    {
        int row = frets[stringIndex] - FirstFret + 1;
        return frets[stringIndex] > 0 && row is >= 1 and <= ChordBox.ShownFrets ? row : null;
    }

    /// <summary>The mark above the nut of a string: a string with a dot shows none.</summary>
    public NutMark MarkOf(int stringIndex) => frets[stringIndex] > 0 ? NutMark.None : marks[stringIndex];

    /// <summary>Fills the grid from a box (the name stays as typed).</summary>
    private void Show(ChordBox box)
    {
        bool isPlayed = box.Frets.Any(fret => fret >= 0);
        frets = [.. Enumerable.Range(0, StringCount).Select(index => index < box.Frets.Count ? box.Frets[index] : ChordBox.NotPlayed)];
        marks = [.. frets.Select(fret => fret == 0 ? NutMark.Open : fret < 0 && isPlayed ? NutMark.Muted : NutMark.None)];
        FirstFret = Math.Clamp(box.FirstFret, ChordBox.LowestFirstFret, highestFret);
        Barre = box.Barre;
        otherBarres = box.OtherBarres;
        CursorString = Math.Min(CursorString, StringCount - 1);
    }

    /// <summary>What a screen reader is told about the cell the keyboard is on.</summary>
    public string CellSentence()
    {
        // Strings are numbered as on the tab: 1 is the highest, and the grid has the lowest at the left.
        string place = $"String {StringCount - CursorString}";
        if (CursorRow == NutRow)
        {
            string mark = MarkOf(CursorString) switch { NutMark.Open => "open", NutMark.Muted => "muted", _ => "no mark" };
            return $"{place}, above the nut, {mark}";
        }

        string dot = DotRow(CursorString) == CursorRow ? "dot" : "no dot";
        return $"{place}, fret {FretOfRow(CursorRow)}, {dot}";
    }

    /// <summary>A click on a cell: above the nut it goes on to the next mark (none, open, muted); on a fret it sets the dot of the string there, and a click on that dot takes it off.</summary>
    public void Click(int stringIndex, int row)
    {
        CursorString = Math.Clamp(stringIndex, 0, StringCount - 1);
        CursorRow = Math.Clamp(row, NutRow, ChordBox.ShownFrets);
        if (CursorRow == NutRow)
        {
            CycleMark(CursorString);
            return;
        }

        int fret = FretOfRow(CursorRow);
        bool hasDot = frets[CursorString] == fret;
        frets[CursorString] = hasDot ? ChordBox.NotPlayed : fret;
        marks[CursorString] = NutMark.None;
    }

    /// <summary>Space: the same as a click on the cell the keyboard is on.</summary>
    public void ToggleCursorCell() => Click(CursorString, CursorRow);

    /// <summary>An arrow key: the keyboard cell moves by this many strings and rows and stops at the edge of the grid.</summary>
    public void MoveCursor(int strings, int rows)
    {
        CursorString = Math.Clamp(CursorString + strings, 0, StringCount - 1);
        CursorRow = Math.Clamp(CursorRow + rows, NutRow, ChordBox.ShownFrets);
    }

    private void CycleMark(int stringIndex)
    {
        var next = frets[stringIndex] > 0 ? NutMark.Open : marks[stringIndex] switch { NutMark.None => NutMark.Open, NutMark.Open => NutMark.Muted, _ => NutMark.None };
        frets[stringIndex] = next == NutMark.Open ? 0 : ChordBox.NotPlayed;
        marks[stringIndex] = next;
    }

    /// <summary>Sets the fret the grid starts at; refused with a plain sentence outside 1 to 24.</summary>
    public EditResult SetFirstFret(int fret)
    {
        if (fret < ChordBox.LowestFirstFret || fret > highestFret)
        {
            return EditResult.Refused($"The first fret of a chord box is from {ChordBox.LowestFirstFret} to {highestFret}.");
        }

        FirstFret = fret;
        return EditResult.Done([]);
    }

    /// <summary>The same for the typed text: refused when it is no whole number from 1 to 24.</summary>
    public EditResult SetFirstFretText(string text) => int.TryParse(text, NumberStyles.Integer, CultureInfo.CurrentCulture, out int fret)
        ? SetFirstFret(fret)
        : EditResult.Refused($"Type the first fret as a whole number from {ChordBox.LowestFirstFret} to {highestFret}.");

    /// <summary>
    /// The lines of the barre list: the frets the grid shows, and the present barre when the first fret has left it outside, so the list says
    /// what the box holds and the barre can be taken off.
    /// </summary>
    public IReadOnlyList<int> BarreChoices
    {
        get
        {
            var shown = Enumerable.Range(1, ChordBox.ShownFrets).Select(FretOfRow).Where(fret => fret <= highestFret);
            return Barre is { } barre ? [.. shown.Append(barre).Distinct().Order()] : [.. shown];
        }
    }

    /// <summary>The barre of the list. "No barre" takes every barre off.</summary>
    public void SetBarre(int? fret)
    {
        Barre = fret;
        if (fret is null)
        {
            otherBarres = [];
        }
    }

    /// <summary>"From notes": the dots come from the strings and frets of the notes of the beat the window opened on (the name and the first fret follow).</summary>
    public void FillFromNotes() => Show(ChordBox.FromNotes(beat, Name));

    /// <summary>"From name": the dots come from the shape of the typed name on the track's tuning. A name without a shape keeps the drawn grid and says so.</summary>
    public EditResult FillFromName()
    {
        var shape = ChordBox.FromName(staff, Name);
        if (shape.Frets.All(fret => fret == ChordBox.NotPlayed))
        {
            return EditResult.Refused("No common shape is known for this name on this tuning.");
        }

        Show(shape);
        return EditResult.Done([]);
    }

    /// <summary>The box the grid shows now.</summary>
    public ChordBox ToBox() => new(Name, [.. frets], FirstFret, Barre) { OtherBarres = otherBarres };

    /// <summary>Why a fretted dot is not shown: no first fret shows dots that are too far apart, else another one does.</summary>
    private string OutsideSentence(IReadOnlyList<int> boxFrets, int stringIndex)
    {
        var fretted = boxFrets.Where(fret => fret > 0).ToList();
        int lowest = fretted.Min();
        int highest = fretted.Max();
        if (highest - lowest < ChordBox.ShownFrets)
        {
            return $"The dot on fret {boxFrets[stringIndex]} is outside the {ChordBox.ShownFrets} frets that start at fret {FirstFret}: change the first fret.";
        }

        return $"The dots on fret {lowest} and fret {highest} are too far apart: a chord box shows {ChordBox.ShownFrets} frets. Take one of them off. "
            + $"The dot on fret {boxFrets[stringIndex]} is on string {StringCount - stringIndex}.";
    }

    /// <summary>"" when OK can write the box, else the plain sentence that says what to fix (the name first).</summary>
    public string Problem()
    {
        var box = ToBox();
        string problem = box.Problem(StringCount, highestFret);
        if (problem.Length > 0)
        {
            return problem;
        }

        for (int stringIndex = 0; stringIndex < box.Frets.Count; stringIndex++)
        {
            int fret = box.Frets[stringIndex];
            if (fret > 0 && (fret < FirstFret || fret >= FirstFret + ChordBox.ShownFrets))
            {
                return OutsideSentence(box.Frets, stringIndex);
            }
        }

        bool isBarreOutside = Barre < FirstFret || Barre >= FirstFret + ChordBox.ShownFrets;
        return isBarreOutside ? $"The barre on fret {Barre} is outside the {ChordBox.ShownFrets} frets that start at fret {FirstFret}." : "";
    }

    /// <summary>The one line "Looks like: Am" for the dots now, or the words that say no chord fits (a chord needs at least three different notes).</summary>
    public string LooksLike()
    {
        var pitches = PlayedPitches();
        bool useFlats = ChordBuilderTool.UsesFlatsAt(beat.Voice.Bar, ChordBuilderTool.SongKey(staff.Track.Score).UseFlats);
        string? name = ChordFit.NameOf(pitches, useFlats);
        return name is null ? "Looks like: no known chord" : $"Looks like: {name}";
    }

    /// <summary>The sounding pitch of each played string, lowest first.</summary>
    private List<int> PlayedPitches() =>
        [.. Enumerable.Range(0, StringCount).Where(index => frets[index] >= 0).Select(index => StaffPitch.OpenPitch(staff, index + 1) - (int)staff.TranspositionPitch + frets[index])];

    /// <summary>"Hear": a short MIDI of the played strings together, on the track's own instrument; null when no string is played.</summary>
    public byte[]? HearMidi() => PlayedPitches() is { Count: > 0 } pitches ? EditorPlayback.PreviewPitchesMidi(staff.Track, pitches, tick: beat.Voice.Bar.MasterBar.Start + beat.PlaybackStart) : null;
}

/// <summary>Opens the Chord box window on the beat under the cursor (or the first selected beat) and writes its box on the selected beats.</summary>
public static class ChordBoxTool
{
    /// <summary>The id of the tool; the runner shows the window for it instead of a settings dialog.</summary>
    public const string Id = "chord-box";

    /// <summary>The tool's group in the Tools menus.</summary>
    public const string Group = ChordNameTool.Group;

    /// <summary>The window's state for the first beat, or null with the sentence that says why there is none.</summary>
    public static ChordBoxWindowState? Open(EditorScreen screen, out string problem)
    {
        problem = "";
        var positions = ChordNameTool.Positions(screen);
        if (positions.Count == 0)
        {
            problem = "Place the cursor on a beat first.";
            return null;
        }

        var beat = positions.Select(position => Selection.Find(screen.Score, position)).FirstOrDefault(found => found is { IsEmpty: false });
        if (beat is null)
        {
            problem = "A chord box goes on a note or a rest.";
            return null;
        }

        if (!beat.Voice.Bar.Staff.IsStringed)
        {
            problem = "A chord box needs a track with strings.";
            return null;
        }

        return new ChordBoxWindowState(beat, screen.ConcertPitch);
    }

    /// <summary>Writes the window's box on the selected beats as one undo step.</summary>
    public static EditResult Write(EditorScreen screen, ChordBoxWindowState state) =>
        screen.Apply(new SetChordBoxCommand([.. ChordNameTool.Positions(screen).Select(position => new SelectedItem(position, null))], state.ToBox()));
}
