using HamProgramAutoUpdate.Services;
using HamProgramAutoUpdate.Services.Updaters.Shared;
using AppInfo = HamProgramAutoUpdate.AppInfo;

namespace HamProgramAutoUpdate.Services.Updaters.Programs;

/// <summary>
/// The two programs from the private 3D Filament Management repo
/// (K5JSG/3D-Filament-Management-Bridge): the bridge, which runs as a Windows
/// service, and the manager, a tray program. One release carries one Inno
/// Setup "-setup.exe" for each, so a card picks its own asset by file-name
/// prefix. Same shape as the other private cards: GitHub Releases API with a
/// read-only token (PrivateGitHubRepo), silent install, installed version read
/// from the Installed Apps entry.
///
/// Token: its own filament_management_config.json (shared by both cards, one
/// repo), otherwise another private card's token file.
///
/// The bridge's installer stops and restarts its own service and keeps the
/// printer address and the spool data, so it installs from any elevated run,
/// the nightly SYSTEM run included. The manager is closed by its installer and
/// started again here if it was running.
/// </summary>
public abstract class FilamentManagementUpdater : UpdaterBase
{
    private const string Repository = "K5JSG/3D-Filament-Management-Bridge";

    /// <param name="AssetPrefix">Start of the setup file name in the release.</param>
    /// <param name="RestartTray">Start the program again after an update (a tray
    /// program; the bridge is a service and restarts itself).</param>
    protected sealed record Product(string Key, string Name, string ExeName, string AssetPrefix, bool RestartTray);

    private readonly Product _product;

    private static string OwnTokenFilePath => PrivateGitHubRepo.TokenFilePath("filament_management_config.json");

    protected FilamentManagementUpdater(Product product) : base(product.Key, product.Name, () => Detect(product))
    {
        _product = product;
    }

    private static DetectedTarget Detect(Product product)
    {
        var entry = RegistryUninstallLookup.FindByDisplayNameSubstring(product.Name);
        if (entry is null || !string.Equals(entry.DisplayName, product.Name, StringComparison.OrdinalIgnoreCase))
            return DetectedTarget.NotFound;

        var installDir = entry.InstallLocation;
        if (string.IsNullOrWhiteSpace(installDir))
        {
            var candidate = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "K5JSG", product.Name);
            if (Directory.Exists(candidate)) installDir = candidate;
        }

        var exe = installDir is { } dir && File.Exists(Path.Combine(dir, product.ExeName)) ? Path.Combine(dir, product.ExeName) : null;
        var version = !string.IsNullOrWhiteSpace(entry.DisplayVersion)
            ? entry.DisplayVersion
            : exe is not null ? FileVersionHelper.ReadFileVersion(exe) : null;
        return DetectedTarget.Found(exe ?? installDir, version);
    }

    /// <summary>The setup file for this program among a release's files (the
    /// release holds one "-setup.exe" per program), or null.</summary>
    public static string? PickAssetName(IEnumerable<string> names, string assetPrefix) =>
        names.FirstOrDefault(n =>
            n.StartsWith(assetPrefix, StringComparison.OrdinalIgnoreCase)
            && n.EndsWith("-setup.exe", StringComparison.OrdinalIgnoreCase));

    public override async Task<UpdateResult> RunAsync(UpdaterContext ctx)
    {
        var name = _product.Name;
        var target = DetectTarget();
        if (!target.IsInstalled) return SkipNotInstalled(ctx);

        var token = PrivateGitHubRepo.ResolveToken(ctx.Log, OwnTokenFilePath,
            PrivateGitHubRepo.TokenFilePath("claude_repo_hub_config.json"),
            PrivateGitHubRepo.TokenFilePath("hrd_bridge_config.json"),
            PrivateGitHubRepo.TokenFilePath("dxcc_charts_config.json"),
            QslSubmissionsUpdater.TokenFilePath,
            HamRadioVSPESwitcherUpdater.TokenFilePath);
        if (token is null)
        {
            ctx.Log.Line($"{name} Updater FAILED: no GitHub token configured - put a read-only token for {Repository} in {OwnTokenFilePath}");
            return UpdateResult.Failed("No GitHub token configured");
        }

        ctx.Log.Line($"Checking GitHub releases for {Repository}...");
        GitHubRelease? release;
        try
        {
            release = await PrivateGitHubRepo.FetchLatestReleaseAsync(ctx.Http, Repository, token, ctx.CancellationToken);
        }
        catch (Exception ex)
        {
            // A 404 here with a working token usually means the token doesn't
            // include this repo yet.
            ctx.Log.Line($"{name} Updater FAILED: could not reach the release on GitHub ({ex.Message}) - check the token has access to {Repository}");
            return UpdateResult.Failed(ex.Message);
        }

        if (release is null)
        {
            ctx.Log.Line($"{name} Updater FAILED: no release found");
            return UpdateResult.Failed("No release found");
        }

        var latest = release.TagName.TrimStart('v', 'V');
        var current = target.Version;

        if (!ctx.Force && !FileVersionHelper.IsNewer(latest, current))
        {
            ctx.Log.Line($"Already up to date (installed {current ?? "unknown"}, latest {latest}).");
            ctx.Log.Line($"{name} Updater completed successfully");
            return UpdateResult.UpToDate();
        }

        ctx.Log.Line($"New version available: {latest} (installed: {current ?? "unknown"})");

        var assetName = PickAssetName(release.Assets.Select(a => a.Name), _product.AssetPrefix);
        var asset = release.Assets.FirstOrDefault(a => a.Name == assetName);
        if (asset is null || string.IsNullOrEmpty(asset.ApiUrl))
        {
            ctx.Log.Line($"{name} Updater FAILED: no {_product.AssetPrefix}...-setup.exe release asset found");
            return UpdateResult.Failed("No matching release asset");
        }

        if (ctx.DryRun)
        {
            ctx.Log.Line($"Dry run - would download {asset.Name} and install {latest}.");
            ctx.Log.Line("Update Check Finished (dry run).");
            return UpdateResult.UpToDate("Dry run");
        }

        if (!AppInfo.IsElevated)
        {
            ctx.Log.Line($"{name} Updater FAILED: administrator privileges are required to install updates");
            return UpdateResult.Failed("Not elevated");
        }

        var installedExe = target.InstallPath is { } p && p.EndsWith(_product.ExeName, StringComparison.OrdinalIgnoreCase) ? p : null;
        var wasRunning = _product.RestartTray && installedExe is not null && ProcessFinder.FindByExePath(installedExe).Length > 0;

        var tempDir = Path.Combine(AppPaths.TempDir, $"FilamentUpdate_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var downloadPath = Path.Combine(tempDir, asset.Name);

        try
        {
            ctx.Log.Line($"Downloading {asset.Name} ...");
            var (downloadOk, downloadError) = await PrivateGitHubRepo.DownloadAssetAsync(
                ctx.Http, asset.ApiUrl, token, downloadPath, ctx.CancellationToken);
            if (!downloadOk)
            {
                ctx.Log.Line($"{name} Updater FAILED: download failed ({downloadError})");
                return UpdateResult.Failed(downloadError ?? "Download failed");
            }

            ctx.Log.Line(wasRunning ? "Installing silently (the running program will be closed and restarted)..." : "Installing silently...");
            var (installOk, exitCode) = await SilentExeInstaller.RunAsync(
                downloadPath,
                // /MERGETASKS only ever adds, so naming the desktop icon off
                // keeps an upgrade from touching the user's shortcuts (only
                // the manager has that task; the bridge ignores it).
                new[] { "/VERYSILENT", "/SUPPRESSMSGBOXES", "/NORESTART", "/MERGETASKS=!desktopicon" },
                ctx.CancellationToken,
                timeout: TimeSpan.FromMinutes(5));
            if (!installOk)
            {
                ctx.Log.Line($"{name} Updater FAILED: installer exited with code {exitCode}");
                return UpdateResult.Failed($"Installer exit code {exitCode}");
            }

            if (wasRunning && installedExe is not null) ClaudeRepoHubUpdater.RestartTray(ctx, installedExe);

            ctx.Log.Line($"Updated to {latest}.");
            ctx.Log.Line($"{name} Updater completed successfully");
            return UpdateResult.Updated(latest);
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch (Exception) { }
        }
    }
}

/// <summary>The 3D Printer Bridge: a Windows service on the PC that reads the printer.</summary>
public sealed class FilamentBridgeUpdater : FilamentManagementUpdater
{
    public FilamentBridgeUpdater() : base(new Product(
        "filament_bridge", "3D Printer Bridge", "FilamentBridge.Service.exe", "3DPrinterBridge-", RestartTray: false))
    {
    }
}

/// <summary>The Filament RFID &amp; Inventory Manager: the tray program for scanning and tagging spools.</summary>
public sealed class FilamentManagerUpdater : FilamentManagementUpdater
{
    public FilamentManagerUpdater() : base(new Product(
        "filament_manager", "Filament RFID & Inventory Manager", "FilamentManager.exe", "FilamentManager-", RestartTray: true))
    {
    }
}
