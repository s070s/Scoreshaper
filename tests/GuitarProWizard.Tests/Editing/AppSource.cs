using System.Xml.Linq;

namespace GuitarProWizard.Tests.Editing;

/// <summary>The source of the App project, which the tests cannot reference: the wiring of the windows is read from its files.</summary>
internal static class AppSource
{
    public static string File(params string[] names)
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !System.IO.File.Exists(Path.Combine(folder.FullName, "GuitarProWizard.sln")))
        {
            folder = folder.Parent;
        }

        Assert.NotNull(folder);
        return System.IO.File.ReadAllText(Path.Combine([folder.FullName, "src", "GuitarProWizard.App", .. names])).ReplaceLineEndings("\n");
    }

    /// <summary>Every XAML file of the App, with its name and its parsed content.</summary>
    public static IEnumerable<(string Name, XDocument Document)> XamlFiles()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !System.IO.File.Exists(Path.Combine(folder.FullName, "GuitarProWizard.sln")))
        {
            folder = folder.Parent;
        }

        Assert.NotNull(folder);
        return Directory.GetFiles(Path.Combine(folder.FullName, "src", "GuitarProWizard.App"), "*.xaml")
            .Select(path => (Path.GetFileName(path), XDocument.Load(path)));
    }

    /// <summary>The text of the method that starts with this declaration, up to its closing brace.</summary>
    public static string Method(string source, string declaration)
    {
        int start = source.IndexOf(declaration, StringComparison.Ordinal);
        Assert.True(start >= 0, $"{declaration} is not in the file.");
        return source[start..source.IndexOf("\n    }\n", start, StringComparison.Ordinal)];
    }
}
