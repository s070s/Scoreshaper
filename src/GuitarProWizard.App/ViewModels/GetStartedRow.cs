using CommunityToolkit.Mvvm.ComponentModel;
using GuitarProWizard.Core.Batch;

namespace GuitarProWizard.App.ViewModels;

/// <summary>One line of the "Get started" list: its words and whether the musician has done it.</summary>
public sealed partial class GetStartedRow(GetStartedStep step, bool isDone) : ObservableObject
{
    public GetStartedStep Step => step;

    public string Label => GetStartedList.LabelOf(step);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ReaderText))]
    private bool isDone = isDone;

    /// <summary>What a screen reader says for the line: the words, and "done" once ticked (the tick is only a picture).</summary>
    public string ReaderText => IsDone ? $"{Label}, done" : Label;
}
