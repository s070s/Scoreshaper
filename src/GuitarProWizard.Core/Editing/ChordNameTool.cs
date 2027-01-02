using AlphaTab.Model;
using GuitarProWizard.Core.Maps;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The name of a chord written above a beat (Guitar Pro's chord name): up to <see cref="MostCharacters"/> characters, one line. The first letter of a note name is
/// made a capital, and "-" (or "N.C.") is the no-chord mark <see cref="NoChord"/>. A name the chord tools (<see cref="BarChords"/>) cannot read is still kept as typed.
/// </summary>
public static class ChordName
{
    public const int MostCharacters = 24;

    /// <summary>The name of a beat with no chord, written above the staff as typed.</summary>
    public const string NoChord = "N.C.";

    private const string DashWord = "-";

    /// <summary>"" when the text may be a chord name (an empty one is good: it takes the name off), else the plain sentence that says why not.</summary>
    public static string Problem(string text)
    {
        if (text.Any(char.IsControl))
        {
            return "The chord name is one line: it cannot have line breaks, tabs or other control characters.";
        }

        return text.Trim().Length > MostCharacters ? $"The chord name can have at most {MostCharacters} characters; this one has {text.Trim().Length}." : "";
    }

    /// <summary>The name as it is stored: trimmed, "-" and "n.c." written as <see cref="NoChord"/>, and a first letter from a to g made a capital, also after a slash ("am7" is "Am7", "c/g" is "C/G"). A chord typed
    /// with letters of another keyboard that look the same is stored in Latin letters, so the tools and Transpose know it.</summary>
    public static string Normalised(string typed)
    {
        string name = typed.Trim();
        if (name == DashWord || name.Equals(NoChord, StringComparison.OrdinalIgnoreCase) || name.Equals("N.C", StringComparison.OrdinalIgnoreCase))
        {
            return NoChord;
        }

        string latin = WithCapitals(LookAlikeLetters.ToLatin(name));
        return BarChords.Parse(latin) is not null || ChordNames.RootClass(latin) is not null ? latin : WithCapitals(name);
    }

    private static string WithCapitals(string name)
    {
        name = name.Length > 0 && name[0] is >= 'a' and <= 'g' ? char.ToUpperInvariant(name[0]) + name[1..] : name;
        int slash = name.IndexOf('/');
        return slash >= 0 && slash + 1 < name.Length && name[slash + 1] is >= 'a' and <= 'g' ? name[..(slash + 1)] + char.ToUpperInvariant(name[slash + 1]) + name[(slash + 2)..] : name;
    }

    /// <summary>Whether the chord tools read this name as a chord (the no-chord mark is a mark, not a chord, and needs no warning).</summary>
    public static bool IsReadByTools(string name) => name == NoChord || BarChords.Parse(name) is not null;

    /// <summary>What the sentence about an unread name adds when Transpose cannot move it either; "" when it can.</summary>
    internal static string TransposeWords(string name) => ChordNames.Transpose(name, 1, false) == name ? ", and Transpose leaves it as it is" : "";
}

/// <summary>
/// Puts a chord name on every selected beat that has notes, or takes the name off (an empty name), as one undo step named "Add chord name Am7", "Change chord name Am7"
/// or "Delete chord name". The name is the beat's own (<see cref="Beat.ChordId"/> and the staff's chord list): a name alone is a chord with no diagram; a beat that has
/// a chord diagram (chord box) keeps it, with the new name; an empty name deletes the name and its box together. A name the chord tools cannot read is kept as typed and the result says so. Beats with no notes are skipped (the writer
/// would drop their name) and named.
/// </summary>
public sealed class SetChordNameCommand(IReadOnlyList<SelectedItem> items, string typedName) : IEditCommand
{
    private readonly List<(Beat Beat, string? ChordId)> before = [];
    private readonly List<(Staff Staff, string Id)> addedChords = [];
    private string name = "Chord name";

    public string Description => name;

    public EditResult Apply(Score score)
    {
        string problem = ChordName.Problem(typedName);
        var beats = new List<Beat>();
        problem = problem.Length > 0 ? problem : ChordWriting.CollectBeats(score, items, beats);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        string chordName = ChordName.Normalised(typedName);
        // A written rest keeps its name in a Guitar Pro save; empty space does not.
        var written = beats.Where(beat => !beat.IsEmpty).ToList();
        if (written.Count == 0)
        {
            return EditResult.Refused("A chord name goes on a note or a rest.");
        }

        var changing = written.Where(beat => WouldChange(beat, chordName)).ToList();
        if (changing.Count == 0)
        {
            return EditResult.Refused(chordName.Length == 0 ? "These beats have no chord name to delete." : "These beats have this chord name already.");
        }

        name = Named(changing, chordName);
        // Counted before the write: an empty name takes the box off with it.
        int boxes = chordName.Length == 0 ? changing.Count(HasShownBox) : 0;
        before.Clear();
        addedChords.Clear();
        // A song has one chord at a place: another track that shows the old name there gets the new one too.
        var besides = chordName.Length == 0 ? [] : changing.SelectMany(MapChordNames.SameNameBeside).Except(changing).ToList();
        foreach (var beat in changing.Concat(besides))
        {
            before.Add((beat, beat.ChordId));
            beat.ChordId = chordName.Length == 0 ? null : ChordIdFor(beat, chordName); // the chord box goes with the name
        }

        string removed = boxes == 0 ? "" : $"Took the chord name off {RemovedWords(changing.Count, boxes)}.";
        string message = string.Join(" ", new[] { removed, MessageFor(chordName, beats.Count - written.Count) }.Where(sentence => sentence.Length > 0));
        return new EditResult(true, message, changing.Select(beat => (int)beat.Voice.Bar.Index).Distinct().ToList());
    }

    public void Undo(Score score)
    {
        foreach (var (beat, chordId) in before)
        {
            beat.ChordId = chordId;
        }

        foreach (var (staff, id) in addedChords)
        {
            staff.Chords!.Delete(id);
        }
    }

    /// <summary>True when the selected notes and rests all have this name already (for an empty name: have none), so there is nothing to write.</summary>
    public static bool HasNothingToChange(Score score, IReadOnlyList<SelectedItem> items, string typedName)
    {
        var beats = new List<Beat>();
        if (ChordName.Problem(typedName).Length > 0 || ChordWriting.CollectBeats(score, items, beats).Length > 0)
        {
            return false;
        }

        string chordName = ChordName.Normalised(typedName);
        var written = beats.Where(beat => !beat.IsEmpty).ToList();
        return written.Count > 0 && !written.Any(beat => WouldChange(beat, chordName));
    }

    internal static bool HasShownBox(Beat beat) => ChordBox.ShownOn(beat) is not null;

    /// <summary>"3 beats, with 2 chord boxes"; without the second part when no box goes.</summary>
    internal static string RemovedWords(int beats, int boxes)
    {
        string where = beats == 1 ? "1 beat" : $"{beats} beats";
        string with = boxes == 1 ? "1 chord box" : $"{boxes} chord boxes";
        return boxes == 0 ? where : $"{where}, with {with}";
    }

    // An empty name also takes off a diagram that has no name.
    internal static bool WouldChange(Beat beat, string chordName) =>
        chordName.Length == 0
            ? !string.IsNullOrEmpty(beat.Chord?.Name) || ChordWriting.HasDiagram(beat.Chord)
            : (beat.Chord?.Name ?? "") != chordName;

    private static string Named(List<Beat> changing, string chordName)
    {
        if (chordName.Length == 0)
        {
            return "Delete chord name";
        }

        bool hadName = changing.Any(beat => !string.IsNullOrEmpty(beat.Chord?.Name));
        return $"{(hadName ? "Change" : "Add")} chord name {chordName}";
    }

    private static string MessageFor(string chordName, int skippedEmpty)
    {
        var parts = new List<string>();
        if (chordName.Length > 0 && !ChordName.IsReadByTools(chordName))
        {
            parts.Add($"The chord tools do not read \"{chordName}\" as a chord, so they will ignore it{ChordName.TransposeWords(chordName)}; it is kept as typed.");
        }

        if (skippedEmpty > 0)
        {
            parts.Add($"{Counts.Of(skippedEmpty, "beat", "is", "are")} empty space and got no name.");
        }

        return string.Join(" ", parts);
    }

    private string? ChordIdFor(Beat beat, string chordName) => ChordNaming.IdFor(beat, chordName, addedChords);
}

/// <summary>What the commands that write a beat's chord name share (the chord name window, Transpose and Paste).</summary>
internal static class ChordNaming
{
    private const string IdStart = "ss:";
    private const string BoxIdStart = "ss:box:";

    /// <summary>The end of the id of a chord box that was drawn for other strings than its track has now (the tuning changed after it was drawn).</summary>
    public const string BoxTuningFlag = ":tuning";

    /// <summary>
    /// The staff's chord of this name for the beat: its diagram (when it has one) with the new name, else a name alone; added to the staff the first time
    /// (and listed in <paramref name="added"/> so an undo can take it out).
    /// </summary>
    public static string IdFor(Beat beat, string chordName, List<(Staff Staff, string Id)> added)
    {
        var staff = beat.Voice.Bar.Staff;
        var old = beat.Chord;
        bool keepsDiagram = ChordWriting.HasDiagram(old);
        string id = keepsDiagram ? $"{IdStart}{chordName}:{beat.ChordId}" : IdStart + chordName;
        var wanted = keepsDiagram ? Renamed(old!, chordName) : new Chord { Name = chordName, ShowDiagram = false };
        return IdHolding(staff, id, wanted, added);
    }

    /// <summary>
    /// The id under which the staff's chord list holds this chord: <paramref name="wantedId"/>, or that with ":2", ":3" and so on when another chord stands
    /// there (a run that transposed the song renamed its chords and kept their ids). A chord the list does not hold yet is added and listed in
    /// <paramref name="added"/>.
    /// </summary>
    public static string IdHolding(Staff staff, string wantedId, Chord chord, List<(Staff Staff, string Id)> added)
    {
        string id = wantedId;
        for (int number = 2; staff.Chords is not null && staff.Chords.Has(id); number++)
        {
            if (IsSameChord(staff.Chords.Get(id)!, chord))
            {
                return id;
            }

            id = $"{wantedId}:{number}";
        }

        staff.AddChord(id, chord);
        added.Add((staff, id));
        return id;
    }

    /// <summary>Whether two chords have the same name and the same diagram (or both none).</summary>
    private static bool IsSameChord(Chord listed, Chord wanted)
    {
        bool hasDiagram = ChordWriting.HasDiagram(wanted);
        if (listed.Name != wanted.Name || ChordWriting.HasDiagram(listed) != hasDiagram)
        {
            return false;
        }

        return !hasDiagram || (listed.FirstFret == wanted.FirstFret && listed.Strings.SequenceEqual(wanted.Strings) && listed.BarreFrets.SequenceEqual(wanted.BarreFrets));
    }

    /// <summary>Adds the chord to the staff's chord list under a new id ("ss:box:" and the first free number, then <paramref name="suffix"/>), lists it in <paramref name="added"/> and returns the id: each beat has a chord box of its own.</summary>
    public static string AddBoxChord(Staff staff, Chord chord, List<(Staff Staff, string Id)> added, string suffix = "")
    {
        int number = 1;
        while (staff.Chords is not null && staff.Chords.Has($"{BoxIdStart}{number}{suffix}"))
        {
            number++;
        }

        string id = $"{BoxIdStart}{number}{suffix}";
        staff.AddChord(id, chord);
        added.Add((staff, id));
        return id;
    }

    /// <summary>A copy of the chord with another name.</summary>
    public static Chord Renamed(Chord chord, string chordName)
    {
        var copy = new Chord { Name = chordName, FirstFret = chord.FirstFret, ShowName = chord.ShowName, ShowDiagram = chord.ShowDiagram, ShowFingering = chord.ShowFingering };
        foreach (double fret in chord.Strings)
        {
            copy.Strings.Add(fret);
        }

        foreach (double fret in chord.BarreFrets)
        {
            copy.BarreFrets.Add(fret);
        }

        return copy;
    }
}

/// <summary>
/// The settings and the run of the Chord name window (Note menu): a typed name (or one already used in the song) for the selected notes and rests, or the beat
/// under the cursor. "Next" goes on to the next beat that has notes and opens the window again, so the names of a song can be typed one after another.
/// </summary>
public static class ChordNameTool
{
    /// <summary>The group of the tool in the Tools menus.</summary>
    public const string Group = "Text";

    internal const string NameKey = "name";
    internal const string UsedKey = "used";
    internal const string NextKey = "next";

    private const int MostBeatsToStep = 100000;

    /// <summary>The settings of the window.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Text(NameKey, "Name", "", ChordName.Problem).Explained("Such as Am7, F#m7b5 or C/G. \"-\" or N.C. means no chord. Leave it empty (and the list below empty) to take the name off."),
        ToolField.SongChoice(UsedKey, "Names in this song").Explained("Choose a name that is written already; it replaces the beat's own name in the Name box, but a name you type wins."),
        ToolField.Toggle(NextKey, "Then go to the next beat with notes", false).Explained("After OK the window opens again on the next beat that has notes."),
    ];

    /// <summary>The window never remembers what was typed: it always opens with the beat's own name.</summary>
    public static IReadOnlyList<string> ForgottenKeys { get; } = [.. Fields.Select(field => field.Key)];

    /// <summary>The window opens with the chord name of the first beat it will change.</summary>
    public static IReadOnlyList<(string Key, string Text)> StartWith(EditorScreen screen) =>
        [(NameKey, FirstBeat(screen)?.Chord?.Name ?? ""), (UsedKey, ""), (NextKey, ToolField.ToggleText(false))];

    /// <summary>The names already written above beats of the song, each once (the first choice is empty).</summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> SongChoices(EditorScreen screen)
    {
        var names = screen.Score.Tracks.SelectMany(track => track.Staves).SelectMany(staff => staff.Bars).SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats)
            .Select(beat => beat.Chord?.Name ?? "").Where(name => name.Length > 0).Distinct().Order(StringComparer.OrdinalIgnoreCase);
        return new Dictionary<string, IReadOnlyList<string>> { [UsedKey] = ["", .. names] };
    }

    public static string Preview(EditorScreen screen, ToolValues values)
    {
        string chosen = NameOf(screen, values);
        string problem = ChordName.Problem(chosen);
        if (problem.Length > 0)
        {
            return problem;
        }

        string name = ChordName.Normalised(chosen);
        var chosenBeats = Positions(screen).Select(position => Selection.Find(screen.Score, position)).OfType<Beat>().Where(beat => !beat.IsEmpty).ToList();
        // Taking a name off changes only the beats that have one.
        int beats = name.Length == 0 ? chosenBeats.Count(beat => SetChordNameCommand.WouldChange(beat, name)) : chosenBeats.Count;
        if (name.Length == 0 && beats == 0)
        {
            return "These beats have no chord name to delete.";
        }

        string where = beats == 1 ? "1 beat" : $"{beats} beats";
        if (name.Length == 0)
        {
            int boxes = chosenBeats.Count(SetChordNameCommand.HasShownBox);
            return $"Takes the chord name off {SetChordNameCommand.RemovedWords(beats, boxes)}.";
        }

        string reading = name == ChordName.NoChord ? "no chord" : ChordName.IsReadByTools(name) ? "a chord the tools read" : $"not a chord the tools read: they will ignore it{ChordName.TransposeWords(name)}";
        // The name typed is the one that sounds; a staff with a written pitch shows it moved.
        string keys = chosenBeats.Select(beat => WrittenKeySignature.BothKeys(beat.Voice.Bar, screen.ConcertPitch)).FirstOrDefault(line => line.Length > 0) ?? "";
        return $"Writes {name} ({reading}) above {where}. {keys}".TrimEnd();
    }

    public static EditResult Run(EditorScreen screen, ToolValues values)
    {
        // Going on through the song with the name left as it was, empty, must not take off a diagram that has no name.
        string chosen = NameOf(screen, values);
        bool isOnlyGoingOn = values.Flag(NextKey) && chosen.Trim().Length == 0
            && FirstBeat(screen)?.Chord is { } chord && string.IsNullOrEmpty(chord.Name) && ChordWriting.HasDiagram(chord);
        if (isOnlyGoingOn)
        {
            return EditResult.Done([]);
        }

        var positions = Positions(screen);
        if (positions.Count == 0)
        {
            return EditResult.Refused("Place the cursor on a beat first.");
        }

        List<SelectedItem> items = [.. positions.Select(position => new SelectedItem(position, null))];
        // Going on through the song: a beat that stays as it is is passed over, it is no refusal.
        if (values.Flag(NextKey) && SetChordNameCommand.HasNothingToChange(screen.Score, items, chosen))
        {
            return EditResult.Done([]);
        }

        return screen.Apply(new SetChordNameCommand(items, chosen));
    }

    /// <summary>Name from notes: the selected beats, or the beat under the cursor.</summary>
    public static EditResult RunNameFromNotes(EditorScreen screen, ToolValues values)
    {
        var positions = Positions(screen);
        return positions.Count == 0
            ? EditResult.Refused("Place the cursor on a beat first.")
            : screen.Apply(new NameFromNotesCommand([.. positions.Select(position => new SelectedItem(position, null))]));
    }

    /// <summary>After a name was written with Next ticked: the cursor goes to the next beat with notes and the window opens again there; null when Next is off or no beat with notes follows.</summary>
    public static IReadOnlyList<(string Key, string Text)>? GoOn(EditorScreen screen, ToolValues values)
    {
        if (!values.Flag(NextKey))
        {
            return null;
        }

        screen.Selection.Clear();
        for (int step = 0; step < MostBeatsToStep; step++)
        {
            screen.Cursor.NextBeat();
            if (screen.Cursor.IsAtEnd)
            {
                return null;
            }

            if (screen.Cursor.CurrentBeat?.Notes.Count > 0)
            {
                return [(NameKey, screen.Cursor.CurrentBeat.Chord?.Name ?? ""), (UsedKey, ""), (NextKey, ToolField.ToggleText(true))];
            }
        }

        return null;
    }

    /// <summary>The typed name, else the name picked from the song's list. The beat's own name, which the window put into the box, is not a typed one.</summary>
    private static string NameOf(EditorScreen screen, ToolValues values)
    {
        string typed = values.Text(NameKey);
        string picked = values.Text(UsedKey);
        bool isUntouched = typed.Trim().Length == 0 || typed == (FirstBeat(screen)?.Chord?.Name ?? "");
        return isUntouched && picked.Length > 0 ? picked : typed;
    }

    internal static List<BeatPosition> Positions(EditorScreen screen)
    {
        if (!screen.Selection.IsEmpty)
        {
            return [.. screen.Selection.ItemsInMusicOrder.Select(item => item.Position).Distinct()];
        }

        return screen.Cursor.Position is { } position ? [position] : [];
    }

    private static Beat? FirstBeat(EditorScreen screen) => Positions(screen).FirstOrDefault() is { } position ? Selection.Find(screen.Score, position) : null;
}

/// <summary>
/// Writes the chord name that fits the notes of each selected beat (<see cref="ChordFit.NameOf"/>), spelled with the sharps or flats of its bar (else of the song key), as one undo step named
/// "Name chord from notes". A beat whose notes fit no chord kind, or has no notes, is left as it is and counted in the result; when no beat fits, nothing changes and the
/// result says so in a plain sentence. With several beats a name stands only where the chord changes, as on a song sheet.
/// </summary>
public sealed class NameFromNotesCommand(IReadOnlyList<SelectedItem> items) : IEditCommand
{
    private const int FewestChordNotes = 3;

    private static List<Beat> InSongOrder(List<Beat> beats) =>
        [.. beats.OrderBy(beat => beat.Voice.Bar.Staff.Track.Index).ThenBy(beat => beat.Voice.Bar.Staff.Index)
            .ThenBy(beat => beat.Voice.Index).ThenBy(beat => beat.Voice.Bar.Index).ThenBy(beat => beat.Index)];

    private readonly List<(Beat Beat, string? ChordId)> before = [];
    private readonly List<(Staff Staff, string Id)> addedChords = [];

    public string Description => "Name chord from notes";

    public EditResult Apply(Score score)
    {
        var beats = new List<Beat>();
        string problem = ChordWriting.CollectBeats(score, items, beats);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        bool songUsesFlats = ChordBuilderTool.SongKey(score).UseFlats;
        var named = new List<(Beat Beat, string Name)>();
        var withNotes = beats.Where(beat => beat.Notes.Count > 0).ToList();
        // A drum's number is its sound, not a pitch.
        var pitched = withNotes.Where(beat => !beat.Voice.Bar.Staff.IsPercussion).ToList();
        if (withNotes.Count > 0 && pitched.Count == 0)
        {
            return EditResult.Refused("Drum hits have no chord name.");
        }

        // One chosen beat is asked for by itself and gets its name; in a run the chord that sounds already is not named again.
        bool isRun = beats.Count > 1;
        var sounding = new Dictionary<(Staff Staff, int Voice), string>();
        int repeated = 0;
        foreach (var beat in InSongOrder(pitched))
        {
            if (isRun && beat.Notes.All(note => note.IsTieDestination))
            {
                repeated++;
                continue;
            }

            // A muted note (x) is no tone of the chord.
            List<int> pitches = [.. beat.Notes.Where(note => !note.IsDead).Select(note => (int)note.RealValue)];
            // A bass note or an interval between two strums does not end the chord.
            if (isRun && pitches.Select(pitch => pitch % 12).Distinct().Count() < FewestChordNotes)
            {
                continue;
            }

            var voice = (beat.Voice.Bar.Staff, (int)beat.Voice.Index);
            string? name = ChordFit.NameOf(pitches, ChordBuilderTool.UsesFlatsAt(beat.Voice.Bar, songUsesFlats));
            if (name is null)
            {
                sounding.Remove(voice);
                continue;
            }

            if (isRun && sounding.GetValueOrDefault(voice) == name)
            {
                repeated++;
                continue;
            }

            sounding[voice] = name;
            named.Add((beat, name));
        }

        int unfitted = beats.Count - named.Count - repeated;
        if (named.Count == 0)
        {
            return EditResult.Refused(beats.Any(beat => beat.Notes.Count > 0)
                ? "No chord fits the selected notes, so no name was written. A chord needs at least three different notes."
                : "A chord name goes on a beat with notes. Select a beat with notes.");
        }

        var changing = named.Where(entry => (entry.Beat.Chord?.Name ?? "") != entry.Name).ToList();
        if (changing.Count == 0)
        {
            return EditResult.Refused("These beats have the chord names that fit their notes already.");
        }

        before.Clear();
        addedChords.Clear();
        foreach (var (beat, name) in changing)
        {
            before.Add((beat, beat.ChordId));
            beat.ChordId = ChordNaming.IdFor(beat, name, addedChords);
        }

        string left = unfitted == 0 ? "" : $"{unfitted} {(unfitted == 1 ? "beat has" : "beats have")} no notes or notes that fit no chord and got no name.";
        string repeats = repeated == 0 ? ""
            : $"{Counts.Of(repeated, "beat", "repeats the chord before it", "repeat the chord before them")} and got no name.";
        string message = string.Join(" ", new[] { repeats, left }.Where(sentence => sentence.Length > 0));
        return new EditResult(true, message, changing.Select(entry => (int)entry.Beat.Voice.Bar.Index).Distinct().ToList());
    }

    public void Undo(Score score)
    {
        foreach (var (beat, chordId) in before)
        {
            beat.ChordId = chordId;
        }

        foreach (var (staff, id) in addedChords)
        {
            staff.Chords!.Delete(id);
        }
    }
}
