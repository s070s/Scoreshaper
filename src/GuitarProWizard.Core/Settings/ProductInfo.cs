namespace GuitarProWizard.Core.Settings;

/// <summary>The product name people see (window, messages, settings folder). The code keeps its older internal names.</summary>
public static class ProductInfo
{
    public const string Name = "ScoreShaper";

    /// <summary>The one short description of the program, under the name in the window's header and in the About window.</summary>
    public const string Description = "Cut, transpose and print many Guitar Pro, MIDI and MusicXML songs at once, and edit them in the score or a piano roll.";

    /// <summary>Where the full version is sold (the itch.io page); the demo names it when it leaves songs out.</summary>
    public const string StoreLink = "https://s070s.itch.io/scoreshaper";

    /// <summary>Songs the demo saves per Process run; Preview stays unlimited.</summary>
    public const int DemoSongsPerRun = 10;

    /// <summary>
    /// The promises of the full version, as the Demo's notice and tooltip say them. No price: the store page shows it,
    /// so a sale needs no new version (owner, 2026-11-22).
    /// </summary>
    public const string PriceText = "one payment, free updates, 14-day refund";

    /// <summary>Written into the file details of the Demo's exe; release/make-release.ps1 looks for these words.</summary>
    public const string DemoFileNote = "Demo edition";

    /// <summary>What the Demo does not do, in one sentence: the About window and the Buy button's tooltip both start with it.</summary>
    public static string DemoLimitsLine { get; } = $"This is the free Demo: Process saves {DemoSongsPerRun} songs per run, and the Editor does not save, export or print.";

    /// <summary>The tooltip of the Demo's Buy button.</summary>
    public static string BuyTooltip { get; } = $"{DemoLimitsLine} The full version has no limits ({PriceText}).";

#if DEMO
    /// <summary>True in the free demo, built with <c>-p:Edition=Demo</c> (see Directory.Build.props).</summary>
    public static bool IsDemo { get; } = true;
#else
    /// <summary>True in the free demo, built with <c>-p:Edition=Demo</c> (see Directory.Build.props).</summary>
    public static bool IsDemo { get; }
#endif

    /// <summary>The name in the window title, the About window and support details.</summary>
    public static string EditionName => IsDemo ? $"{Name} Demo" : Name;

    /// <summary>Songs one Process run may save: the demo's limit, or null for no limit.</summary>
    public static int? SongsPerRunLimit => IsDemo ? DemoSongsPerRun : null;
}
