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
        public List<string> Questions { get; } = [];
        public string OwnPath { get; init; } = "";
        public FileStamp? Stamp { get; init; }

        /// <summary>What happens while a question or the file box is open.</summary>
        public Action WhileOpen { get; set; } = () => { };

        public bool Ask(string question, string actionText)
        {
            Done.Add($"ask {actionText}");
            WhileOpen();
            return DoesLose;
        }

        public ThreeWayChoice AskThreeWay(string question, string firstText, string secondText)
        {
            Done.Add($"ask {firstText} / {secondText}");
            Questions.Add(question);
            WhileOpen();
            return Answers.Dequeue();
        }

        public string RefusedPath { get; private set; } = "";

        public string? PickSavePath(bool isCopy, string refusedPath)
        {
            RefusedPath = refusedPath;
            Done.Add("file box");
            WhileOpen();
            return PickedPath;
        }

        /// <summary>A value still being typed, taken into the song.</summary>
        public Action WhenReady { get; set; } = () => { };

        public bool SongIsReady()
        {
            WhenReady();
            return true;
        }

        public string WarnBeforeSave(string path) => Warning;

        public void WithdrawWarning(string warning) => Done.Add("withdraw warning");

        public (string SongsFolder, string SaveFolder) Folders => (songsFolder, songsFolder);

        public (string Path, FileStamp? Stamp) OpenFile => (OwnPath, Stamp);

        public bool Write(string path, bool isCopy, bool isPicked)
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

        Assert.True(Flow(steps).ConfirmLeave(() => false, SongFile(), "Old"));
        Assert.Empty(steps.Done);
    }

    [Fact]
    public void Leave_AValueStillBeingTyped_IsTakenIn_BeforeItIsAskedWhetherThereAreChanges()
    {
        bool hasChanges = false;
        var steps = new Steps(temp.Path) { WhenReady = () => hasChanges = true };
        steps.Answers.Enqueue(ThreeWayChoice.Cancel);

        Assert.False(Flow(steps).ConfirmLeave(() => hasChanges, SongFile(), "Old"));
        Assert.Equal(["ask Save / Don't save"], steps.Done);
    }

    [Theory]
    [InlineData(ThreeWayChoice.Second, true)]
    [InlineData(ThreeWayChoice.Cancel, false)]
    public void Leave_DontSaveOrCancel_WritesNothing(ThreeWayChoice answer, bool mayGoOn)
    {
        var steps = new Steps(temp.Path);
        steps.Answers.Enqueue(answer);

        Assert.Equal(mayGoOn, Flow(steps).ConfirmLeave(() => true, SongFile(), "Old"));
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

        Assert.Equal(mayGoOn, Flow(steps).ConfirmLeave(() => true, SongFile(), "Old"));
        Assert.Equal(["ask Save / Don't save", "ask Save over it / Save as a new song", "write Old.gp"], steps.Done);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void Leave_InTheDemo_OnlyAsksWhetherToLoseTheChanges(bool doesLose, bool mayGoOn)
    {
        var steps = new Steps(temp.Path) { DoesLose = doesLose };

        Assert.Equal(mayGoOn, Flow(steps, isDemo: true).ConfirmLeave(() => true, SongFile(), "Old"));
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

    // ----- A song that arrives while a question is open (R5-F10-002) -----

    /// <summary>The openings of a window whose queued steps the test runs itself, with one song being read.</summary>
    private static (LatestOpen Openings, List<Action> Queued) SongBeingRead(Steps steps)
    {
        var queued = new List<Action>();
        var openings = new LatestOpen(queued.Add);
        int ticket = openings.Begin();
        steps.WhileOpen = () =>
        {
            // It arrives once, under the first question.
            steps.WhileOpen = () => { };
            openings.ShowOrWait(ticket, () => steps.Done.Add("show B"));
        };
        return (openings, queued);
    }

    [Fact]
    public void ASongArrivingDuringTheSaveQuestion_IsShownAfterTheOldSongIsWritten()
    {
        var steps = new Steps(temp.Path);
        steps.Answers.Enqueue(ThreeWayChoice.First);
        var (openings, queued) = SongBeingRead(steps);

        Assert.True(new EditorSaveFlow(steps, false, _ => true, openings).SaveTo(SongFile(), isCopy: false));
        Assert.Equal(["ask Save over it / Save as a new song", "write Old.gp"], steps.Done);
        Assert.Single(queued)();
        Assert.Equal("show B", steps.Done[^1]);
    }

    [Fact]
    public void ASongArrivingDuringSaveAs_IsShownAfterTheOldSongIsWritten()
    {
        var steps = new Steps(temp.Path) { PickedPath = NewFile() };
        var (openings, queued) = SongBeingRead(steps);

        Assert.True(new EditorSaveFlow(steps, false, _ => true, openings).ChooseFileAndSave(isCopy: false));
        Assert.Equal(["file box", "write New.gp"], steps.Done);
        Assert.Single(queued)();
        Assert.Equal("show B", steps.Done[^1]);
    }

    [Fact]
    public void ASongArrivingDuringTheLeaveQuestion_IsShownOnceAfterTheOutermostAnswer()
    {
        var steps = new Steps(temp.Path);
        steps.Answers.Enqueue(ThreeWayChoice.First);
        steps.Answers.Enqueue(ThreeWayChoice.First);
        var (openings, queued) = SongBeingRead(steps);

        Assert.True(new EditorSaveFlow(steps, false, _ => true, openings).ConfirmLeave(() => true, SongFile(), "Old"));
        Assert.Equal(["ask Save / Don't save", "ask Save over it / Save as a new song", "write Old.gp"], steps.Done);
        Assert.Single(queued)();
        Assert.Equal("show B", steps.Done[^1]);
    }

    [Fact]
    public void AThirdSongStartedByTheAnswer_DropsTheOneThatWaited()
    {
        var steps = new Steps(temp.Path);
        steps.Answers.Enqueue(ThreeWayChoice.Second);
        var (openings, queued) = SongBeingRead(steps);

        Assert.True(new EditorSaveFlow(steps, false, _ => true, openings).ConfirmLeave(() => true, SongFile(), "Old"));
        openings.Begin();
        Assert.Single(queued)();

        Assert.DoesNotContain("show B", steps.Done);
    }

    // ----- A file changed or gone since it was read (R8-U10-001) -----

    private static FileStamp StampOf(string path) => FileStamp.Of(path)!;

    [Theory]
    [InlineData(true, "goes to the Recycle Bin.")]
    [InlineData(false, "is deleted for good.")]
    public void SaveOver_AFileChangedOutside_SaysSoAndSuggestsANewSong(bool hasBin, string fate)
    {
        string song = SongFile();
        var steps = new Steps(temp.Path) { OwnPath = song, Stamp = StampOf(song) };
        File.WriteAllText(song, "the other computer's verse");
        steps.Answers.Enqueue(ThreeWayChoice.Cancel);

        Assert.False(new EditorSaveFlow(steps, false, _ => hasBin).SaveTo(song, isCopy: false));

        Assert.Equal(["ask Save as a new song / Save over it"], steps.Done);
        string question = Assert.Single(steps.Questions);
        Assert.StartsWith("Old.gp was changed by another program or another computer after you opened it (", question);
        Assert.EndsWith($"If you save over it, that newer version {fate}" + EditorFiles.FolderSentence(song), question);
    }

    [Fact]
    public void SaveOver_AFileWhoseTimeAloneChanged_AsksAsAlways()
    {
        string song = SongFile();
        var steps = new Steps(temp.Path) { OwnPath = song, Stamp = StampOf(song) };
        File.SetLastWriteTimeUtc(song, DateTime.UtcNow.AddHours(1));
        steps.Answers.Enqueue(ThreeWayChoice.Cancel);

        new EditorSaveFlow(steps, false, _ => true).SaveTo(song, isCopy: false);

        Assert.Equal(["ask Save over it / Save as a new song"], steps.Done);
        Assert.StartsWith("Save over Old.gp?", Assert.Single(steps.Questions));
    }

    [Fact]
    public void SaveAs_OntoAnotherSongsFile_AsksAsAlways()
    {
        string other = SongFile();
        string own = Path.Combine(temp.Path, "Own.gp");
        File.WriteAllText(own, "mine");
        var steps = new Steps(temp.Path) { OwnPath = own, Stamp = StampOf(own), PickedPath = other };
        File.WriteAllText(own, "changed outside");
        steps.Answers.Enqueue(ThreeWayChoice.Cancel);

        new EditorSaveFlow(steps, false, _ => true).ChooseFileAndSave(isCopy: false);

        Assert.StartsWith("Save over Old.gp?", Assert.Single(steps.Questions));
    }

    [Theory]
    [InlineData(ThreeWayChoice.First, "write Gone.gp")]
    [InlineData(ThreeWayChoice.Second, "file box")]
    public void Save_WhenTheOwnFileIsGone_AsksFirst(ThreeWayChoice answer, string next)
    {
        string gone = Path.Combine(temp.Path, "Gone.gp");
        var steps = new Steps(temp.Path) { OwnPath = gone };
        steps.Answers.Enqueue(answer);

        new EditorSaveFlow(steps, false, _ => true).SaveTo(gone, isCopy: false);

        Assert.Equal(["ask Save it here again / Save as a new song", next], steps.Done);
        Assert.StartsWith("Gone.gp is not in its folder any more.", Assert.Single(steps.Questions));
    }

    [Fact]
    public void SaveAsOrACopy_OntoTheGoneOwnPath_AsksNothingMore()
    {
        string gone = Path.Combine(temp.Path, "Gone.gp");
        var steps = new Steps(temp.Path) { OwnPath = gone, PickedPath = gone };

        Assert.True(new EditorSaveFlow(steps, false, _ => true).ChooseFileAndSave(isCopy: false));
        Assert.True(new EditorSaveFlow(steps, false, _ => true).SaveTo(gone, isCopy: true));

        Assert.Equal(["file box", "write Gone.gp", "write Gone.gp"], steps.Done);
        Assert.Empty(steps.Questions);
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Save_IntoAFolderThatIsGone_OffersAnotherPlace(bool choosesAnother)
    {
        var steps = new Steps(temp.Path) { DoesLose = choosesAnother, PickedPath = NewFile() };

        bool isSaved = Flow(steps).SaveTo(Path.Combine(temp.Path, "missing", "Song.gp"), isCopy: false);

        Assert.Equal(choosesAnother, isSaved);
        string[] expected = choosesAnother ? ["ask Choose another place", "file box", "write New.gp"] : ["ask Choose another place"];
        Assert.Equal(expected, steps.Done);
    }

    [Fact]
    public void SaveAsANewSong_HandsTheRefusedFileToTheFileBox()
    {
        var steps = new Steps(temp.Path) { PickedPath = NewFile() };
        steps.Answers.Enqueue(ThreeWayChoice.Second);
        string path = SongFile();

        Assert.True(Flow(steps).SaveTo(path, isCopy: false));

        Assert.Equal(path, steps.RefusedPath);
    }

}
