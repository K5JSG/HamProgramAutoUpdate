using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using HamProgramAutoUpdate.Services;
using HamProgramAutoUpdate.Services.Updaters.Shared;
using AppInfo = HamProgramAutoUpdate.AppInfo;

namespace HamProgramAutoUpdate.Services.Updaters.Programs;

/// <summary>
/// RealVNC Connect (the combined Server + Viewer MSI). realvnc.com refuses
/// plain HTTP clients and some PCs' browsers too (seen: 403 on one laptop),
/// so this never reads that site. The file host downloads.realvnc.com is open
/// and always serves the newest build as ...-Latest-Windows-en.msi. A HEAD
/// request gives that file's ETag; only when the ETag changes is the MSI
/// downloaded, its ProductVersion read, and the pair remembered. That same
/// download is the one installed when it is newer, through msiexec.
/// </summary>
public sealed class RealVncUpdater : UpdaterBase
{
    private const string LatestUrl =
        "https://downloads.realvnc.com/download/file/realvnc-connect/RealVNC-Connect-Latest-Windows-en.msi";

    // "RealVNC Connect 8.6.2" only: not the Viewer-only package or the admin templates.
    private static readonly Regex DisplayNameRegex =
        new(@"^RealVNC Connect \d", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public RealVncUpdater() : base("realvnc", "RealVNC Connect", DetectRealVnc)
    {
    }

    private static DetectedTarget DetectRealVnc()
    {
        var entry = RegistryUninstallLookup.FindByDisplayNameSubstring("RealVNC Connect");
        if (entry is null || !DisplayNameRegex.IsMatch(entry.DisplayName)) return DetectedTarget.NotFound;
        return DetectedTarget.Found(entry.InstallLocation, entry.DisplayVersion);
    }

    /// <summary>The ETag and version of the last "Latest" MSI that was opened.</summary>
    public sealed record LatestInfo(string ETag, string Version)
    {
        public bool Matches(string etag) => !string.IsNullOrEmpty(etag) && etag == ETag && !string.IsNullOrEmpty(Version);

        public static LatestInfo? Load(string path)
        {
            try { return File.Exists(path) ? JsonSerializer.Deserialize<LatestInfo>(File.ReadAllText(path)) : null; }
            catch (Exception) { return null; }
        }

        public void Save(string path)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, JsonSerializer.Serialize(this));
            }
            catch (Exception) { /* only a cache; the next run just downloads again */ }
        }
    }

    private static string CachePath => Path.Combine(HistoryStore.StateDir, "realvnc_latest.json");

    public override async Task<UpdateResult> RunAsync(UpdaterContext ctx)
    {
        var target = DetectTarget();
        if (!target.IsInstalled) return SkipNotInstalled(ctx);

        ctx.Log.Line("Checking downloads.realvnc.com for the latest build...");
        string etag;
        try
        {
            etag = await GetETagAsync(ctx);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ctx.Log.Line($"RealVNC Connect Updater FAILED: could not reach the download site ({ex.Message})");
            return UpdateResult.Failed(ex.Message);
        }

        var tempDir = Path.Combine(AppPaths.TempDir, $"RealVncUpdate_{Guid.NewGuid():N}");
        var msiPath = Path.Combine(tempDir, "RealVNC-Connect-Latest-Windows-en.msi");
        var haveMsi = false;
        try
        {
            var cached = LatestInfo.Load(CachePath);
            string latest;
            if (cached is not null && cached.Matches(etag))
            {
                latest = cached.Version;
            }
            else
            {
                if (ctx.DryRun)
                {
                    ctx.Log.Line("A new build is published; its version is read after downloading it (dry run: not downloaded).");
                    ctx.Log.Line("Update Check Finished (dry run).");
                    return UpdateResult.UpToDate("Dry run");
                }

                Directory.CreateDirectory(tempDir);
                var read = await DownloadAsync(ctx, msiPath);
                if (read is not null) return read;
                haveMsi = true;

                var version = MsiProperties.Read(msiPath, "ProductVersion");
                if (string.IsNullOrWhiteSpace(version))
                {
                    ctx.Log.Line("RealVNC Connect Updater FAILED: could not read the version from the downloaded installer");
                    return UpdateResult.Failed("Version not readable");
                }
                latest = version;
                new LatestInfo(etag, latest).Save(CachePath);
            }

            var current = target.Version;
            if (!ctx.Force && !FileVersionHelper.IsNewer(latest, current))
            {
                ctx.Log.Line($"Already up to date (installed {current ?? "unknown"}, latest {latest}).");
                ctx.Log.Line("RealVNC Connect Updater completed successfully");
                return UpdateResult.UpToDate();
            }

            ctx.Log.Line($"New version available: {latest} (installed: {current ?? "unknown"})");
            if (ctx.DryRun)
            {
                ctx.Log.Line($"Dry run - would download and install {latest}.");
                ctx.Log.Line("Update Check Finished (dry run).");
                return UpdateResult.UpToDate("Dry run");
            }

            if (!AppInfo.IsElevated)
            {
                ctx.Log.Line("RealVNC Connect Updater FAILED: administrator privileges are required to install updates");
                return UpdateResult.Failed("Not elevated");
            }

            if (!haveMsi)
            {
                Directory.CreateDirectory(tempDir);
                var failed = await DownloadAsync(ctx, msiPath);
                if (failed is not null) return failed;
            }

            ctx.Log.Line("Installing silently via msiexec...");
            var (installOk, exitCode, message) = await MsiInstaller.InstallAsync(
                msiPath, Path.Combine(tempDir, "install.log"), ctx.CancellationToken);
            if (!installOk)
            {
                ctx.Log.Line($"RealVNC Connect Updater FAILED: {message} (exit code {exitCode})");
                return UpdateResult.Failed(message);
            }

            ctx.Log.Line($"Updated to {latest}. {message}");
            ctx.Log.Line("RealVNC Connect Updater completed successfully");
            return UpdateResult.Updated(latest);
        }
        finally
        {
            try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true); } catch (Exception) { }
        }
    }

    /// <summary>Downloads the Latest MSI; returns a failed result, or null on success.</summary>
    private static async Task<UpdateResult?> DownloadAsync(UpdaterContext ctx, string msiPath)
    {
        ctx.Log.Line($"Downloading {LatestUrl} ...");
        var (ok, error) = await HttpDownloader.DownloadToFileAsync(ctx.Http, LatestUrl, msiPath, ctx.CancellationToken);
        if (ok) return null;
        ctx.Log.Line($"RealVNC Connect Updater FAILED: download failed ({error})");
        return UpdateResult.Failed(error ?? "Download failed");
    }

    private static async Task<string> GetETagAsync(UpdaterContext ctx)
    {
        using var request = new HttpRequestMessage(HttpMethod.Head, LatestUrl);
        request.Headers.UserAgent.ParseAdd("HamProgramAutoUpdate");
        using var response = await ctx.Http.SendAsync(request, ctx.CancellationToken);
        response.EnsureSuccessStatusCode();
        return response.Headers.ETag?.Tag ?? response.Content.Headers.LastModified?.ToString("O") ?? "";
    }
}
