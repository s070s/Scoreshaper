using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.Tests.Playback;

/// <summary>Only the sound bank that is still wanted when its load ends is put in use. No speakers: the opening waits for the test.</summary>
public sealed class BankLoadsTests : IDisposable
{
    private const string Loading = "Loading sounds…";
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    private readonly object gate = new();
    private readonly SemaphoreSlim letOpen = new(0);
    private readonly List<string> used = [];
    private readonly List<string> closed = [];
    private readonly List<string> said = [];

    public void Dispose() => letOpen.Dispose();

    private BankLoads Loads() => new(gate, Open, said.Add, Loading);

    private OpenedBank Open(string key)
    {
        letOpen.Wait(Patience);
        return new OpenedBank(
            () =>
            {
                used.Add(key);
                return "";
            },
            () => closed.Add(key));
    }

    [Fact]
    public async Task WindowsSoundChosenWhileLoading_NothingIsUsedAndTheLoadingNoteGoes()
    {
        var loads = Loads();
        Task load = loads.Load("big");

        loads.Want(null);
        letOpen.Release();
        await load.WaitAsync(Patience);

        Assert.Empty(used);
        Assert.Equal(["big"], closed);
        Assert.Equal([Loading, ""], said);
        Assert.False(loads.IsLoading);
    }

    [Fact]
    public async Task ASecondBankAskedForWhileLoading_IsTheOneInUse()
    {
        var loads = Loads();
        Task first = loads.Load("first");

        Task second = loads.Load("second");
        letOpen.Release(2);
        await second.WaitAsync(Patience);

        Assert.Same(first, second);
        Assert.Equal(["second"], used);
        Assert.Equal(["first"], closed);
        Assert.Equal([Loading, ""], said);
    }

    [Fact]
    public async Task AnotherChoiceThatStartsNoLoad_WithdrawsTheRunningOne()
    {
        var loads = Loads();
        Task load = loads.Load("big");

        loads.Want("built-in");
        letOpen.Release();
        await load.WaitAsync(Patience);

        Assert.Empty(used);
        Assert.Equal([Loading, ""], said);
    }

    [Fact]
    public void ChoiceChanged_WithdrawsARunningLoadAlsoWhileASongPlays()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "GuitarProWizard.sln")))
        {
            folder = folder.Parent;
        }

        Assert.NotNull(folder);
        string code = File.ReadAllText(Path.Combine(folder.FullName, "src", "GuitarProWizard.App", "Sound", "SoundDevice.cs"));
        string method = code[code.IndexOf("public static void ChoiceChanged()", StringComparison.Ordinal)..];

        int withdraws = method.IndexOf("Sampled.Want(ChoiceOf());", StringComparison.Ordinal);
        Assert.InRange(withdraws, 0, method.IndexOf("if (!Engine.IsPlaying", StringComparison.Ordinal));
    }
}
