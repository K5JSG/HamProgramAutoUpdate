using System.Diagnostics;
using System.Text.RegularExpressions;
using HamProgramAutoUpdate.Services.Updaters.Programs.Chirp;

namespace HamProgramAutoUpdate.Services;

/// <summary>
/// Removes files this app left behind that nothing uses any more:
/// the folders .NET unpacks the single-file exe into (one per HAU build, per
/// Windows account, about 1.5 GB after a month of releases), and the log of the
/// retired VSPE updater. Anything it is not sure about it leaves alone: it
/// skips the folder the running copy came from, any folder another HAU process
/// has files loaded from, anything under a day old, and does nothing at all if
/// it cannot tell what the other running copies are using.
/// </summary>
public static class StaleFilesCleaner
{
    private static readonly TimeSpan MinAge = TimeSpan.FromDays(1);
    private static readonly TimeSpan RetiredLogMinAge = TimeSpan.FromDays(30);

    // The names .NET gives its unpacked folders: 12 URL-safe base64 characters.
    private static readonly Regex UnpackedFolderName = new("^[A-Za-z0-9_-]{12}$", RegexOptions.Compiled);

    private const string RetiredLogName = "vspe_updater.log";
    private const string ProcessName = "HamProgramAutoUpdate";

    /// <summary>Folders that hold unpacked HAU builds, for this account and (if elevated) for SYSTEM.</summary>
    public static IEnumerable<string> UnpackRoots()
    {
        var roots = new List<string> { Path.Combine(Path.GetTempPath(), ".net", "HamProgramAutoUpdate") };
        if (AppInfo.IsElevated)
        {
            roots.Add(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.Windows), "SystemTemp", ".net", "HamProgramAutoUpdate"));
        }
        return roots.Distinct(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The unpacked folders under <paramref name="root"/> that are safe to delete.</summary>
    public static IReadOnlyList<string> FindStaleUnpackedFolders(
        string root, string currentBaseDirectory, IReadOnlyCollection<string> loadedFiles, DateTime nowUtc)
    {
        var stale = new List<string>();
        try
        {
            if (!Directory.Exists(root)) return stale;
            var current = Path.TrimEndingDirectorySeparator(currentBaseDirectory);

            foreach (var dir in Directory.GetDirectories(root))
            {
                if (!UnpackedFolderName.IsMatch(Path.GetFileName(dir))) continue;
                if (IsInside(dir, current) || IsInside(current, dir)) continue;
                if (loadedFiles.Any(f => IsInside(dir, f))) continue;

                var newest = new[] { Directory.GetCreationTimeUtc(dir), Directory.GetLastWriteTimeUtc(dir) }.Max();
                if (nowUtc - newest < MinAge) continue;

                stale.Add(dir);
            }
        }
        catch (Exception) { /* not sure about this root: leave it */ }
        return stale;
    }

    /// <summary>True if <paramref name="path"/> is <paramref name="folder"/> or inside it.</summary>
    private static bool IsInside(string folder, string path)
    {
        var f = Path.TrimEndingDirectorySeparator(folder);
        var p = Path.TrimEndingDirectorySeparator(path);
        return p.Equals(f, StringComparison.OrdinalIgnoreCase) ||
               p.StartsWith(f + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Every file any running copy of this app has loaded, or null if one cannot be inspected.</summary>
    public static IReadOnlyCollection<string>? LoadedFilesOfRunningCopies()
    {
        var files = new List<string>();
        foreach (var process in Process.GetProcessesByName(ProcessName))
        {
            try
            {
                foreach (ProcessModule module in process.Modules) files.Add(module.FileName);
            }
            catch (Exception)
            {
                return null; // cannot tell what that copy uses, so touch nothing
            }
            finally
            {
                process.Dispose();
            }
        }
        return files;
    }

    /// <summary>Deletes the stale files. Best effort: any error just leaves the file for next time.</summary>
    public static void RunBestEffort()
    {
        try
        {
            // CHIRP's browser profile and last build may still sit in one of the
            // folders about to go (a PC that has not run CHIRP since updating):
            // carry them to their permanent home first.
            ChirpStateFolder.CarryOver(ChirpStateFolder.Current, ChirpStateFolder.OldCandidates());

            var loaded = LoadedFilesOfRunningCopies();
            if (loaded is not null)
            {
                foreach (var root in UnpackRoots())
                {
                    foreach (var dir in FindStaleUnpackedFolders(root, AppContext.BaseDirectory, loaded, DateTime.UtcNow))
                    {
                        try { Directory.Delete(dir, recursive: true); } catch (Exception) { }
                    }
                }
            }

            RemoveRetiredLog(UpdaterCatalog.LogDir, DateTime.UtcNow);
        }
        catch (Exception) { }
    }

    /// <summary>Deletes the VSPE updater's log if no tracked program still writes it and it is old.</summary>
    public static bool RemoveRetiredLog(string logDir, DateTime nowUtc)
    {
        try
        {
            if (UpdaterCatalog.Entries.Any(e => string.Equals(Path.GetFileName(e.RelativeLogPath), RetiredLogName, StringComparison.OrdinalIgnoreCase)))
                return false;

            var path = Path.Combine(logDir, RetiredLogName);
            if (!File.Exists(path) || nowUtc - File.GetLastWriteTimeUtc(path) < RetiredLogMinAge) return false;
            File.Delete(path);
            return true;
        }
        catch (Exception) { return false; }
    }
}
