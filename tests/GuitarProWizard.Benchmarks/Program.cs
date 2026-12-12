using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Running;
using GuitarProWizard.Benchmarks;

// Speed measurements of the core code; never shipped (MAINTAINING.md, "Performance").
// Usage: dotnet run -c Release --project tests/GuitarProWizard.Benchmarks -- --filter *
//        dotnet run -c Release --project tests/GuitarProWizard.Benchmarks -- corpus <empty temp folder>
// "corpus" writes the stress songs into the folder and opens each one the way the Editor does.
// Results go to the temp folder, never into the repository.
const string ResultsFolderName = "ScoreShaper-benchmarks";
const string CorpusCommand = "corpus";

if (args.Length > 0 && args[0] == CorpusCommand)
{
    if (args.Length < 2)
    {
        Console.Error.WriteLine("Usage: GuitarProWizard.Benchmarks corpus <empty temp folder>");
        return 1;
    }

    string folder = Path.GetFullPath(args[1]);
    List<string> paths = StressSongs.WriteAll(folder);
    Console.WriteLine($"Wrote {paths.Count} files to {folder}");
    return StressSongs.OpenAll(paths, folder) ? 0 : 1;
}

var config = DefaultConfig.Instance.WithArtifactsPath(Path.Combine(Path.GetTempPath(), ResultsFolderName));
BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args, config);
return 0;
