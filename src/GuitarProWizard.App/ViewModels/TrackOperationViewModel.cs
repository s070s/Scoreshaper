using CommunityToolkit.Mvvm.ComponentModel;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App.ViewModels;

/// <summary>One row of the track operation list. Edits go straight into the wrapped settings row.</summary>
public sealed class TrackOperationViewModel : ObservableObject
{
    private string errorText = "";
    private bool copiesAreUnreadable;

    /// <param name="isTouched">False only for a row the buyer has just added; a row loaded from saved settings counts as touched.</param>
    public TrackOperationViewModel(TrackOperationSettings model, bool isTouched)
    {
        Model = model;
        IsTouched = isTouched;
    }

    public TrackOperationSettings Model { get; }

    private int number;

    /// <summary>The place in the list from 1: "1. Remove the tracks Drums". Set by the list; not a setting.</summary>
    public int Number
    {
        get => number;
        set => SetProperty(ref number, value);
    }

    /// <summary>
    /// True once the buyer has changed the operation or the tracks of this row (or when the row came from saved settings).
    /// A row just added has an empty Tracks box; that is shown as a problem only after this, so adding a row never opens with a red line.
    /// </summary>
    public bool IsTouched { get; private set; }

    public TrackOperationKind Kind
    {
        get => Model.Kind;
        set
        {
            if (SetProperty(Model.Kind, value, Model, (row, newValue) => row.Kind = newValue))
            {
                IsTouched = true;
                // The visible settings depend on the chosen operation.
                OnPropertyChanged(string.Empty);
            }
        }
    }

    public string Rule
    {
        get => Model.Rule;
        set
        {
            if (value == Model.Rule)
            {
                return;
            }

            // Marked before the change is announced, so the checks that follow already know the box was touched.
            IsTouched = true;
            SetProperty(Model.Rule, value, Model, (row, newValue) => row.Rule = newValue);
        }
    }

    public int Copies
    {
        get => Model.Copies;
        set => SetProperty(Model.Copies, value, Model, (row, newValue) => row.Copies = newValue);
    }

    /// <summary>True while the Copies box holds text that is not a whole number (the setting keeps its last good value); see NumberBoxCheck.</summary>
    public bool CopiesAreUnreadable
    {
        get => copiesAreUnreadable;
        set => SetProperty(ref copiesAreUnreadable, value);
    }

    public string ReplaceText
    {
        get => Model.ReplaceText;
        set => SetProperty(Model.ReplaceText, value, Model, (row, newValue) => row.ReplaceText = newValue);
    }

    public string WithText
    {
        get => Model.WithText;
        set => SetProperty(Model.WithText, value, Model, (row, newValue) => row.WithText = newValue);
    }

    public string FamilyOrder
    {
        get => Model.FamilyOrder;
        set => SetProperty(Model.FamilyOrder, value, Model, (row, newValue) => row.FamilyOrder = newValue);
    }

    public string NewName
    {
        get => Model.NewName;
        set => SetProperty(Model.NewName, value, Model, (row, newValue) => row.NewName = newValue);
    }

    public string SplitNote
    {
        get => Model.SplitNote;
        set => SetProperty(Model.SplitNote, value, Model, (row, newValue) => row.SplitNote = newValue);
    }

    public string PitchRanges
    {
        get => Model.PitchRanges;
        set => SetProperty(Model.PitchRanges, value, Model, (row, newValue) => row.PitchRanges = newValue);
    }

    public OperationTiming When
    {
        get => Model.When;
        set => SetProperty(Model.When, value, Model, (row, newValue) => row.When = newValue);
    }

    /// <summary>Problem text for this row ("" = no problem). Not a setting.</summary>
    public string ErrorText
    {
        get => errorText;
        set => SetProperty(ref errorText, value);
    }

    public bool ShowRule => SettingRules.UsesTrackRule(Kind);
    public bool ShowCopies => Kind == TrackOperationKind.Duplicate;
    public bool ShowRename => Kind == TrackOperationKind.Rename;
    public bool ShowFamilyOrder => Kind == TrackOperationKind.Reorder;
    public bool ShowNewName => Kind == TrackOperationKind.Merge;
    public bool ShowPitch => Kind == TrackOperationKind.SplitByPitch;
}
