using System.ComponentModel;
using System.Windows.Data;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.App.ViewModels;

/// <summary>One chord type of the Stamp tool's drop-down, with the family it is listed under (FR-I14).</summary>
public sealed record StampChordItem(string Family, string Name)
{
    /// <summary>What a screen reader reads for the line of the list.</summary>
    public override string ToString() => Name;
}

/// <summary>
/// The scale, the chord stamp and the chord names of the piano roll (FR-I01 to I03, FR-B16, FR-B20, FR-B32, FR-I12 to I16): the choices are kept in the
/// settings, the scale is lit by the painter, Scale lock and the stamp's chord go to <see cref="RollGestures"/> (which hold the rules), and the status line names chords.
/// </summary>
public sealed partial class PianoRollViewModel
{
    private const string ScaleOffChoice = "Off";
    private const string ScaleFollowChoice = "Song key";
    private const string ChordNameStart = "Chord ";
    private const string SelectionChordEnd = " (selected notes)";

    private static readonly IReadOnlyList<string> RootNames = [.. Enumerable.Range(0, KeyNames.KeyCount).Select(KeyNames.PitchClassNameBothWays)];

    private RollScaleView? scaleView;
    private bool isScaleViewStale = true;

    // ----- Scale -----

    /// <summary>The words of the Scale drop-down: no scale, the song's key, then every scale of the list (the built-in ones and "My scales").</summary>
    public IReadOnlyList<string> ScaleChoices => [ScaleOffChoice, ScaleFollowChoice, .. ScaleCatalog.Names, ScaleCatalog.MyScalesLine];

    /// <summary>The last line of the Scale list was chosen: the view opens the My scales window.</summary>
    public event Action? MyScalesPicked;

    /// <summary>
    /// My scales closed: the Scale list is read again, so a scale saved or renamed there is offered and a deleted one is not. A chosen scale that is gone
    /// falls back to Song key, with a sentence, instead of lighting nothing.
    /// </summary>
    public void RefreshScaleChoices()
    {
        var settings = editorSettings();
        if (settings.RollScaleMode == RollScaleMode.Chosen && ScaleCatalog.Find(settings.RollScaleName) is { } found)
        {
            settings.RollScaleName = found.Name; // its spelling of now, or the box finds no line with it
        }

        OnPropertyChanged(nameof(ScaleChoices));
        if (settings.RollScaleMode != RollScaleMode.Chosen)
        {
            OnPropertyChanged(nameof(ScaleChoice));
            return;
        }

        if (ScaleCatalog.Find(settings.RollScaleName) is not null)
        {
            // The scale of this name may have other notes now: the roll reads it again.
            ScaleChanged();
            return;
        }

        string goneName = settings.RollScaleName;
        settings.RollScaleMode = RollScaleMode.FollowSong;
        ScaleChanged();
        host.ShowNotice($"The scale {goneName} is gone, so the roll uses {ScaleFollowChoice}.");
    }

    public IReadOnlyList<string> ScaleRoots => RootNames;

    public string ScaleChoice
    {
        get => editorSettings().RollScaleMode switch
        {
            RollScaleMode.Off => ScaleOffChoice,
            RollScaleMode.FollowSong => ScaleFollowChoice,
            _ => editorSettings().RollScaleName,
        };
        set
        {
            if (value is null)
            {
                return;
            }

            if (value == ScaleCatalog.MyScalesLine)
            {
                OnPropertyChanged(nameof(ScaleChoice)); // the box goes back to the choice from before
                MyScalesPicked?.Invoke();
                return;
            }

            var settings = editorSettings();
            settings.RollScaleFromGuess = false;
            settings.RollScaleMode = value == ScaleOffChoice ? RollScaleMode.Off : value == ScaleFollowChoice ? RollScaleMode.FollowSong : RollScaleMode.Chosen;
            if (settings.RollScaleMode == RollScaleMode.Chosen)
            {
                settings.RollScaleName = value;
            }

            ScaleChanged();
        }
    }

    /// <summary>The root note of a chosen scale, by its name (C, C#, ...).</summary>
    public string ScaleRoot
    {
        get => RootNames[KeyNames.Modulo(editorSettings().RollScaleRoot, KeyNames.KeyCount)];
        set
        {
            int root = RootNames.ToList().IndexOf(value);
            if (root >= 0)
            {
                editorSettings().RollScaleRoot = root;
                editorSettings().RollScaleFromGuess = false;
                ScaleChanged();
            }
        }
    }

    /// <summary>The root drop-down shows only for a chosen scale; the song's key brings its own root.</summary>
    public bool ShowsScaleRoot => editorSettings().RollScaleMode == RollScaleMode.Chosen;

    public bool CanUseScale => !IsDrumTrack;

    /// <summary>Scale lock needs a scale to lock to (BR-GC19: not on drums).</summary>
    public bool CanLockScale => !IsDrumTrack && editorSettings().RollScaleMode != RollScaleMode.Off;

    public bool IsScaleLocked
    {
        get => editorSettings().RollScaleLock;
        set
        {
            editorSettings().RollScaleLock = value;
            saveSettings();
            OnPropertyChanged();
        }
    }

    private void ScaleChanged()
    {
        saveSettings();
        isScaleViewStale = true;
        OnPropertyChanged(nameof(ScaleChoice));
        OnPropertyChanged(nameof(ScaleRoot));
        OnPropertyChanged(nameof(ShowsScaleRoot));
        OnPropertyChanged(nameof(CanLockScale));
        AfterScaleOrSongRead();
        needsPaint = true;
        Update();
    }

    /// <summary>What the painter lights up: nothing on a drum staff (BR-GC19) or without a scale; the scale of the song's key bar by bar, or the chosen one.</summary>
    private RollScaleView? CurrentScaleView()
    {
        if (isScaleViewStale)
        {
            isScaleViewStale = false;
            scaleView = BuildScaleView();
        }

        return IsDrumTrack ? null : scaleView;
    }

    private RollScaleView? BuildScaleView()
    {
        var settings = editorSettings();
        if (screen is null)
        {
            return null;
        }

        if (settings.RollScaleMode == RollScaleMode.FollowSong)
        {
            return RollScaleView.Following(screen.Score);
        }

        var chosen = settings.RollScaleMode == RollScaleMode.Chosen ? RollScale.FromName(settings.RollScaleName, settings.RollScaleRoot) : null;
        return chosen is null ? null : RollScaleView.Of(chosen);
    }

    /// <summary>The scale Scale lock keeps notes in at a tick: the lit scale there; null when the lock is off, nothing is lit or the staff is a drum staff.</summary>
    private RollScale? ScaleLockAt(long tick)
    {
        if (!IsScaleLocked || IsDrumTrack || Model is null)
        {
            return null;
        }

        return CurrentScaleView()?.ScaleAt(Model.Time.BarAt(tick));
    }

    /// <summary>Up and Down (Ctrl: an octave): the selected notes move; with Scale lock on they go to the next scale note (FR-I03, BR-GL40).</summary>
    private RollKeyEdit MoveInPitch(int semitones)
    {
        var selection = SelectedNotes();
        var first = selection.Select(Model!.Find).OfType<RollNote>().OrderBy(note => note.Start).FirstOrDefault();
        var scale = first is null ? null : ScaleLockAt(first.WrittenStart);
        if (scale is null)
        {
            return RollKeyEdits.MoveInPitch(Model, selection, KeyContext(), semitones, MoveRun());
        }

        return RollKeyEdits.MoveInScale(screen!.Score, Model, selection, semitones, scale);
    }

    // ----- Stamp -----

    /// <summary>The chord types of the Stamp drop-down, grouped by family (FR-I14).</summary>
    public ICollectionView StampChordItems { get; } = StampChordView();

    public IReadOnlyList<string> StampInversions => RollStampChoices.InversionNames;

    public IReadOnlyList<string> StampVoicings { get; } = [.. RollStampChoices.Voicings.Select(entry => entry.Name)];

    public string StampChordName
    {
        get => RollStampChoices.TypeNamed(editorSettings().RollStampChord).Name;
        set
        {
            editorSettings().RollStampChord = RollStampChoices.TypeNamed(value).Name;
            StampChanged(nameof(StampChordName));
        }
    }

    public string StampInversion
    {
        get => RollStampChoices.InversionNames[Math.Clamp(editorSettings().RollStampInversion, 0, RollStampChoices.InversionNames.Count - 1)];
        set
        {
            editorSettings().RollStampInversion = RollStampChoices.InversionNamed(value);
            StampChanged(nameof(StampInversion));
        }
    }

    public string StampVoicing
    {
        get => RollStampChoices.NameOf(editorSettings().RollStampVoicing);
        set
        {
            editorSettings().RollStampVoicing = RollStampChoices.VoicingNamed(value);
            StampChanged(nameof(StampVoicing));
        }
    }

    public bool IsStampTool
    {
        get => Tool == RollTool.Stamp;
        set => ChooseTool(RollTool.Stamp, value);
    }

    /// <summary>The Stamp places chords of pitches; a drum staff has none, so its button is off (BR-GC19 style).</summary>
    public bool CanUseStamp => !IsDrumTrack;

    public string StampToolTip => EditorKeys.WithKey(IsDrumTrack ? "Stamp: chords cannot be placed on a drum track." : "Stamp: click to place a whole chord. Pick its type, inversion and voicing at the end of the tool bar. Enter places it at the mouse.", EditorAction.RollStamp);

    private static ListCollectionView StampChordView()
    {
        var items = RollChordStamp.Families.SelectMany(family => family.Types.Select(type => new StampChordItem(family.Name, type.Name))).ToList();
        var view = new ListCollectionView(items);
        view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(StampChordItem.Family)));
        return view;
    }

    private void StampChanged(string name)
    {
        saveSettings();
        OnPropertyChanged(name);
    }

    /// <summary>The chord, inversion, voicing and the guitar's strings for the stamp, and the scale the lock keeps notes in (BR-GL39).</summary>
    private void ShareStampWith(RollGestures roll)
    {
        var settings = editorSettings();
        roll.StampChord = RollStampChoices.TypeNamed(settings.RollStampChord);
        roll.StampInversion = settings.RollStampInversion;
        roll.StampVoicing = settings.RollStampVoicing;
        roll.StampBass = settings.RollStampBass;
        roll.StampPreviews = settings.RollStampPreview;
        roll.StampStaff = screen!.Score.Tracks[ModelTrack].Staves[StaffIndex];
        roll.ScaleLock = ScaleLockAt(RollHitTest.At(Model!, View, lastPoint.X, lastPoint.Y).Tick);
    }

    /// <summary>S: the Stamp tool, unless the track is a drum track.</summary>
    private bool ChooseStampByKey()
    {
        if (CanUseStamp)
        {
            ChooseTool(RollTool.Stamp, true);
        }

        return true;
    }

    /// <summary>Enter with the Stamp tool: the chord is placed where the mouse is (FR-B32). With another tool it selects the note under the cursor.</summary>
    private bool PlaceStampByKey()
    {
        if (Tool != RollTool.Stamp)
        {
            return SelectNoteAtCursor();
        }

        if (ReadyGestures().StampPitchAtPointer() is { } pitch)
        {
            ChangeToStaffOfHand(pitch, View.TickAt(lastPoint.X));
        }

        // Asked before the chord is placed: a click plays it while the speaker is on, and so does Enter.
        var pitches = ReadyGestures().StampPitchesAtPointer();
        if (ReadyGestures().PlaceStampAtPointer() is { } edit && ApplyToEditor(edit.Command) && editorSettings().RollStampPreview)
        {
            host.HearChord(ModelTrack, [.. pitches], ReadyGestures().PointerTick);
        }

        return true;
    }

    /// <summary>Esc: with the Stamp tool the chord outline goes away until the mouse moves (FR-B32); then the selection is cleared as usual.</summary>
    private bool CancelByKey()
    {
        bool isStamping = Tool == RollTool.Stamp && !IsDrumTrack;
        if (isStamping)
        {
            var roll = ReadyGestures();
            roll.CancelStamp();
            ShowFeedback(roll.Feedback);
        }

        return ClearSelectionByKey() || isStamping;
    }

    // ----- Chord names -----

    /// <summary>The name of the chord of the selected notes, else of the notes at the play line (or the cursor), for the status line (FR-I12, FR-I13); "" when there is none.</summary>
    private string ChordStatusText()
    {
        if (Model is null || screen is null || IsDrumTrack)
        {
            return "";
        }

        var selected = SelectedNotes();
        if (selected.Count > 1)
        {
            var found = selected.Select(Model.Find).OfType<RollNote>().ToList();
            if (found.Count == 0)
            {
                return "";
            }

            long start = found.Min(note => note.WrittenStart);
            string selectionName = RollChordNames.NameOfSelection(Model, selected, KeySignatureAt(start));
            return selectionName.Length == 0 ? "" : ChordNameStart + selectionName + SelectionChordEnd;
        }

        long tick = playTick ?? CursorTick();
        // The play line stands on a sounding place, the cursor on a written one.
        string name = playTick is null
            ? RollChordNames.NameAtCursor(Model, tick, KeySignatureAt(tick))
            : RollChordNames.NameAt(Model, tick, KeySignatureAt(tick));
        return name.Length == 0 ? "" : ChordNameStart + name;
    }

    /// <summary>The key signature (sharps +, flats -) of the bar at the tick, so a chord is spelled with flats in a key with flats.</summary>
    private int KeySignatureAt(long tick)
    {
        var bars = screen!.Score.MasterBars;
        int bar = Model!.Time.BarAt(tick);
        return bar >= 0 && bar < bars.Count ? (int)bars[bar].KeySignature : 0;
    }

    private void NotifyTrackKindChanged()
    {
        OnPropertyChanged(nameof(CanUseStamp));
        OnPropertyChanged(nameof(CanUsePoint));
        OnPropertyChanged(nameof(PointToolTip));
        NotifyToolChanged();
        NotifyBendLimitChanged();
        OnPropertyChanged(nameof(StampToolTip));
        OnPropertyChanged(nameof(CanUseCutAndBrush));
        OnPropertyChanged(nameof(CutToolTip));
        OnPropertyChanged(nameof(BrushToolTip));
        OnPropertyChanged(nameof(CanUseScale));
        OnPropertyChanged(nameof(CanLockScale));
    }
}
