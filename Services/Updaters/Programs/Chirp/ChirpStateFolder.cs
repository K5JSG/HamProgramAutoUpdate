using HamProgramAutoUpdate.Services.Updaters.Shared;

namespace HamProgramAutoUpdate.Services.Updaters.Programs.Chirp;

/// <summary>
/// Where CHIRP's updater keeps its state: the last build it installed, the
/// browser profile (this PC's Cloudflare trust), learned captcha coordinates
/// and downloads. It used to sit next to the running exe, but this app unpacks
/// itself into a temp folder named after the build, so every new HAU version
/// (for the nightly SYSTEM run as well as a run you start) began with no state
/// at all. It now lives in the shared ProgramData folder and is carried over
/// once from the newest old copy.
/// </summary>
public static class ChirpStateFolder
{
    private const string StateFile = "last_installed_build.txt";
    private const string CoordsFile = "captcha_coords.json";
    private const string ProfileDir = "bg_profile";

    public static string Current => Path.Combine(HistoryStore.StateDir, "Chirp");

    /// <summary>Every place an older build may have left CHIRP's state.</summary>
    public static IEnumerable<string> OldCandidates()
    {
        yield return Path.Combine(AppContext.BaseDirectory, "ChirpUpdaterBinary");
        if (Environment.ProcessPath is { } exe && Path.GetDirectoryName(exe) is { } installDir)
            yield return Path.Combine(installDir, "ChirpUpdaterBinary");

        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        foreach (var temp in new[] { Path.GetTempPath(), Path.Combine(windows, "SystemTemp") })
        {
            var root = Path.Combine(temp, ".net", "HamProgramAutoUpdate");
            string[] hashDirs;
            try { hashDirs = Directory.Exists(root) ? Directory.GetDirectories(root) : Array.Empty<string>(); }
            catch (Exception) { continue; }
            foreach (var dir in hashDirs) yield return Path.Combine(dir, "ChirpUpdaterBinary");
        }
    }

    /// <summary>The folder with the newest saved build, else the newest browser profile; null if none has either.</summary>
    public static string? PickNewest(IEnumerable<string> dirs) =>
        dirs.Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(d => (Dir: d,
                State: File.Exists(Path.Combine(d, StateFile)) ? File.GetLastWriteTimeUtc(Path.Combine(d, StateFile)) : (DateTime?)null,
                Profile: Directory.Exists(Path.Combine(d, ProfileDir)) ? Directory.GetLastWriteTimeUtc(Path.Combine(d, ProfileDir)) : (DateTime?)null))
            .Where(x => x.State is not null || x.Profile is not null)
            .OrderByDescending(x => x.State ?? DateTime.MinValue)
            .ThenByDescending(x => x.Profile ?? DateTime.MinValue)
            .Select(x => x.Dir)
            .FirstOrDefault();

    /// <summary>Copies whatever <paramref name="target"/> is missing from the newest old copy. Best effort, never overwrites.</summary>
    public static void CarryOver(string target, IEnumerable<string> candidates)
    {
        var source = PickNewest(candidates.Where(c => !string.Equals(c, target, StringComparison.OrdinalIgnoreCase)));
        if (source is null) return;

        try { Directory.CreateDirectory(target); } catch (Exception) { return; }

        foreach (var file in new[] { StateFile, CoordsFile })
        {
            var from = Path.Combine(source, file);
            var to = Path.Combine(target, file);
            try { if (File.Exists(from) && !File.Exists(to)) File.Copy(from, to); } catch (Exception) { }
        }

        var profileFrom = Path.Combine(source, ProfileDir);
        var profileTo = Path.Combine(target, ProfileDir);
        try { if (Directory.Exists(profileFrom) && !Directory.Exists(profileTo)) DirectoryCopy.CopyAll(profileFrom, profileTo); }
        catch (Exception) { /* worst case: one fresh profile, one extra Cloudflare check */ }
    }
}
