using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using GuitarProWizard.Core.Help;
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
    private const string RedirectFileName = "ScoreShaper-Guide-Open.html";

    public const string ItchPage = ProductInfo.StoreLink;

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
    /// the web browser, at the chapter when one is named (<see cref="GuideLink"/>). Returns "" on success, otherwise the problem.
    /// </summary>
    public static string OpenGuide(string chapter = "")
    {
        try
        {
            string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), ProductInfo.Name, "help");
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, GuideFileName);
            File.WriteAllText(path, Read(Guide), new UTF8Encoding(false));
            if (!GuideLink.NeedsRedirectPage(chapter))
            {
                return OpenWithWindows(path);
            }

            // The same file every time, so nothing piles up.
            string redirectPath = Path.Combine(folder, RedirectFileName);
            File.WriteAllText(redirectPath, GuideLink.RedirectPage(path, chapter), new UTF8Encoding(false));
            return OpenWithWindows(redirectPath);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return ErrorText.Describe(error, "The user guide could not be opened", ErrorText.TryAgainOrSupport);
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
            return OpenProblemText.For(target, error.NativeErrorCode);
        }
    }

    /// <summary>Version, Windows version and language, for a support message (support asks for the log separately).</summary>
    public static string SupportDetails()
    {
        var version = Assembly.GetExecutingAssembly().GetName().Version;
        return $"{ProductInfo.EditionName} {version?.ToString(3)}{Environment.NewLine}" +
               // The processor's kind (X64, Arm64), also when the program runs translated: it is not tried on ARM.
               $"Windows: {WindowsName()}, {RuntimeInformation.OSArchitecture}{Environment.NewLine}" +
               $"Language: {System.Globalization.CultureInfo.CurrentUICulture.Name}";
    }

    /// <summary>"Windows 11 (build 26300)": the system reports Windows 11 as "NT 10.0", so the build number tells them apart.</summary>
    private static string WindowsName()
    {
        const int FirstWindows11Build = 22000;
        var version = Environment.OSVersion.Version;
        if (version.Major != 10)
        {
            return Environment.OSVersion.VersionString;
        }

        int windowsNumber = version.Build >= FirstWindows11Build ? 11 : 10;
        return $"Windows {windowsNumber} (build {version.Build})";
    }
}
