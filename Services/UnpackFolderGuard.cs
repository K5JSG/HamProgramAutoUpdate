namespace HamProgramAutoUpdate.Services;

/// <summary>
/// Keeps the files this copy of the app unpacked from being deleted while it
/// runs. The single-file exe unpacks itself into a temp folder, and Windows
/// (Storage Sense) deletes temp files that no program has open, which is every
/// DLL the app has not loaded yet. A long-running tray app then crashes the
/// first time it needs one (seen on 1.24.0: UIAutomationProvider.dll missing
/// when the window opened). Opening each file without allowing deletion makes
/// Windows refuse to delete it until the app exits. The handles are held for
/// the life of the process on purpose.
/// </summary>
public static class UnpackFolderGuard
{
    private static readonly List<FileStream> Held = new();

    /// <summary>Only the self-extraction folder is guarded, never the install folder.</summary>
    public static bool IsUnpackFolder(string folder) =>
        folder.Contains(Path.DirectorySeparatorChar + ".net" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    /// <summary>Holds every file in the running copy's unpack folder. Returns how many were held.</summary>
    public static int HoldRunningCopy() => Hold(AppContext.BaseDirectory);

    public static int Hold(string folder)
    {
        var held = 0;
        try
        {
            if (!IsUnpackFolder(folder) || !Directory.Exists(folder)) return 0;

            foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
            {
                try
                {
                    Held.Add(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read));
                    held++;
                }
                catch (Exception) { /* in use or already gone: nothing more can be done for this file */ }
            }
        }
        catch (Exception) { /* best effort: the app runs the same without it */ }
        return held;
    }
}
