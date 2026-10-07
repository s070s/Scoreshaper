using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App;

/// <summary>The help texts built into the program, and opening the user guide and web pages.</summary>
public static class HelpTexts
{
    public const string QuickStart = "Help.QuickStart.txt";
    public const string Changelog = "Help.Changelog.txt";
    public const string License = "Help.License.txt";
    public const string Notices = "Help.Notices.txt";
    private const string Guide = "Help.Guide.html";
    private const string GuideFileName = "ScoreShaper-Guide.html";

    public const string GumroadPage = "https://s070s.gumroad.com/l/scoreshaper";
    public const string ItchPage = "https://s070s.itch.io/scoreshaper";

    public static string Read(string resourceName)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName);
        if (stream == null)
        {
            return $"This text ({resourceName}) is missing from the program.";
        }

        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    /// <summary>
    /// Writes the user guide next to the problem logs (so it works wherever the program file is kept) and opens it in
    /// the web browser. Returns "" on success, otherwise the problem.
    /// </summary>
    public static string OpenGuide()
    {
        try
        {
            string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), ProductInfo.Name, "help");
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, GuideFileName);
            File.WriteAllText(path, Read(Guide), new UTF8Encoding(false));
            return OpenWithWindows(path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return $"Could not open the user guide: {error.Message}";
        }
    }

    /// <summary>Opens a web page or file with the program Windows uses for it. Returns "" or the problem.</summary>
    public static string OpenWithWindows(string target)
    {
        try
        {
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
            return "";
        }
        catch (Win32Exception error)
        {
            return $"Could not open {target}: {error.Message}";
        }
    }

    /// <summary>Version, Windows version and screen settings, for a support message.</summary>
    public static string SupportDetails()
    {
        var version = Assembly.GetExecutingAssembly().GetName().Version;
        return $"{ProductInfo.Name} {version?.ToString(3)}{Environment.NewLine}" +
               $"Windows: {Environment.OSVersion.VersionString} ({(Environment.Is64BitOperatingSystem ? "64-bit" : "32-bit")}){Environment.NewLine}" +
               $"Language: {System.Globalization.CultureInfo.CurrentUICulture.Name}{Environment.NewLine}" +
               $"Problem logs: {Core.Settings.CrashLog.Folder}";
    }
}
