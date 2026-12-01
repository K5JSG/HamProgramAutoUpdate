using HamProgramAutoUpdate.Services.Updaters.Shared;

namespace HamProgramAutoUpdate.Services.Updaters.Programs;

/// <summary>Winlink Express: reads the newest Winlink_Express_install zip from
/// downloads.winlink.org and runs its Inno Setup exe silently. The registry
/// DisplayVersion is stale, so the installed version comes from the exe.</summary>
public sealed class WinlinkExpressUpdater : UpdaterBase
{
    private const string ListingUrl = WinlinkDownloads.BaseUrl + "User%20Programs/";

    public WinlinkExpressUpdater() : base("winlink", "Winlink Express", TargetDetectors.FixedPaths(
        @"C:\RMS Express\RMS Express.exe",
        @"C:\Program Files (x86)\RMS Express\RMS Express.exe"))
    {
    }

    /// <summary>The newest Winlink Express zip in a listing and its version.</summary>
    public static (string? url, string? version) PickLatest(IEnumerable<string> zips)
    {
        string? bestUrl = null;
        string? bestVersion = null;
        foreach (var url in zips.Where(u =>
                     WinlinkDownloads.FileName(u).StartsWith("Winlink_Express_install", StringComparison.OrdinalIgnoreCase)))
        {
            var version = WinlinkDownloads.VersionFromName(url);
            if (version is null) continue;
            if (bestVersion is null || FileVersionHelper.IsNewer(version, bestVersion))
            {
                bestUrl = url;
                bestVersion = version;
            }
        }
        return (bestUrl, bestVersion);
    }

    public override async Task<UpdateResult> RunAsync(UpdaterContext ctx)
    {
        var target = DetectTarget();
        if (!target.IsInstalled) return SkipNotInstalled(ctx);

        ctx.Log.Line($"Checking {ListingUrl} for the latest version...");
        string? zipUrl;
        string? latest;
        try
        {
            var zips = await WinlinkDownloads.ListZipsAsync(ctx, ListingUrl);
            (zipUrl, latest) = PickLatest(zips);
        }
        catch (Exception ex)
        {
            ctx.Log.Line($"Winlink Express Updater FAILED: could not reach the download page ({ex.Message})");
            return UpdateResult.Failed(ex.Message);
        }

        if (zipUrl is null || latest is null)
        {
            ctx.Log.Line("Winlink Express Updater FAILED: no Winlink Express download found on the page");
            return UpdateResult.Failed("Version not found on download page");
        }

        var current = target.Version;
        if (!ctx.Force && !FileVersionHelper.IsNewer(latest, current))
        {
            ctx.Log.Line($"Already up to date (installed {current ?? "unknown"}, latest {latest}).");
            ctx.Log.Line("Winlink Express Updater completed successfully");
            return UpdateResult.UpToDate();
        }

        ctx.Log.Line($"New version available: {latest} (installed: {current ?? "unknown"})");
        if (ctx.DryRun)
        {
            ctx.Log.Line($"Dry run - would download and install {latest}.");
            ctx.Log.Line("Update Check Finished (dry run).");
            return UpdateResult.UpToDate("Dry run");
        }

        ctx.Log.Line($"Downloading {zipUrl} ...");
        var (ok, message) = await WinlinkDownloads.DownloadAndInstallAsync(ctx, zipUrl, "WinlinkUpdate");
        if (!ok)
        {
            ctx.Log.Line($"Winlink Express Updater FAILED: {message}");
            return UpdateResult.Failed(message);
        }

        ctx.Log.Line($"Updated to {latest}.");
        ctx.Log.Line("Winlink Express Updater completed successfully");
        return UpdateResult.Updated(latest);
    }
}
