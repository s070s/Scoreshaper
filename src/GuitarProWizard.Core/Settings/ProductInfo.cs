namespace GuitarProWizard.Core.Settings;

/// <summary>The product name people see (window, messages, settings folder). The code keeps its older internal names.</summary>
public static class ProductInfo
{
    public const string Name = "ScoreShaper";

    /// <summary>Where the full version is sold; the demo names it when it leaves songs out.</summary>
    public const string StoreLink = "https://s070s.gumroad.com/l/scoreshaper";

    /// <summary>Songs the demo saves per Process run; Preview stays unlimited.</summary>
    public const int DemoSongsPerRun = 10;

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
