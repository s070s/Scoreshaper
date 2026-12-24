using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace GuitarProWizard.Tests;

/// <summary>Small hand-made Guitar Pro 7/8 files: only the parts the look through an old file reads.</summary>
internal static class GuitarProFiles
{
    public const string RealisticSound = "<Tracks><Track id=\"0\"><AudioEngineState>RSE</AudioEngineState></Track></Tracks>";

    /// <summary>Writes a .gp file whose score.gpif holds these elements and whose style sheet holds these number settings.</summary>
    public static string Write(TempFolder folder, string name, string elements, params string[] settings)
    {
        string path = Path.Combine(folder.Path, name);
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        using (var score = zip.CreateEntry("Content/score.gpif").Open())
        {
            score.Write(Encoding.UTF8.GetBytes($"<?xml version=\"1.0\" encoding=\"utf-8\"?><GPIF>{elements}</GPIF>"));
        }

        using var sheet = zip.CreateEntry("Content/BinaryStylesheet").Open();
        WriteNumber(sheet, settings.Length);
        foreach (string setting in settings)
        {
            byte[] key = Encoding.UTF8.GetBytes(setting);
            sheet.WriteByte((byte)key.Length);
            sheet.Write(key);
            sheet.WriteByte(1); // the type of a whole number
            WriteNumber(sheet, 1);
        }

        return path;
    }

    private static void WriteNumber(Stream stream, int number)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(bytes, number);
        stream.Write(bytes);
    }
}
