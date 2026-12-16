using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;

namespace MophMedicines;

internal sealed class MedicineExport
{
    private const string StartUrl = "https://moph.gov.lb/s/content/ujcwr2";

    public async Task<ExportResult> RunAsync(string outputPath, IProgress<ExportProgress> progress, CancellationToken cancellationToken, bool includeDetails)
    {
        var browserPath = FindBrowser();
        if (browserPath == null)
        {
            throw new InvalidOperationException("يلزم Microsoft Edge أو Google Chrome. ثبّت أحدهما ثم أعد المحاولة.");
        }

        var profile = Path.Combine(Path.GetTempPath(), "moph-medicines-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(profile);
        var port = FreePort();
        Process? browser = null;
        CdpClient? cdp = null;

        try
        {
            progress.Report(new ExportProgress("جارٍ فتح صفحة الوزارة...", 0, 0));
            browser = StartBrowser(browserPath, profile, port);
            await WaitForDebuggerAsync(port, cancellationToken);

            cdp = new CdpClient();
            var version = await ReadDebuggerVersionAsync(port, cancellationToken);
            await cdp.ConnectAsync(version, cancellationToken);
            await cdp.AttachToPageAsync(cancellationToken);
            await cdp.NavigateAsync(StartUrl, cancellationToken);
            await WaitForDirectoryAsync(cdp, progress, cancellationToken);

            progress.Report(new ExportProgress("جارٍ قراءة قائمة الأدوية...", 0, 0));
            var first = await FetchPagesAsync(cdp, [1], cancellationToken);
            var lastPage = first.LastPage;
            if (lastPage < 1 || first.Rows.Count == 0)
            {
                throw new InvalidOperationException("فُتحت صفحة الوزارة، لكن قائمة الأدوية كانت فارغة.");
            }

            var rows = new List<ListRow>(first.Rows.Count * lastPage);
            rows.AddRange(first.Rows);
            progress.Report(new ExportProgress($"جارٍ قراءة الصفحة 1 من {lastPage}...", 1, lastPage));

            for (var page = 2; page <= lastPage; page += 4)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var batch = Enumerable.Range(page, Math.Min(4, lastPage - page + 1)).ToArray();
                var fetched = await FetchPagesAsync(cdp, batch, cancellationToken);
                rows.AddRange(fetched.Rows);
                var done = Math.Min(page + batch.Length - 1, lastPage);
                progress.Report(new ExportProgress($"جارٍ قراءة الصفحة {done} من {lastPage}...", done, lastPage));
            }

            // Promise.all returns each batch in page order, and each page keeps the site row order.
            var ids = rows.Select(row => row.Id).ToList();
            if (ids.Count != ids.Distinct(StringComparer.Ordinal).Count())
            {
                throw new InvalidOperationException("القائمة احتوت على صفوف مكررة، لذلك لم يُحفظ ملف الإكسل.");
            }

            var details = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
            if (includeDetails)
            {
                for (var i = 0; i < ids.Count; i += 40)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var batch = ids.Skip(i).Take(40).ToArray();
                    var chunk = await FetchDetailsAsync(cdp, batch, cancellationToken);
                    foreach (var pair in chunk)
                    {
                        details[pair.Key] = pair.Value;
                    }

                    var done = Math.Min(i + batch.Length, ids.Count);
                    progress.Report(new ExportProgress($"جارٍ إضافة تفاصيل الأدوية {done} من {ids.Count}...", done, ids.Count));
                }

                var missing = ids.Where(id => !details.ContainsKey(id)).ToList();
                if (missing.Count > 0)
                {
                    throw new InvalidOperationException("تعذّر تحميل بعض تفاصيل الأدوية. أعد المحاولة بعد بضع دقائق.");
                }
            }

            progress.Report(new ExportProgress("جارٍ حفظ ملف الإكسل...", ids.Count, ids.Count));
            var sheetRows = BuildSheet(rows, details);
            var tempPath = outputPath + ".partial";
            XlsxWorkbook.Write(tempPath, sheetRows);
            if (File.Exists(outputPath))
            {
                File.Delete(outputPath);
            }
            File.Move(tempPath, outputPath);
            return new ExportResult(outputPath, sheetRows.Count);
        }
        finally
        {
            if (cdp != null)
            {
                await cdp.DisposeAsync();
            }

            StopBrowser(browser);
            TryDelete(profile);
        }
    }

    private static async Task WaitForDirectoryAsync(CdpClient cdp, IProgress<ExportProgress> progress, CancellationToken cancellationToken)
    {
        for (var second = 0; second < 120; second++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var state = await cdp.EvaluateAsync(
                "JSON.stringify({rows: document.querySelectorAll('.drug-row').length, title: document.title})",
                cancellationToken);
            using var document = JsonDocument.Parse(state.GetString() ?? "{}");
            var rows = document.RootElement.GetProperty("rows").GetInt32();
            if (rows > 0)
            {
                return;
            }

            progress.Report(new ExportProgress(
                "بانتظار قائمة الأدوية. إذا طلب المتصفح تأكيد أنك شخص، أكمل ذلك التحقق.",
                0,
                0));
            await Task.Delay(1000, cancellationToken);
        }

        throw new InvalidOperationException("لم تُفتح صفحة الوزارة. تحقق من الاتصال بالإنترنت ثم أعد المحاولة.");
    }

    private static async Task<PageBatch> FetchPagesAsync(CdpClient cdp, IReadOnlyList<int> pages, CancellationToken cancellationToken)
    {
        var pagesJson = JsonSerializer.Serialize(pages);
        var expression = $$"""
            (async () => {
              const pages = {{pagesJson}};
              const sleep = (ms) => new Promise((resolve) => setTimeout(resolve, ms));
              async function fetchPage(page) {
                let lastError = null;
                for (let attempt = 1; attempt <= 5; attempt++) {
                  try {
                    const url = page === 1 ? location.origin + location.pathname : location.origin + location.pathname + '?page=' + page;
                    const res = await fetch(url, { credentials: 'include', headers: { Accept: 'text/html' } });
                    if (!res.ok) throw new Error('HTTP ' + res.status);
                    const html = await res.text();
                    if (html.includes('Just a moment') || html.includes('cf-challenge')) throw new Error('challenge');
                    const doc = new DOMParser().parseFromString(html, 'text/html');
                    const rows = [...doc.querySelectorAll('.drug-row')].map((row) => {
                      const cells = [...row.querySelectorAll('td')].map((td) => td.textContent.replace(/\s+/g, ' ').trim());
                      return {
                        id: row.getAttribute('data-drug-id') || '',
                        atc: cells[0] || '',
                        name: cells[1] || '',
                        bg: cells[2] || '',
                        ingredients: cells[3] || '',
                        dosage: cells[4] || '',
                        form: cells[5] || '',
                        priceText: cells[6] || '',
                        page
                      };
                    });
                    const pageNumbers = [...doc.querySelectorAll('.pagination a.page-link')]
                      .map((a) => Number(new URL(a.href).searchParams.get('page')))
                      .filter((n) => Number.isFinite(n));
                    if (rows.length === 0) throw new Error('empty page');
                    return { rows, lastPage: pageNumbers.length ? Math.max(...pageNumbers) : page };
                  } catch (err) {
                    lastError = err;
                    await sleep(800 * attempt);
                  }
                }
                throw lastError;
              }
              const results = await Promise.all(pages.map((page) => fetchPage(page)));
              return {
                lastPage: Math.max(...results.map((item) => item.lastPage)),
                rows: results.flatMap((item) => item.rows)
              };
            })()
            """;

        var value = await cdp.EvaluateAsync(expression, cancellationToken);
        var batch = JsonSerializer.Deserialize<PageBatch>(value.GetRawText(), JsonOptions)
            ?? throw new InvalidOperationException("تعذّرت قراءة قائمة الأدوية.");
        if (batch.Rows.Any(row => string.IsNullOrWhiteSpace(row.Id)))
        {
            throw new InvalidOperationException("أحد صفوف الأدوية بلا رقم، لذلك لم يُحفظ ملف الإكسل.");
        }

        return batch;
    }

    private static async Task<Dictionary<string, JsonElement>> FetchDetailsAsync(CdpClient cdp, IReadOnlyList<string> ids, CancellationToken cancellationToken)
    {
        var idsJson = JsonSerializer.Serialize(ids);
        var expression = $$"""
            (async () => {
              const ids = {{idsJson}};
              const sleep = (ms) => new Promise((resolve) => setTimeout(resolve, ms));
              const out = {};
              const failed = [];
              let next = 0;
              async function worker() {
                while (next < ids.length) {
                  const id = ids[next++];
                  let saved = false;
                  for (let attempt = 1; attempt <= 5 && !saved; attempt++) {
                    try {
                      const res = await fetch('https://moph.gov.lb/drugs/by-strength/' + id, {
                        credentials: 'include',
                        headers: { 'X-Requested-With': 'XMLHttpRequest', Accept: 'application/json' }
                      });
                      if (!res.ok) throw new Error('HTTP ' + res.status);
                      const data = await res.json();
                      if (!data.current_drug) throw new Error('missing detail');
                      out[id] = data.current_drug;
                      saved = true;
                    } catch (err) {
                      await sleep(700 * attempt);
                    }
                  }
                  if (!saved) failed.push(id);
                }
              }
              await Promise.all(Array.from({ length: 5 }, () => worker()));
              return { details: out, failed };
            })()
            """;

        var value = await cdp.EvaluateAsync(expression, cancellationToken);
        using var document = JsonDocument.Parse(value.GetRawText());
        var failed = document.RootElement.GetProperty("failed").GetArrayLength();
        if (failed > 0)
        {
            throw new InvalidOperationException("تعذّر تحميل بعض تفاصيل الأدوية. أعد المحاولة بعد بضع دقائق.");
        }

        var details = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var property in document.RootElement.GetProperty("details").EnumerateObject())
        {
            details[property.Name] = property.Value.Clone();
        }

        return details;
    }

    private static List<SheetRow> BuildSheet(List<ListRow> rows, Dictionary<string, JsonElement> details)
    {
        var sheet = new List<SheetRow>(rows.Count);
        for (var i = 0; i < rows.Count; i++)
        {
            var item = rows[i];
            var hasDetail = details.TryGetValue(item.Id, out var drug);
            var price = hasDetail
                ? Number(Text(drug, "price_double")) ?? Number(Text(drug, "public_price")) ?? Number(item.PriceText)
                : Number(item.PriceText);
            sheet.Add(new SheetRow(
                i + 1,
                int.TryParse(item.Id, out var id) ? id : 0,
                hasDetail ? First(Text(drug, "atc"), item.Atc) : item.Atc,
                hasDetail ? First(Text(drug, "brand_name"), item.Name) : item.Name,
                hasDetail ? First(Text(drug, "b_g"), item.Bg) : item.Bg,
                hasDetail ? First(Text(drug, "ingredients"), item.Ingredients) : item.Ingredients,
                hasDetail ? First(Text(drug, "strength"), item.Dosage) : item.Dosage,
                hasDetail ? First(Text(drug, "form"), item.Form) : item.Form,
                price,
                Clean(item.PriceText),
                hasDetail ? Text(drug, "code") : "",
                hasDetail ? Text(drug, "registration_nb") : "",
                hasDetail ? RegistrationDate(drug) : "",
                hasDetail ? Text(drug, "presentation") : "",
                hasDetail ? Text(drug, "route") : "",
                hasDetail ? Text(drug, "agent") : "",
                hasDetail ? Text(drug, "manufacturer") : "",
                hasDetail ? Text(drug, "country") : "",
                hasDetail ? Number(Text(drug, "pharmacist_margin")) : null,
                hasDetail ? Text(drug, "stratum") : "",
                hasDetail ? Text(drug, "responsible_party_name") : "",
                hasDetail ? Text(drug, "responsible_party_country") : "",
                hasDetail ? Text(drug, "exch_dates") : "",
                hasDetail ? Status(drug) : ""));
        }

        return sheet;
    }

    private static string Status(JsonElement drug)
    {
        if (!drug.TryGetProperty("status", out var status) || status.ValueKind == JsonValueKind.Null)
        {
            return "";
        }

        if (status.ValueKind == JsonValueKind.Object)
        {
            if (status.TryGetProperty("value", out var value))
            {
                return Clean(value.GetString());
            }
            if (status.TryGetProperty("label", out var label))
            {
                return Clean(label.GetString());
            }
        }

        return Clean(status.ToString());
    }

    private static object RegistrationDate(JsonElement drug)
    {
        var day = Text(drug, "registration_day");
        var month = Text(drug, "registration_month");
        var year = Text(drug, "registration_year");
        if (day.Length == 0 || month.Length == 0 || year.Length == 0)
        {
            return "";
        }

        if (int.TryParse(day, out var d) && int.TryParse(month, out var m) && int.TryParse(year, out var y))
        {
            try
            {
                return new DateTime(y, m, d);
            }
            catch (ArgumentOutOfRangeException)
            {
                return $"{day}/{month}/{year}";
            }
        }

        return $"{day}/{month}/{year}";
    }

    private static string Text(JsonElement drug, string name)
    {
        if (!drug.TryGetProperty(name, out var value) || value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return "";
        }

        return Clean(value.ValueKind == JsonValueKind.String ? value.GetString() : value.ToString());
    }

    private static string First(string preferred, string fallback)
    {
        return preferred.Length > 0 ? preferred : Clean(fallback);
    }

    private static string Clean(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "";
        }

        return string.Join(" ", value.Replace('\u00a0', ' ').Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    private static double? Number(string? value)
    {
        var raw = Clean(value).Replace(",", "").Replace("ل.ل", "").Trim();
        if (raw.Length == 0)
        {
            return null;
        }

        return double.TryParse(raw, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var number)
            ? number
            : null;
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

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    private sealed class PageBatch
    {
        public int LastPage { get; set; }
        public List<ListRow> Rows { get; set; } = [];
    }

    private sealed class ListRow
    {
        public string Id { get; set; } = "";
        public string Atc { get; set; } = "";
        public string Name { get; set; } = "";
        public string Bg { get; set; } = "";
        public string Ingredients { get; set; } = "";
        public string Dosage { get; set; } = "";
        public string Form { get; set; } = "";
        public string PriceText { get; set; } = "";
        public int Page { get; set; }
    }
}

internal sealed record SheetRow(
    int Number,
    int DrugId,
    string Atc,
    string Name,
    string Bg,
    string Ingredients,
    string Dosage,
    string Form,
    double? Price,
    string PriceText,
    string Code,
    string RegistrationNumber,
    object RegistrationDate,
    string Presentation,
    string Route,
    string Agent,
    string Manufacturer,
    string Country,
    double? PharmacistMargin,
    string Stratum,
    string ResponsibleParty,
    string ResponsiblePartyCountry,
    string IndexDate,
    string Status);
