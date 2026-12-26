using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>The order of asking and doing when the Editor saves a song or leaves one with unsaved changes (R1-C16-004).</summary>
public sealed class EditorSaveFlowTests : IDisposable
{
    private readonly TempFolder temp = new("save-flow");

    public void Dispose() => temp.Dispose();

    private sealed class Steps(string songsFolder) : ISaveSteps
    {
        public List<string> Done { get; } = [];
        public Queue<ThreeWayChoice> Answers { get; } = new();
        public string? PickedPath { get; init; }
        public bool DoesLose { get; init; }
        public bool WritesFail { get; init; }
        public string Warning { get; init; } = "";

        public bool Ask(string question, string actionText)
        {
            Done.Add($"ask {actionText}");
            return DoesLose;
        }

        public ThreeWayChoice AskThreeWay(string question, string firstText, string secondText)
        {
            Done.Add($"ask {firstText} / {secondText}");
            return Answers.Dequeue();
        }

        public string? PickSavePath(bool isCopy)
        {
            Done.Add("file box");
            return PickedPath;
        }

        public bool SongIsReady() => true;

        public string WarnBeforeSave(string path) => Warning;

        public void WithdrawWarning(string warning) => Done.Add("withdraw warning");

        public (string SongsFolder, string SaveFolder) Folders => (songsFolder, songsFolder);

        public bool Write(string path, bool isCopy)
        {
            Done.Add($"write {Path.GetFileName(path)}");
            return !WritesFail;
        }
    }

    private static EditorSaveFlow Flow(Steps steps, bool isDemo = false) => new(steps, isDemo, _ => true);

    /// <summary>A song file that is there already (empty, so it holds nothing a save would lose).</summary>
    private string SongFile()
    {
        string path = Path.Combine(temp.Path, "Old.gp");
        File.WriteAllText(path, "");
        return path;
    }

    private string NewFile() => Path.Combine(temp.Path, "New.gp");

    [Fact]
    public void Leave_WithoutChanges_GoesOnWithoutAQuestion()
    {
        var steps = new Steps(temp.Path);

        Assert.True(Flow(steps).ConfirmLeave(hasUnsavedChanges: false, SongFile(), "Old"));
        Assert.Empty(steps.Done);
    }

    [Theory]
    [InlineData(ThreeWayChoice.Second, true)]
    [InlineData(ThreeWayChoice.Cancel, false)]
    public void Leave_DontSaveOrCancel_WritesNothing(ThreeWayChoice answer, bool mayGoOn)
    {
        var steps = new Steps(temp.Path);
        steps.Answers.Enqueue(answer);

        Assert.Equal(mayGoOn, Flow(steps).ConfirmLeave(hasUnsavedChanges: true, SongFile(), "Old"));
        Assert.Equal(["ask Save / Don't save"], steps.Done);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void Leave_Save_GoesOnOnlyWhenTheWriteWorked(bool writeFails, bool mayGoOn)
    {
        var steps = new Steps(temp.Path) { WritesFail = writeFails };
        steps.Answers.Enqueue(ThreeWayChoice.First);
        steps.Answers.Enqueue(ThreeWayChoice.First);

        Assert.Equal(mayGoOn, Flow(steps).ConfirmLeave(hasUnsavedChanges: true, SongFile(), "Old"));
        Assert.Equal(["ask Save / Don't save", "ask Save over it / Save as a new song", "write Old.gp"], steps.Done);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void Leave_InTheDemo_OnlyAsksWhetherToLoseTheChanges(bool doesLose, bool mayGoOn)
    {
        var steps = new Steps(temp.Path) { DoesLose = doesLose };

        Assert.Equal(mayGoOn, Flow(steps, isDemo: true).ConfirmLeave(hasUnsavedChanges: true, SongFile(), "Old"));
        Assert.Equal(["ask Don't save"], steps.Done);
    }

    [Fact]
    public void SaveOver_AsANewSong_AsksForAFileAndWritesThatOne()
    {
        var steps = new Steps(temp.Path) { PickedPath = NewFile() };
        steps.Answers.Enqueue(ThreeWayChoice.Second);

        Assert.True(Flow(steps).SaveTo(SongFile(), isCopy: false));
        Assert.Equal(["ask Save over it / Save as a new song", "file box", "write New.gp"], steps.Done);
    }

    [Fact]
    public void SaveOver_Cancelled_WritesNothingAndTakesTheWarningAway()
    {
        var steps = new Steps(temp.Path) { Warning = "Rounded." };
        steps.Answers.Enqueue(ThreeWayChoice.Cancel);

        Assert.False(Flow(steps).SaveTo(SongFile(), isCopy: false));
        Assert.Equal(["ask Save over it / Save as a new song", "withdraw warning"], steps.Done);
    }

    [Fact]
    public void NewSong_FileBoxCancelled_WritesNothing()
    {
        var steps = new Steps(temp.Path);

        Assert.False(Flow(steps).SaveTo("", isCopy: false));
        Assert.Equal(["file box"], steps.Done);
    }

    [Fact]
    public void Demo_NeverWrites()
    {
        var steps = new Steps(temp.Path);

        Assert.False(Flow(steps, isDemo: true).SaveTo(NewFile(), isCopy: false));
        Assert.Empty(steps.Done);
    }
}
