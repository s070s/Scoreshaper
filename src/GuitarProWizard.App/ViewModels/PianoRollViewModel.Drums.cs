using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.App.ViewModels;

/// <summary>
/// The drum rows and the hearing of the piano roll: after every read of the notes it builds the rows of a drum track (FR-R01, FR-R16, BR-GC28) and gives
/// them to the viewport; a click on a key or a drum name plays it (FR-A04, FR-C12, FR-R15); a pad of the Percussion pane puts a hit at the cursor (FR-R14).
/// The rules are in <see cref="RollDrumRows"/> and <see cref="RollKeyEdits"/>; this part only connects them to the Editor.
/// </summary>
public sealed partial class PianoRollViewModel
{
    private const string HideEmptyDrumRowsLabel = "Hide empty rows";
    private const string StopAllSoundLabel = "Stop all sound";

    /// <summary>Builds the rows again from the notes just read: a drum view (BR-GC28) gets its rows, any other track none.</summary>
    private void UpdateDrumRows()
    {
        var staff = screen!.Score.Tracks[ModelTrack].Staves[StaffIndex];
        View.DrumRows = RollDrumRows.IsDrumView(staff) ? RollDrumRows.Build(staff, Model!, editorSettings().RollHideEmptyDrumRows) : null;
    }

    /// <summary>The roll's menu lines about what is shown and heard: the drum rows switch on a drum track (FR-R16), and Stop all sound (FR-M16).</summary>
    private void AddViewLines(List<RollMenuLine> lines)
    {
        if (IsDrumTrack)
        {
            lines.Add(new RollMenuLine(HideEmptyDrumRowsLabel, IsChecked: editorSettings().RollHideEmptyDrumRows, Run: ToggleHideEmptyDrumRows));
        }

        AddWrittenPitchLine(lines);
        AddColourAndLaneLines(lines);
        AddKeyAndScaleLines(lines);
        AddKeyboardLines(lines);
        lines.Add(new RollMenuLine(StopAllSoundLabel, Run: host.StopAllSound));
        AddHelpLines(lines);
    }

    private void ToggleHideEmptyDrumRows()
    {
        var settings = editorSettings();
        settings.RollHideEmptyDrumRows = !settings.RollHideEmptyDrumRows;
        saveSettings();
        if (Model is null || screen is null)
        {
            return;
        }

        UpdateDrumRows();
        needsPaint = true;
        Update();
    }

    /// <summary>
    /// A pad of the Percussion pane was clicked (FR-R14): when the roll shows the active drum track and has a row for the drum, a hit of one grid step goes at
    /// the cursor and is heard. False when the pane should do it as before: no roll, another track, no row for the drum, or a hit there already (the click takes it off).
    /// </summary>
    public bool AddDrumHitAtCursor(int sound)
    {
        bool isRollOnActiveDrums = isShown && Model is not null && screen is not null && IsDrumTrack && ModelTrack == screen.Cursor.Track;
        if (!isRollOnActiveDrums || View.DrumRows!.SlotOf(sound) is null)
        {
            return false;
        }

        long tick = CursorTick();
        bool hasHit = RollKeyEdits.EditedNotes(Model!).Any(note => note.Start == tick && note.Pitch == sound);
        if (hasHit)
        {
            return false;
        }

        ApplyKeyEdit(RollKeyEdits.Insert(Model!, KeyContext(), tick, sound, host.PencilTicks), hearsOwnVelocity: false);
        return true;
    }

    // ----- Hearing -----

    /// <summary>A click on a piano key or a drum name plays that row (FR-A04, FR-C12, FR-R15). True when the click was on a key; the key column has no gesture.</summary>
    private bool HearKeyAt(double x, double y, RollButton button)
    {
        if (Model is null || button != RollButton.Left)
        {
            return false;
        }

        var hit = RollHitTest.At(Model, View, x, y);
        if (hit.Kind != RollHitKind.KeyColumn)
        {
            return false;
        }

        if (hit.Pitch >= 0)
        {
            Hear([hit.Pitch], null, isRequested: true);
        }

        return true;
    }

    /// <summary>Plays the pitches together with the track's sound, the drum sounds of a drum track on channel 10; <paramref name="velocity"/> null is the usual preview loudness (FR-C13).</summary>
    private void Hear(IReadOnlyList<int> pitches, int? velocity, bool isRequested = false)
    {
        if (pitches.Count > 0 && ModelTrack >= 0)
        {
            host.HearPitches(ModelTrack, pitches, IsDrumTrack, velocity, isRequested);
        }
    }
}
