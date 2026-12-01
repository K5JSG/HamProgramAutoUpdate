using System.Net.Http;
using System.IO.Compression;
using System.Text.RegularExpressions;

namespace HamProgramAutoUpdate.Services.Updaters.Shared;

/// <summary>Shared by the Winlink Express and VARA updaters. downloads.winlink.org
/// sits behind Cloudflare, which refuses the default client user agent, so every
/// request here carries a browser-style one. Each product is a zip holding one
/// Inno Setup exe.</summary>
public static class WinlinkDownloads
{
    public const string BaseUrl = "https://downloads.winlink.org/";

    private const string BrowserAgent =
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0 Safari/537.36";

    private static readonly Regex HrefRegex =
        new("HREF=\"(?<href>[^\"]+\\.zip)\"", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex VersionRegex =
        new(@"(?<![\d.])v?(\d+(?:[.-]\d+)+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static void SetAgent(HttpRequestMessage request) =>
        request.Headers.UserAgent.ParseAdd(BrowserAgent);

    /// <summary>Every .zip link in a directory listing, as absolute urls.</summary>
    public static async Task<IReadOnlyList<string>> ListZipsAsync(UpdaterContext ctx, string listingUrl)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, listingUrl);
            SetAgent(request);
            using var response = await ctx.Http.SendAsync(request, ctx.CancellationToken);
            response.EnsureSuccessStatusCode();
            return ParseZipLinks(await response.Content.ReadAsStringAsync(ctx.CancellationToken));
        }
        catch (HttpRequestException)
        {
            // Cloudflare refuses plain HTTP clients here; a real browser is let in.
            return ParseZipLinks(await BrowserFetch.GetHtmlAsync(ctx, listingUrl));
        }
    }

    public static IReadOnlyList<string> ParseZipLinks(string html) =>
        HrefRegex.Matches(html)
            .Select(m => new Uri(new Uri(BaseUrl), m.Groups["href"].Value).AbsoluteUri)
            .ToList();

    /// <summary>The decoded file name of a zip url.</summary>
    public static string FileName(string url) =>
        Uri.UnescapeDataString(Path.GetFileName(new Uri(url).AbsolutePath));

    /// <summary>The version in a zip file name: "v4.9.3" (VARA) or "1-8-6-0" (Winlink),
    /// returned with dots. Null when the name carries none.</summary>
    public static string? VersionFromName(string url)
    {
        var m = VersionRegex.Match(FileName(url));
        return m.Success ? m.Groups[1].Value.Replace('-', '.') : null;
    }

    /// <summary>Downloads the zip, extracts it and runs the one setup exe silently.</summary>
    public static async Task<(bool ok, string message)> DownloadAndInstallAsync(
        UpdaterContext ctx, string zipUrl, string tempPrefix)
    {
        var tempDir = Path.Combine(AppPaths.TempDir, $"{tempPrefix}_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            var zipPath = Path.Combine(tempDir, "setup.zip");
            var (downloaded, error) = await HttpDownloader.DownloadToFileAsync(
                ctx.Http, zipUrl, zipPath, ctx.CancellationToken, attempts: 1, minSizeBytes: 100_000, configureRequest: SetAgent);
            if (!downloaded)
            {
                ctx.Log.Line($"Plain download refused ({error}) - trying the hidden browser.");
                await BrowserFetch.DownloadAsync(ctx, zipUrl, zipPath);
                if (!File.Exists(zipPath) || new FileInfo(zipPath).Length < 100_000)
                    return (false, "download failed (browser saved no usable file)");
            }

            var extractDir = Path.Combine(tempDir, "x");
            ZipFile.ExtractToDirectory(zipPath, extractDir);
            var exe = Directory.EnumerateFiles(extractDir, "*.exe", SearchOption.AllDirectories).FirstOrDefault();
            if (exe is null || !HttpDownloader.LooksLikeExe(exe)) return (false, "no setup exe found in the zip");

            var kind = SilentExeInstaller.Sniff(exe);
            var args = SilentExeInstaller.DefaultSilentArgs(kind == InstallerKind.Unknown ? InstallerKind.Inno : kind);
            var (ok, exitCode) = await SilentExeInstaller.RunAsync(
                exe, args, ctx.CancellationToken, TimeSpan.FromMinutes(10));
            return ok ? (true, "installed") : (false, $"installer failed (exit code {exitCode})");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return (false, ex.Message);
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch (Exception) { }
        }
    }
}
