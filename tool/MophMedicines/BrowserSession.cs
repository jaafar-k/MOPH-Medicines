using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;

namespace MophMedicines;

internal sealed class BrowserSession : IAsyncDisposable
{
    private readonly string profile;
    private readonly Process browser;

    private BrowserSession(string profile, Process browser, CdpClient cdp)
    {
        this.profile = profile;
        this.browser = browser;
        Client = cdp;
    }

    public CdpClient Client { get; }

    public bool IsAlive
    {
        get
        {
            try
            {
                return !browser.HasExited;
            }
            catch
            {
                return false;
            }
        }
    }

    public static async Task<BrowserSession> OpenAsync(CancellationToken cancellationToken)
    {
        var browserPath = FindBrowser();
        if (browserPath == null)
        {
            throw new InvalidOperationException("يلزم Microsoft Edge أو Google Chrome. ثبّت أحدهما ثم أعد المحاولة.");
        }

        var profile = Path.Combine(Path.GetTempPath(), "moph-medicines-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(profile);
        var port = FreePort();
        var browser = StartBrowser(browserPath, profile, port);
        CdpClient? cdp = null;
        try
        {
            await WaitForDebuggerAsync(port, cancellationToken);
            cdp = new CdpClient();
            var version = await ReadDebuggerVersionAsync(port, cancellationToken);
            await cdp.ConnectAsync(version, cancellationToken);
            await cdp.AttachToPageAsync(cancellationToken);
            return new BrowserSession(profile, browser, cdp);
        }
        catch
        {
            if (cdp != null)
            {
                await cdp.DisposeAsync();
            }

            StopBrowser(browser);
            TryDelete(profile);
            throw;
        }
    }

    public async ValueTask DisposeAsync()
    {
        await Client.DisposeAsync();
        StopBrowser(browser);
        TryDelete(profile);
    }

    private static string? FindBrowser()
    {
        if (OperatingSystem.IsWindows())
        {
            var roots = new[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            };
            foreach (var root in roots)
            {
                var edge = Path.Combine(root, "Microsoft", "Edge", "Application", "msedge.exe");
                if (File.Exists(edge))
                {
                    return edge;
                }
            }

            foreach (var root in roots)
            {
                var chrome = Path.Combine(root, "Google", "Chrome", "Application", "chrome.exe");
                if (File.Exists(chrome))
                {
                    return chrome;
                }
            }

            return null;
        }

        foreach (var candidate in new[] { "google-chrome-stable", "google-chrome", "chromium", "chromium-browser", "microsoft-edge" })
        {
            var path = FindOnPath(candidate);
            if (path != null)
            {
                return path;
            }
        }

        return null;
    }

    private static string? FindOnPath(string name)
    {
        var paths = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator);
        foreach (var folder in paths)
        {
            var candidate = Path.Combine(folder, name);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    private static Process StartBrowser(string browserPath, string profile, int port)
    {
        var arguments = string.Join(" ", new[]
        {
            "--disable-gpu",
            "--no-first-run",
            "--no-default-browser-check",
            $"--user-data-dir=\"{profile}\"",
            $"--remote-debugging-port={port}",
            "--remote-debugging-address=127.0.0.1",
            "--window-size=1100,800",
            "about:blank",
        });
        if (!OperatingSystem.IsWindows())
        {
            arguments = "--no-sandbox --disable-dev-shm-usage " + arguments;
        }

        var start = new ProcessStartInfo
        {
            FileName = browserPath,
            Arguments = arguments,
            UseShellExecute = false,
        };
        if (!OperatingSystem.IsWindows() && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY")))
        {
            start.Environment["DISPLAY"] = ":1";
        }

        return Process.Start(start) ?? throw new InvalidOperationException("تعذّر فتح المتصفح.");
    }

    private static async Task WaitForDebuggerAsync(int port, CancellationToken cancellationToken)
    {
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };
        for (var i = 0; i < 40; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                using var response = await client.GetAsync($"http://127.0.0.1:{port}/json/version", cancellationToken);
                if (response.IsSuccessStatusCode)
                {
                    return;
                }
            }
            catch (HttpRequestException)
            {
                // The browser is still starting.
            }
            catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                // The version request timed out while the browser was starting.
            }

            await Task.Delay(250, cancellationToken);
        }

        throw new InvalidOperationException("فُتح المتصفح، لكن البرنامج لم يستطع الاتصال به.");
    }

    private static async Task<string> ReadDebuggerVersionAsync(int port, CancellationToken cancellationToken)
    {
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
        using var document = JsonDocument.Parse(await client.GetStringAsync($"http://127.0.0.1:{port}/json/version", cancellationToken));
        return document.RootElement.GetProperty("webSocketDebuggerUrl").GetString()
            ?? throw new InvalidOperationException("تعذّر الاتصال بالمتصفح.");
    }

    private static int FreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    private static void StopBrowser(Process? browser)
    {
        if (browser == null)
        {
            return;
        }

        try
        {
            if (!browser.HasExited)
            {
                browser.Kill(entireProcessTree: true);
                browser.WaitForExit(5000);
            }
        }
        catch
        {
            // Closing the temporary browser is best-effort.
        }
        finally
        {
            browser.Dispose();
        }
    }

    private static void TryDelete(string folder)
    {
        try
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, true);
            }
        }
        catch
        {
            // The temporary browser profile can be removed later by the system.
        }
    }
}
