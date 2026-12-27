using CommunityToolkit.Mvvm.Input;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.App.ViewModels;

/// <summary>
/// The Stamp's extras and the side tool bar of the roll: the wheel that changes the chord (FR-B17), the bass note mode (FR-B18), hearing the chord before it is
/// placed (FR-B21), the chord preview switch (FR-B33) and the strip of one-click tool buttons (FR-B27, FR-J06). <see cref="RollStampChoices"/>,
/// <see cref="RollGestures"/> and <see cref="RollSideBar"/> hold the rules; this part only connects them to the settings and the Editor.
/// </summary>
public sealed partial class PianoRollViewModel
{
    private const string CannotHearChord = "Put the mouse over the roll's grid where the chord would go, then choose this again.";
    private const string NoChordOnDrums = "Chords cannot be placed on a drum track.";

    public IReadOnlyList<string> StampBassModes { get; } = [.. RollStampChoices.BassModes.Select(entry => entry.Name)];

    /// <summary>The Stamp places its whole chord, only its bass note, or the chord with a bass note below (FR-B18).</summary>
    public string StampBassMode
    {
        get => RollStampChoices.NameOf(editorSettings().RollStampBass);
        set
        {
            editorSettings().RollStampBass = RollStampChoices.BassModeNamed(value);
            StampChanged(nameof(StampBassMode));
        }
    }

    /// <summary>The speaker button of the Stamp: on, a placed chord is played (FR-B33). The choice is kept in the settings.</summary>
    public bool IsStampPreviewOn
    {
        get => editorSettings().RollStampPreview;
        set
        {
            editorSettings().RollStampPreview = value;
            StampChanged(nameof(IsStampPreviewOn));
        }
    }

    /// <summary>The strip of one-click buttons at the right edge of the roll (FR-B27).</summary>
    public IReadOnlyList<RollSideButton> SideButtons => RollSideBar.ButtonsFor(editorSettings().RollSideBarButtons);

    // ----- The wheel -----

    private readonly WheelNotches stampWheel = new();

    /// <summary>
    /// With the Stamp tool the wheel over the grid changes the chord instead of scrolling (FR-B17): wheel the type, Shift the inversion, Ctrl the family; Alt keeps
    /// zooming the pitch. The song is not changed. True when the wheel was used.
    /// </summary>
    private bool ChangeStampByWheel(int delta, double x, double y, bool shift, bool ctrl, bool alt)
    {
        bool isOnGrid = x >= RollViewport.KeyColumnWidth && y >= RollViewport.RulerHeight;
        if (delta == 0 || alt || !isOnGrid || Tool != RollTool.Stamp || IsDrumTrack || Model is null || screen is null)
        {
            return false;
        }

        // Wheel up goes to the chord before, wheel down to the chord after, like a list; the wheel is used also before a full notch.
        int steps = -stampWheel.Add(delta, (shift, ctrl));
        if (steps == 0)
        {
            return true;
        }

        var settings = editorSettings();
        var (type, inversion) = RollStampChoices.Wheel(RollStampChoices.TypeNamed(settings.RollStampChord), settings.RollStampInversion, steps, shift, ctrl);
        if (type.Name == settings.RollStampChord && inversion == settings.RollStampInversion)
        {
            return true;
        }

        settings.RollStampChord = type.Name;
        settings.RollStampInversion = inversion;
        saveQuickly();
        OnPropertyChanged(nameof(StampChordName));
        OnPropertyChanged(nameof(StampInversion));

        // The chord outline under the mouse and its name follow at once.
        var roll = ReadyGestures();
        MoveGesture(roll, x, y, lastModifiers);
        return true;
    }

    // ----- Hear before placing -----

    /// <summary>Plays the chord the Stamp would place where the mouse last was on the grid (FR-B21), with the chord preview on or off.</summary>
    EditResult IRollViewHost.HearStampChord()
    {
        if (RollRefusal() is { Length: > 0 } refusal)
        {
            return EditResult.Refused(refusal);
        }

        if (IsDrumTrack)
        {
            return EditResult.Refused(NoChordOnDrums);
        }

        var pitches = ReadyGestures().StampPitchesAtPointer();
        if (pitches.Count == 0)
        {
            return EditResult.Refused(CannotHearChord);
        }

        string problem = host.HearChord(ModelTrack, pitches);
        return problem.Length == 0 ? EditResult.Done([]) : EditResult.Refused(problem);
    }

    // ----- Side tool bar -----

    /// <summary>The Side buttons tool: the strip shows these buttons from now on, and the choice is kept in the settings (FR-B27).</summary>
    EditResult IRollViewHost.SetSideBarButtons(IReadOnlyList<string> ids)
    {
        editorSettings().RollSideBarButtons = [.. ids];
        saveSettings();
        OnPropertyChanged(nameof(SideButtons));
        return isShown ? EditResult.Done([]) : EditResult.Done([]) with { Message = "The side buttons are kept." + KeySentences.AppliesInRoll };
    }

    /// <summary>A button of the side tool bar: the tool runs on the selected notes with its last settings, like its menu line.</summary>
    [RelayCommand]
    private void RunSideButton(RollSideButton? button)
    {
        if (button is null)
        {
            return;
        }

        RollSideBar.Run(button, host.RunRollTool, host.RunTool);
    }
}
