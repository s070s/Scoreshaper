using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Running;

// Speed measurements of the core code; never shipped (MAINTAINING.md, "Performance").
// Usage: dotnet run -c Release --project tests/GuitarProWizard.Benchmarks -- --filter *
// Results go to the temp folder, never into the repository.
const string ResultsFolderName = "ScoreShaper-benchmarks";
var config = DefaultConfig.Instance.WithArtifactsPath(Path.Combine(Path.GetTempPath(), ResultsFolderName));
BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args, config);
