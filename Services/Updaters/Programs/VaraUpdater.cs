using HamProgramAutoUpdate.Services.Updaters.Shared;

namespace HamProgramAutoUpdate.Services.Updaters.Programs;

/// <summary>One card for all five VARA modems (Chat, FM, HF, SAT, Terminal), like
/// RT Systems: only the products installed on this PC are checked and updated.
/// Each product's zip on downloads.winlink.org holds one Inno Setup exe.</summary>
public sealed class VaraUpdater : UpdaterBase
{
    private const string ListingUrl = WinlinkDownloads.BaseUrl + "VARA%20Products/";

    /// <summary>A VARA product: the name its zip starts with and where its exe may be.</summary>
    public sealed record Product(string Name, string[] ExePaths);

    public static readonly Product[] Products =
    {
        // Checked against the real installers (2026-12-01): Chat and Terminal install
        // into the same C:\VARA folder as HF; FM and SAT have their own folders.
        new("VARA Chat", new[] { @"C:\VARA\VARA Chat.exe" }),
        new("VARA FM", new[] { @"C:\VARA FM\VARAFM.exe", @"C:\VARA FM\VARA FM.exe" }),
        new("VARA HF", new[] { @"C:\VARA\VARA.exe", @"C:\VARA HF\VARA.exe" }),
        new("VARA SAT", new[] { @"C:\VARA SAT\VARASAT.exe" }),
        new("VARA Terminal", new[] { @"C:\VARA\VARA Terminal.exe" }),
    };

    public VaraUpdater() : base("vara", "VARA", DetectVara)
    {
    }

    private static string? FindExe(Product p) => p.ExePaths.FirstOrDefault(File.Exists);

    private static DetectedTarget DetectVara()
    {
        var first = Products.Select(FindExe).FirstOrDefault(e => e is not null);
        return first is null
            ? DetectedTarget.NotFound
            : DetectedTarget.Found(Path.GetDirectoryName(first), FileVersionHelper.ReadFileVersion(first));
    }

    /// <summary>The zip whose name is the product name, a space and a version
    /// ("VARA FM v4.4.3 setup.zip"); "VARA" alone must not match "VARA FM".</summary>
    public static string? FindZip(IEnumerable<string> zips, string productName) =>
        zips.FirstOrDefault(u => WinlinkDownloads.FileName(u).StartsWith(productName + " v", StringComparison.OrdinalIgnoreCase));

    public override async Task<UpdateResult> RunAsync(UpdaterContext ctx)
    {
        var installed = Products.Select(p => (product: p, exe: FindExe(p))).Where(x => x.exe is not null).ToList();
        if (installed.Count == 0)
        {
            ctx.Log.Line("No VARA programs are installed on this PC - skipping.");
            ctx.Log.Line("VARA Updater completed successfully");
            return UpdateResult.Skipped("Not installed");
        }

        ctx.Log.Line($"Checking {ListingUrl} for the latest versions...");
        IReadOnlyList<string> zips;
        try
        {
            zips = await WinlinkDownloads.ListZipsAsync(ctx, ListingUrl);
        }
        catch (Exception ex)
        {
            ctx.Log.Line($"VARA Updater FAILED: could not reach the download page ({ex.Message})");
            return UpdateResult.Failed(ex.Message);
        }

        var updated = new List<string>();
        var failures = new List<string>();
        foreach (var (product, exe) in installed)
        {
            var current = FileVersionHelper.ReadFileVersion(exe!);
            var zipUrl = FindZip(zips, product.Name);
            var latest = zipUrl is null ? null : WinlinkDownloads.VersionFromName(zipUrl);
            if (zipUrl is null || latest is null)
            {
                ctx.Log.Line($"{product.Name}: no download found on the page");
                failures.Add(product.Name);
                continue;
            }

            if (!ctx.Force && !FileVersionHelper.IsNewer(latest, current))
            {
                ctx.Log.Line($"{product.Name}: already up to date (installed {current ?? "unknown"}, latest {latest}).");
                continue;
            }

            ctx.Log.Line($"{product.Name}: new version available: {latest} (installed: {current ?? "unknown"})");
            if (ctx.DryRun)
            {
                ctx.Log.Line($"{product.Name}: dry run - would download and install {latest}.");
                continue;
            }

            ctx.Log.Line($"{product.Name}: downloading {zipUrl} ...");
            var (ok, message) = await WinlinkDownloads.DownloadAndInstallAsync(ctx, zipUrl, "VaraUpdate");
            if (ok)
            {
                ctx.Log.Line($"{product.Name}: updated to {latest}.");
                updated.Add($"{product.Name} {latest}");
            }
            else
            {
                ctx.Log.Line($"{product.Name}: FAILED: {message}");
                failures.Add(product.Name);
            }
        }

        if (failures.Count > 0)
        {
            var summary = "Could not update: " + string.Join(", ", failures);
            ctx.Log.Line($"VARA Updater FAILED: {summary}");
            return UpdateResult.Failed(summary);
        }

        if (ctx.DryRun)
        {
            ctx.Log.Line("Update Check Finished (dry run).");
            return UpdateResult.UpToDate("Dry run");
        }

        ctx.Log.Line("VARA Updater completed successfully");
        return updated.Count > 0 ? UpdateResult.Updated(string.Join(", ", updated)) : UpdateResult.UpToDate();
    }
}
