using System.Net.Http;
using System.Text.RegularExpressions;
using HamProgramAutoUpdate.Services;
using HamProgramAutoUpdate.Services.Updaters.Shared;
using AppInfo = HamProgramAutoUpdate.AppInfo;

namespace HamProgramAutoUpdate.Services.Updaters.Programs;

/// <summary>
/// RealVNC Connect (the combined Server + Viewer MSI). realvnc.com sits behind
/// Cloudflare, which refuses plain HTTP clients, so the download page is read
/// with a hidden browser when a plain request fails. The MSI itself comes from
/// downloads.realvnc.com, which is open, and the page names every file with its
/// version (RealVNC-Connect-8.6.2-Windows-en.msi). Installed through msiexec.
/// </summary>
public sealed class RealVncUpdater : UpdaterBase
{
    private const string PageUrl = "https://www.realvnc.com/en/connect/download/combined/";
    private const string FileBase = "https://downloads.realvnc.com/download/file/realvnc-connect/";

    // "RealVNC Connect 8.6.2" only: not the Viewer-only package or the admin templates.
    private static readonly Regex DisplayNameRegex =
        new(@"^RealVNC Connect \d", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex MsiRegex =
        new(@"RealVNC-Connect-(\d+\.\d+\.\d+)-Windows-en\.msi", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public RealVncUpdater() : base("realvnc", "RealVNC Connect", DetectRealVnc)
    {
    }

    private static DetectedTarget DetectRealVnc()
    {
        var entry = RegistryUninstallLookup.FindByDisplayNameSubstring("RealVNC Connect");
        if (entry is null || !DisplayNameRegex.IsMatch(entry.DisplayName)) return DetectedTarget.NotFound;
        return DetectedTarget.Found(entry.InstallLocation, entry.DisplayVersion);
    }

    /// <summary>The highest combined-installer version named on the page, or null.</summary>
    public static string? PickLatest(string html)
    {
        string? best = null;
        foreach (Match m in MsiRegex.Matches(html))
        {
            var version = m.Groups[1].Value;
            if (best is null || FileVersionHelper.IsNewer(version, best)) best = version;
        }
        return best;
    }

    public override async Task<UpdateResult> RunAsync(UpdaterContext ctx)
    {
        var target = DetectTarget();
        if (!target.IsInstalled) return SkipNotInstalled(ctx);

        ctx.Log.Line($"Checking {PageUrl} for the latest version...");
        string? latest;
        try
        {
            latest = PickLatest(await GetPageAsync(ctx));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ctx.Log.Line($"RealVNC Connect Updater FAILED: could not reach the download page ({ex.Message})");
            return UpdateResult.Failed(ex.Message);
        }

        if (latest is null)
        {
            ctx.Log.Line("RealVNC Connect Updater FAILED: no version found on the download page");
            return UpdateResult.Failed("Version not found on download page");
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

        var tempDir = Path.Combine(AppPaths.TempDir, $"RealVncUpdate_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var fileName = $"RealVNC-Connect-{latest}-Windows-en.msi";
        var msiPath = Path.Combine(tempDir, fileName);

        try
        {
            ctx.Log.Line($"Downloading {FileBase}{fileName} ...");
            var (downloadOk, downloadError) = await HttpDownloader.DownloadToFileAsync(
                ctx.Http, FileBase + fileName, msiPath, ctx.CancellationToken);
            if (!downloadOk)
            {
                ctx.Log.Line($"RealVNC Connect Updater FAILED: download failed ({downloadError})");
                return UpdateResult.Failed(downloadError ?? "Download failed");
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
            try { Directory.Delete(tempDir, recursive: true); } catch (Exception) { }
        }
    }

    private static async Task<string> GetPageAsync(UpdaterContext ctx)
    {
        try
        {
            return await HttpDownloader.GetStringAsync(ctx.Http, PageUrl, ctx.CancellationToken);
        }
        catch (HttpRequestException)
        {
            // Cloudflare refuses plain HTTP clients here; a real browser is let in.
            return await BrowserFetch.GetHtmlAsync(ctx, PageUrl);
        }
    }
}
