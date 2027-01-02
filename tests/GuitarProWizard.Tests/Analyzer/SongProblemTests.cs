using AlphaTab.Model;
using GuitarProWizard.Core.Analyzer;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Editing.Stage2;
using GuitarProWizard.Tests.Tracks;
using Xunit.Abstractions;

namespace GuitarProWizard.Tests.Analyzer;

/// <summary>What is wrong in a song and what is only unusual.</summary>
[Collection(AlphaTabCollection.Name)]
public class SongProblemTests(ITestOutputHelper output)
{
    private const string Calm = ":8 1.3 3.3 4.3 6.3 4.3 3.3 1.3 3.3";

    private static EditorScreen Screen(Score score) => new(new EditorSong(score, "", SongPlace.New, [], []));

    private static string Repeated(string bar, int times) => string.Join(" | ", Enumerable.Repeat(bar, times));

    private static List<SongCheckProblem> Unusual(string tex) => SongProblems.Unusual(NoteTable.Read(TestSongs.FromAlphaTex(tex)));

    private static (SongCheckKind, int, int)[] Places(IEnumerable<SongCheckProblem> problems) => [.. problems.Select(problem => (problem.Kind, problem.TrackIndex, problem.BarIndex))];

    [Fact]
    public void WrongBarLengths_NotesOutsideTheRange_AndEmptyTracks_AreWrong()
    {
        var score = TestSongs.FromAlphaTex("""\track "G" 3.5.1 | :4 3.5 3.5 | 3.5.1 | 3.5.1 \track "E" r.1 | r.1 | r.1 | r.1""");
        TrackRanges.Set(score.Tracks[0], new PitchRange(40, 47));

        var wrong = SongProblems.Wrong(score);

        Assert.Equal((SongCheckKind.BarLength, 0, 1), Places(wrong)[0]);
        Assert.Equal((SongCheckKind.OutOfRange, 0, 0), Places(wrong)[1]);
        Assert.Equal((SongCheckKind.EmptyTrack, 1, 0), Places(wrong)[^1]);
        Assert.All(wrong, problem => Assert.True(problem.IsWrong));
        Assert.Empty(SongProblems.Wrong(TestSongs.FromAlphaTex("""\track "G" r.1 \track "E" r.1""")));
    }

    [Fact]
    public void TwentyCleanSongs_HaveNoLine()
    {
        var random = new Random(5);
        for (int song = 0; song < 20; song++)
        {
            string Bar() => ":8 " + string.Join(' ', Enumerable.Range(0, 8).Select(_ => $"{random.Next(5)}.{random.Next(3, 7)}"));
            string tex = $"""\track "A" {string.Join(" | ", Enumerable.Range(0, 16).Select(_ => Bar()))} \track "B" {Repeated(":4 0.6 3.5 2.5 0.6", 16)}""";
            Assert.Empty(SongCheck.Run(TestSongs.FromAlphaTex(tex)));
        }
    }

    [Fact]
    public void OnePlantedHighNote_IsUnusual_ButASoloIsNot()
    {
        string planted = $"{Repeated(Calm, 5)} | :8 1.3 3.3 4.3 20.1 4.3 3.3 1.3 3.3 | {Repeated(Calm, 2)}";
        var line = Assert.Single(Unusual(planted));
        Assert.Equal((SongCheckKind.FarNote, 0, 5, false), (line.Kind, line.TrackIndex, line.BarIndex, line.IsWrong));
        Assert.Equal("C6 is much higher than most notes of the track", line.Detail);

        Assert.Empty(Unusual($"{Repeated(Calm, 5)} | {Repeated(":8 15.1 17.1 18.1 20.1 18.1 17.1 15.1 17.1", 2)} | {Repeated(Calm, 5)}"));
        // A part that leaps up in every bar is made like that.
        Assert.Empty(Unusual(Repeated(":8 1.3 3.3 4.3 20.1 4.3 3.3 1.3 3.3", 10)));
        Assert.Empty(Unusual(":4 1.3 3.3 4.3 20.1"));
    }

    [Fact]
    public void ALoudnessJump_IsUnusual_ButNotAtASection_AndNotAnAccent()
    {
        string Bar(string dynamics) => ":8 " + string.Join(' ', Calm[3..].Split(' ').Select(note => $"{note}{{dy {dynamics}}}"));

        var line = Assert.Single(Unusual($"{Bar("p")} | {Bar("p")} | {Bar("ff")} | {Bar("ff")}"));
        Assert.Equal((SongCheckKind.LoudnessJump, 0, 2), Places([line])[0]);
        Assert.DoesNotContain("wrong", line.Detail, StringComparison.OrdinalIgnoreCase);

        Assert.Empty(Unusual($"{Bar("p")} | {Bar("p")} | \\section \"Chorus\" {Bar("ff")} | {Bar("ff")}"));
        Assert.Empty(Unusual($"{Bar("mp")} | {Bar("f")} | {Bar("mf")}"));
        Assert.Empty(Unusual($"{Bar("p")} | :8 1.3{{dy p}} 3.3{{dy p}} 4.3{{dy fff}} 6.3{{dy p}} 4.3{{dy p}} 3.3{{dy p}} 1.3{{dy p}} 3.3{{dy p}} | {Bar("p")}"));
    }

    [Fact]
    public void SongCheck_ShowsEveryLine_AndCountsWhatIsUnusualApart()
    {
        var score = TestSongs.FromAlphaTex($"""\track "G" {Repeated(Calm, 5)} | :8 1.3 3.3 4.3 20.1 4.3 3.3 1.3 3.3 | :4 3.3 3.3 | {Repeated(Calm, 2)} \track "E" {Repeated("r.1", 9)}""");
        var window = new SongCheckWindowState(Screen(score));

        var all = SongProblems.Wrong(score).Concat(SongProblems.Unusual(NoteTable.Read(score))).ToList();
        Assert.Equal(3, all.Count);
        Assert.All(all, problem => Assert.Contains(problem, window.Rows.Select(row => row.Problem)));
        Assert.Equal("Song check: 2 problems, 1 unusual place.", window.Heading);
        Assert.Equal("Unusual: far note", window.Rows[^1].Kind);
        Assert.Equal("Song check, bar lengths only: 1 problem.", new SongCheckWindowState(Screen(score), onlyBarLengths: true).Heading);
    }

    [LibraryFact]
    public void RealSongs_HaveFewUnusualPlaces()
    {
        string library = Environment.GetEnvironmentVariable(LibraryFactAttribute.EnvironmentVariable)!;
        foreach (string path in Directory.EnumerateFiles(library, "*", SearchOption.AllDirectories)
            .Where(file => Path.GetExtension(file).StartsWith(".gp", StringComparison.OrdinalIgnoreCase)))
        {
            var unusual = SongProblems.Unusual(NoteTable.Read(ScoreReader.Load(File.ReadAllBytes(path))));
            foreach (var line in unusual)
            {
                output.WriteLine($"ODD {Path.GetFileName(path)[..8]} track {line.TrackIndex + 1}, bar {line.BarIndex + 1}: {line.Detail}");
            }

            Assert.InRange(unusual.Count, 0, 60);
        }
    }
}
