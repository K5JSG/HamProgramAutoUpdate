using System.Diagnostics;
using HamProgramAutoUpdate.Services.Updaters.Programs.Chirp;

namespace HamProgramAutoUpdate.Services.Updaters.Shared;

/// <summary>Reads a page, or saves a download, with a real Chrome/Edge on a hidden
/// desktop, for sites that refuse plain HTTP clients (downloads.winlink.org). It
/// only loads the page like a person would: it does not click or solve any
/// challenge, so if the site shows one the call fails with a plain message.</summary>
public static class BrowserFetch
{
    private static readonly TimeSpan PageTimeout = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan DownloadTimeout = TimeSpan.FromMinutes(5);

    /// <summary>The page's HTML once it has loaded (a listing page, not a challenge).</summary>
    public static Task<string> GetHtmlAsync(UpdaterContext ctx, string url) =>
        WithBrowserAsync(ctx, null, async (cdp, ct) =>
        {
            await cdp.NavigateAsync(url, ct);
            return await WaitForPageAsync(cdp, ct);
        });

    /// <summary>Downloads <paramref name="url"/> into <paramref name="destPath"/>.</summary>
    public static Task<string> DownloadAsync(UpdaterContext ctx, string url, string destPath)
    {
        var downloadDir = Path.Combine(Path.GetDirectoryName(destPath)!, "browser_dl");
        Directory.CreateDirectory(downloadDir);
        return WithBrowserAsync(ctx, downloadDir, async (cdp, ct) =>
        {
            await cdp.SetDownloadBehaviorAsync(downloadDir, ct);
            await cdp.NavigateAsync(url, ct);
            var deadline = DateTime.UtcNow + DownloadTimeout;
            while (DateTime.UtcNow < deadline)
            {
                ct.ThrowIfCancellationRequested();
                var files = Directory.GetFiles(downloadDir);
                if (files.Length > 0 && files.All(f => !f.EndsWith(".crdownload", StringComparison.OrdinalIgnoreCase)))
                {
                    await Task.Delay(500, ct);
                    File.Move(files[0], destPath, overwrite: true);
                    return destPath;
                }
                await Task.Delay(500, ct);
            }
            throw new TimeoutException("the browser did not finish the download in time");
        });
    }

    private static async Task<string> WaitForPageAsync(ChromeDevToolsClient cdp, CancellationToken ct)
    {
        var deadline = DateTime.UtcNow + PageTimeout;
        while (DateTime.UtcNow < deadline)
        {
            ct.ThrowIfCancellationRequested();
            await Task.Delay(1000, ct);
            var html = await cdp.EvaluateAsync<string>("(document.documentElement ? document.documentElement.outerHTML : '')", ct);
            if (string.IsNullOrEmpty(html)) continue;
            if (html.Contains("HREF=", StringComparison.OrdinalIgnoreCase)) return html;
            if (html.Contains("Just a moment", StringComparison.OrdinalIgnoreCase) ||
                html.Contains("cf-challenge", StringComparison.OrdinalIgnoreCase))
                continue; // may clear on its own; never clicked
        }
        throw new TimeoutException("the page did not load (the site may be showing a human check)");
    }

    private static async Task<T> WithBrowserAsync<T>(
        UpdaterContext ctx, string? downloadDir, Func<ChromeDevToolsClient, CancellationToken, Task<T>> work)
    {
        var chromePath = ChromeLocator.Find() ?? throw new InvalidOperationException("no Chrome or Edge install found");
        var profileDir = Path.Combine(AppPaths.TempDir, $"BrowserFetch_{Guid.NewGuid():N}");
        Directory.CreateDirectory(profileDir);
        var desktopName = $"hau_fetch_{Environment.ProcessId}_{Guid.NewGuid():N}";
        var hDesktop = HiddenDesktopAutomation.CreateHiddenDesktop(desktopName);
        Process? chrome = null;
        ChromeDevToolsClient? cdp = null;
        try
        {
            var args = string.Join(' ', "--remote-debugging-port=0", $"\"--user-data-dir={profileDir}\"",
                "--no-first-run", "--no-default-browser-check", "--password-store=basic",
                "--disable-component-update", "--disable-background-networking", "about:blank");
            ctx.Log.Line("Opening the page in a hidden browser (the site refuses plain downloads)...");
            chrome = HiddenDesktopAutomation.StartOnDesktop(chromePath, args, desktopName);

            var port = await WaitForPortAsync(profileDir, ctx.CancellationToken)
                ?? throw new InvalidOperationException("the browser never started");
            cdp = await ChromeDevToolsClient.ConnectAsync(port, TimeSpan.FromSeconds(20), ctx.CancellationToken);
            return await work(cdp, ctx.CancellationToken);
        }
        finally
        {
            if (cdp is not null) await cdp.DisposeAsync();
            try { if (chrome is { HasExited: false }) chrome.Kill(entireProcessTree: true); } catch (Exception) { }
            chrome?.Dispose();
            HiddenDesktopAutomation.DestroyDesktop(hDesktop);
            await Task.Delay(500);
            try { Directory.Delete(profileDir, recursive: true); } catch (Exception) { }
        }
    }

    private static async Task<int?> WaitForPortAsync(string profileDir, CancellationToken ct)
    {
        var portFile = Path.Combine(profileDir, "DevToolsActivePort");
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(20);
        while (DateTime.UtcNow < deadline)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                if (File.Exists(portFile) &&
                    int.TryParse((await File.ReadAllLinesAsync(portFile, ct)).FirstOrDefault(), out var port))
                    return port;
            }
            catch (IOException) { }
            await Task.Delay(200, ct);
        }
        return null;
    }
}
