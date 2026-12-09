namespace GuitarProWizard.Tests.Editing;

/// <summary>The Pattern Library tool keeps one store in a static place; the tests that swap it for a folder of their own run one at a time.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class PatternStoreCollection
{
    public const string Name = "patternStore";
}
