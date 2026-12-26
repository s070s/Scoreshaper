using System.IO;
using System.Runtime.InteropServices;
using Microsoft.CSharp.RuntimeBinder;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Help;
using GuitarProWizard.Core.Library;

namespace GuitarProWizard.App;

/// <summary>
/// The thin link to the Windows shell's Recycle Bin folder (Shell.Application, called late bound, so no package or reference is
/// needed). The matching of files and items is in Core (RecycleBinRestore); this class only lists the items and presses Restore.
/// </summary>
public static class RecycleBinShell
{
    private const int RecycleBinFolder = 10; // ssfBITBUCKET: the Recycle Bin folder of the shell
    private const string RestoreVerb = "undelete"; // the canonical name of "Restore": the same on every Windows language, unlike its caption
    private const string DeletedFromProperty = "System.Recycle.DeletedFrom";
    private const string DateDeletedProperty = "System.Recycle.DateDeleted";

    /// <summary>
    /// Puts the files back. The shell needs a thread with its own message loop (STA), so the work runs on one; the call returns
    /// when it is done. Files that cannot be put back are named in the result.
    /// </summary>
    public static Task<RestoreResult> RestoreAsync(IReadOnlyList<MovedFile> moved, IProgress<int>? progress = null, CancellationToken stop = default)
    {
        var completion = new TaskCompletionSource<RestoreResult>();
        var worker = new Thread(() =>
        {
            try
            {
                completion.SetResult(RecycleBinRestore.Restore(moved, ReadItems(), progress: progress, stop: stop));
            }
            catch (Exception error) when (error is COMException or InvalidOperationException or IOException or RuntimeBinderException)
            {
                completion.SetException(error);
            }
        });
        worker.SetApartmentState(ApartmentState.STA);
        worker.Start();
        return completion.Task;
    }

    private static List<IRecycleBinItem> ReadItems()
    {
        Type shellType = Type.GetTypeFromProgID("Shell.Application") ?? throw new InvalidOperationException("Windows has no shell to read the Recycle Bin.");
        dynamic shell = Activator.CreateInstance(shellType)!;
        var items = new List<IRecycleBinItem>();
        try
        {
            foreach (dynamic item in shell.NameSpace(RecycleBinFolder).Items())
            {
                items.Add(new ShellItem(item));
            }
        }
        finally
        {
            Marshal.FinalReleaseComObject(shell);
        }

        return items;
    }

    /// <summary>One item of the bin. The name and the folder it came from are read once; Restore presses the shell's restore verb.</summary>
    private sealed class ShellItem : IRecycleBinItem
    {
        private readonly dynamic item;

        public ShellItem(dynamic item)
        {
            this.item = item;
            OriginalPath = FindOriginalPath(item);
            DeletedAt = item.ExtendedProperty(DateDeletedProperty) is DateTime deleted ? deleted : DateTime.MinValue;
        }

        public string OriginalPath { get; }

        public DateTime DeletedAt { get; }

        public string Restore()
        {
            try
            {
                // The folder may have been removed with the files (Delete results removes empty folders); the shell would ask before making it again.
                Directory.CreateDirectory(Path.GetDirectoryName(OriginalPath)!);
                item.InvokeVerb(RestoreVerb);
                return "";
            }
            catch (Exception error) when (error is COMException or IOException or UnauthorizedAccessException)
            {
                return ErrorText.Reason(error);
            }
        }

        /// <summary>The bin shows the name without its extension when Windows hides extensions; the file inside the bin keeps it.</summary>
        private static string FindOriginalPath(dynamic binItem)
        {
            string folder = binItem.ExtendedProperty(DeletedFromProperty) as string ?? "";
            string name = binItem.Name;
            string extension = Path.GetExtension((string)binItem.Path);
            if (!name.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
            {
                name += extension;
            }

            return folder.Length == 0 ? "" : Path.Combine(folder, name);
        }
    }
}
