using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Running;
using GuitarProWizard.Benchmarks;

// Speed measurements of the core code; never shipped (MAINTAINING.md, "Performance").
// Usage: dotnet run -c Release --project tests/GuitarProWizard.Benchmarks -- --filter *
//        dotnet run -c Release --project tests/GuitarProWizard.Benchmarks -- corpus <empty temp folder>
//        dotnet run -c Release --project tests/GuitarProWizard.Benchmarks -- open-probe <song file> [number of opens]
//        dotnet run -c Release --project tests/GuitarProWizard.Benchmarks -- baseline <output folder> [stress songs folder] [song library folder]
//        dotnet run -c Release --project tests/GuitarProWizard.Benchmarks -- play-probe start|loop|key <song> ...   (Play, loop lateness and MIDI key latency on a recording output; makes no sound)
// "corpus" writes the stress songs into the folder and opens each one the way the Editor does.
// "baseline" measures the Core-side budgets (open, score tools, piano roll, Play, MIDI key) and writes baseline.md and baseline.json into the output
// folder; the stress songs default to <temp>/claude/ss-corpus (made by "corpus"), the song library to Metal on the Desktop. It never writes to either.
// Results go to the temp folder, never into the repository.
const string ResultsFolderName = "ScoreShaper-benchmarks";
const string CorpusCommand = "corpus";
const string BaselineCommandName = "baseline";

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

if (args.Length >= 2 && args[0] == OpenProbe.CommandName)
{
    int opens = args.Length > 2 ? int.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture) : OpenProbe.DefaultOpenCount;
    return OpenProbe.Run(Path.GetFullPath(args[1]), opens);
}

if (args.Length >= 2 && args[0] == SetupProbe.CommandName)
{
    return SetupProbe.Run(args[1]);
}

if (args.Length >= 1 && args[0] == PlayProbe.CommandName)
{
    return PlayProbe.Run(args);
}

// The baseline starts this itself, once per score tool; it is not meant to be typed.
if (args.Length == 4 && args[0] == BaselineTools.ChildCommand)
{
    return BaselineTools.RunChild(args[1], args[2], args[3]);
}

if (args.Length > 0 && args[0] == BaselineCommandName)
{
    if (args.Length < 2)
    {
        Console.Error.WriteLine("Usage: GuitarProWizard.Benchmarks baseline <output folder> [stress songs folder] [song library folder]");
        return 1;
    }

    string stressFolder = args.Length > 2 ? Path.GetFullPath(args[2]) : BaselineCommand.DefaultStressFolder;
    string libraryFolder = args.Length > 3 ? Path.GetFullPath(args[3]) : BaselineCommand.DefaultLibraryFolder;
    return BaselineCommand.Run(Path.GetFullPath(args[1]), stressFolder, libraryFolder);
}

var config = DefaultConfig.Instance.WithArtifactsPath(Path.Combine(Path.GetTempPath(), ResultsFolderName));
BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args, config);
return 0;
