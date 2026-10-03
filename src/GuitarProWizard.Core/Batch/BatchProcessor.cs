using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Batch;

/// <summary>Runs Preview (previewOnly = true, nothing written) or Process over the input folder.</summary>
public sealed class BatchProcessor
{
    public Task<BatchResult> RunAsync(
        WizardSettings settings, bool previewOnly, IProgress<BatchProgress>? progress, CancellationToken cancellationToken) =>
        throw new NotImplementedException();
}
