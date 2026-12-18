using System.Text.Json;

namespace MophMedicines;

internal sealed class PageTableExport
{
    public async Task<IReadOnlyList<PageTable>> ReadAsync(string pageUrl, IProgress<string> progress, CancellationToken cancellationToken)
    {
        progress.Report("جارٍ فتح الصفحة...");
        await using var session = await BrowserSession.OpenAsync(cancellationToken);
        await session.Client.NavigateAsync(pageUrl, cancellationToken);
        await WaitForPageAsync(session.Client, progress, cancellationToken);

        progress.Report("جارٍ البحث عن الجداول...");
        var raw = await session.Client.EvaluateAsync(ExtractScript, cancellationToken);
        var tables = JsonSerializer.Deserialize<List<PageTable>>(raw.GetRawText(), JsonOptions) ?? [];
        if (tables.Count == 0)
        {
            throw new InvalidOperationException("لم يُعثر على جدول في هذه الصفحة.");
        }

        return tables;
    }

    public static void Save(string outputPath, PageTable table)
    {
        if (table.Headers.Count == 0 || table.Rows.Count == 0)
        {
            throw new InvalidOperationException("الجدول المختار فارغ.");
        }

        var tempPath = outputPath + ".partial";
        XlsxWorkbook.WriteTable(tempPath, "Table", table.Headers, table.Rows);
        if (File.Exists(outputPath))
        {
            File.Delete(outputPath);
        }

        File.Move(tempPath, outputPath);
    }

    private static async Task WaitForPageAsync(CdpClient cdp, IProgress<string> progress, CancellationToken cancellationToken)
    {
        var sawReady = false;
        for (var second = 0; second < 45; second++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var state = await cdp.EvaluateAsync(
                "JSON.stringify({ready: document.readyState, title: document.title, tables: document.querySelectorAll('table').length})",
                cancellationToken);
            using var document = JsonDocument.Parse(state.GetString() ?? "{}");
            var ready = document.RootElement.GetProperty("ready").GetString();
            var title = document.RootElement.GetProperty("title").GetString() ?? "";
            var tables = document.RootElement.GetProperty("tables").GetInt32();
            if (title.Contains("Just a moment", StringComparison.OrdinalIgnoreCase))
            {
                progress.Report("بانتظار فتح الصفحة. إذا طلب المتصفح تأكيد أنك شخص، أكمل ذلك التحقق.");
            }
            else if (ready == "complete")
            {
                sawReady = true;
                if (tables > 0 || second >= 8)
                {
                    // Give a script-built table a moment to appear after the page is ready.
                    await Task.Delay(tables > 0 ? 400 : 0, cancellationToken);
                    return;
                }
            }

            await Task.Delay(1000, cancellationToken);
        }

        if (!sawReady)
        {
            throw new InvalidOperationException("تعذّر فتح الصفحة. تحقق من الرابط ومن الاتصال بالإنترنت.");
        }
    }

    private const string ExtractScript = """
        (() => {
          const clean = (value) => (value || '').replace(/\s+/g, ' ').trim();
          const tables = [];
          for (const table of document.querySelectorAll('table')) {
            const rows = [...table.rows];
            if (rows.length === 0) continue;
            const grid = [];
            const taken = [];
            for (let r = 0; r < rows.length; r++) {
              grid[r] = grid[r] || [];
              taken[r] = taken[r] || [];
              let c = 0;
              for (const cell of rows[r].cells) {
                while (taken[r][c]) c++;
                const colspan = Math.max(1, cell.colSpan || 1);
                const rowspan = Math.max(1, cell.rowSpan || 1);
                const text = clean(cell.innerText || cell.textContent);
                for (let dr = 0; dr < rowspan; dr++) {
                  grid[r + dr] = grid[r + dr] || [];
                  taken[r + dr] = taken[r + dr] || [];
                  for (let dc = 0; dc < colspan; dc++) {
                    if (dr === 0 && dc === 0) grid[r + dr][c + dc] = text;
                    else if (grid[r + dr][c + dc] == null) grid[r + dr][c + dc] = '';
                    taken[r + dr][c + dc] = true;
                  }
                }
                c += colspan;
              }
            }
            const width = Math.max(0, ...grid.map((row) => row.length));
            if (width === 0) continue;
            const matrix = grid.map((row) => Array.from({ length: width }, (_, i) => row[i] || ''));
            const headerRow = rows[0];
            const headerCells = headerRow ? [...headerRow.cells] : [];
            const useHeader = !!table.tHead || headerCells.some((cell) => cell.tagName === 'TH');
            const headers = useHeader
              ? matrix[0].map((text, i) => text || ('عمود ' + (i + 1)))
              : Array.from({ length: width }, (_, i) => 'عمود ' + (i + 1));
            const body = useHeader ? matrix.slice(1) : matrix;
            const data = body.filter((row) => row.some((cell) => cell.length > 0));
            if (data.length === 0) continue;
            const caption = clean(table.caption ? table.caption.innerText : '');
            tables.push({ caption, headers, rows: data });
            if (tables.length >= 40) break;
          }
          return tables;
        })()
        """;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };
}

internal sealed class PageTable
{
    public string Caption { get; set; } = "";
    public List<string> Headers { get; set; } = [];
    public List<List<string>> Rows { get; set; } = [];

    public string Label(int index)
    {
        var name = Caption.Length > 0 ? Caption : "جدول " + index;
        return $"{name} — {Headers.Count} أعمدة، {Rows.Count} صفوف";
    }
}
