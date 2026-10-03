using CommunityToolkit.Mvvm.ComponentModel;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App.ViewModels;

/// <summary>One row of the track operation list. Edits go straight into the wrapped settings row.</summary>
public sealed class TrackOperationViewModel : ObservableObject
{
    private string errorText = "";

    public TrackOperationViewModel(TrackOperationSettings model)
    {
        Model = model;
    }

    public TrackOperationSettings Model { get; }

    public TrackOperationKind Kind
    {
        get => Model.Kind;
        set
        {
            if (SetProperty(Model.Kind, value, Model, (row, newValue) => row.Kind = newValue))
            {
                // The visible settings depend on the chosen operation.
                OnPropertyChanged(string.Empty);
            }
        }
    }

    public string Rule
    {
        get => Model.Rule;
        set => SetProperty(Model.Rule, value, Model, (row, newValue) => row.Rule = newValue);
    }

    public int Copies
    {
        get => Model.Copies;
        set => SetProperty(Model.Copies, value, Model, (row, newValue) => row.Copies = newValue);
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

    public bool ShowRule => Kind != TrackOperationKind.Reorder;
    public bool ShowCopies => Kind == TrackOperationKind.Duplicate;
    public bool ShowRename => Kind == TrackOperationKind.Rename;
    public bool ShowFamilyOrder => Kind == TrackOperationKind.Reorder;
    public bool ShowNewName => Kind == TrackOperationKind.Merge;
    public bool ShowPitch => Kind == TrackOperationKind.SplitByPitch;
}
