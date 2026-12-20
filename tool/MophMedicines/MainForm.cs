using System.Diagnostics;

namespace MophMedicines;

internal sealed class MainForm : Form
{
    private readonly Button updateButton = new();
    private readonly CheckBox detailsCheck = new();
    private readonly Label statusLabel = new();
    private readonly ProgressBar progressBar = new();
    private readonly Label pathLabel = new();
    private readonly TextBox urlBox = new();
    private readonly Label cleanUrlLabel = new();
    private readonly Button readTablesButton = new();
    private readonly ListBox tableList = new();
    private readonly Button saveTableButton = new();
    private readonly Label tableStatusLabel = new();
    private readonly Label tablePathLabel = new();
    private readonly List<PageTable> tables = [];
    private CancellationTokenSource? run;

    public MainForm()
    {
        Text = "تصدير إلى إكسل";
        RightToLeft = RightToLeft.Yes;
        RightToLeftLayout = true;
        ShowIcon = true;
        try
        {
            var exePath = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(exePath))
            {
                Icon = Icon.ExtractAssociatedIcon(exePath);
            }
        }
        catch (ArgumentException)
        {
            // The window still opens if the icon cannot be read.
        }
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        ClientSize = new Size(620, 680);
        Font = new Font("Segoe UI", 11F);
        BackColor = Color.White;

        var tabs = new TabControl
        {
            Dock = DockStyle.Fill,
            Padding = new Point(16, 8),
            RightToLeft = RightToLeft.Yes,
            RightToLeftLayout = true,
        };
        tabs.TabPages.Add(BuildMedicinePage());
        tabs.TabPages.Add(BuildTablePage());
        Controls.Add(tabs);

        FormClosing += OnFormClosing;
    }

    private TabPage BuildMedicinePage()
    {
        var page = new TabPage("أدوية وزارة الصحة") { BackColor = Color.White, Padding = new Padding(12), RightToLeft = RightToLeft.Yes };
        var title = new Label
        {
            Text = "أدوية وزارة الصحة",
            Font = new Font("Segoe UI", 18F, FontStyle.Bold),
            AutoSize = true,
            Location = new Point(20, 16),
        };
        var subtitle = new Label
        {
            Text = "الدليل الوطني للأدوية المسجّلة في لبنان",
            AutoSize = true,
            Location = new Point(20, 56),
            ForeColor = Color.FromArgb(40, 70, 100),
        };
        var help = new Label
        {
            Text = "اضغط الزر لحفظ قائمة الوزارة الحالية في ملف إكسل واحد في مجلد المستندات.\r\nستُفتح نافذة متصفح. اتركها مفتوحة حتى تكتب هذه النافذة أن الملف جاهز.\r\nقد يستغرق التحديث عدة دقائق.\r\nإذا طلب المتصفح تأكيد أنك شخص، أكمل ذلك التحقق.",
            Location = new Point(20, 92),
            Size = new Size(540, 110),
        };

        detailsCheck.Text = "جلب التفاصيل الإضافية لكل دواء";
        detailsCheck.Checked = true;
        detailsCheck.AutoSize = true;
        detailsCheck.Location = new Point(20, 210);

        StylePrimary(updateButton, "تحديث ملف الإكسل", new Point(20, 246));
        updateButton.Click += async (_, _) => await UpdateExcelAsync();

        progressBar.Location = new Point(20, 304);
        progressBar.Size = new Size(540, 18);
        progressBar.Style = ProgressBarStyle.Continuous;

        statusLabel.Location = new Point(20, 332);
        statusLabel.Size = new Size(540, 84);
        statusLabel.AutoEllipsis = false;
        statusLabel.Text = "";

        pathLabel.Location = new Point(20, 424);
        pathLabel.Size = new Size(540, 52);
        pathLabel.ForeColor = Color.FromArgb(70, 70, 70);
        pathLabel.AutoEllipsis = false;

        page.Controls.Add(title);
        page.Controls.Add(subtitle);
        page.Controls.Add(help);
        page.Controls.Add(detailsCheck);
        page.Controls.Add(updateButton);
        page.Controls.Add(progressBar);
        page.Controls.Add(statusLabel);
        page.Controls.Add(pathLabel);
        return page;
    }

    private TabPage BuildTablePage()
    {
        var page = new TabPage("جدول من صفحة") { BackColor = Color.White, Padding = new Padding(12), RightToLeft = RightToLeft.Yes };
        var help = new Label
        {
            Text = "الصق رابط صفحة واحدة. البرنامج ينظّف الرابط، يفتح الصفحة، ويعرض الجداول الموجودة فيها.\r\nاختر جدولاً ثم احفظه في ملف إكسل. الصفحات المقسّمة على أكثر من صفحة غير مدعومة بعد.",
            Location = new Point(20, 16),
            Size = new Size(540, 72),
        };
        var urlLabel = new Label
        {
            Text = "رابط الصفحة",
            AutoSize = true,
            Location = new Point(20, 96),
        };
        urlBox.Location = new Point(20, 124);
        urlBox.Size = new Size(540, 32);
        urlBox.RightToLeft = RightToLeft.No;

        cleanUrlLabel.Location = new Point(20, 162);
        cleanUrlLabel.Size = new Size(540, 40);
        cleanUrlLabel.ForeColor = Color.FromArgb(40, 70, 100);
        cleanUrlLabel.AutoEllipsis = true;

        StylePrimary(readTablesButton, "قراءة الجداول", new Point(20, 208));
        readTablesButton.Click += async (_, _) => await ReadTablesAsync();

        tableList.Location = new Point(20, 266);
        tableList.Size = new Size(540, 140);
        tableList.IntegralHeight = false;

        saveTableButton.Text = "حفظ الجدول في إكسل";
        saveTableButton.Location = new Point(20, 418);
        saveTableButton.Size = new Size(540, 40);
        saveTableButton.Enabled = false;
        saveTableButton.Click += (_, _) => SaveSelectedTable();

        tableStatusLabel.Location = new Point(20, 468);
        tableStatusLabel.Size = new Size(540, 56);
        tableStatusLabel.Text = "";

        tablePathLabel.Location = new Point(20, 528);
        tablePathLabel.Size = new Size(540, 40);
        tablePathLabel.ForeColor = Color.FromArgb(70, 70, 70);
        tablePathLabel.AutoEllipsis = true;

        page.Controls.Add(help);
        page.Controls.Add(urlLabel);
        page.Controls.Add(urlBox);
        page.Controls.Add(cleanUrlLabel);
        page.Controls.Add(readTablesButton);
        page.Controls.Add(tableList);
        page.Controls.Add(saveTableButton);
        page.Controls.Add(tableStatusLabel);
        page.Controls.Add(tablePathLabel);
        return page;
    }

    private static void StylePrimary(Button button, string text, Point location)
    {
        button.Text = text;
        button.Location = location;
        button.Size = new Size(540, 44);
        button.BackColor = Color.FromArgb(31, 78, 121);
        button.ForeColor = Color.White;
        button.FlatStyle = FlatStyle.Flat;
        button.FlatAppearance.BorderSize = 0;
    }

    private async Task UpdateExcelAsync()
    {
        if (run != null)
        {
            return;
        }

        run = new CancellationTokenSource();
        SetBusy(true);
        progressBar.Style = ProgressBarStyle.Marquee;
        pathLabel.Text = "";
        SetStatus("جارٍ البدء...");

        var progress = new Progress<ExportProgress>(update =>
        {
            SetStatus(update.Message);
            if (update.Total > 0)
            {
                progressBar.Style = ProgressBarStyle.Continuous;
                progressBar.Maximum = update.Total;
                progressBar.Value = Math.Min(update.Current, update.Total);
            }
        });

        try
        {
            var output = NextOutputPath("MOPH medicines", "MOPH medicines");
            var export = new MedicineExport();
            var result = await export.RunAsync(output, progress, run.Token, detailsCheck.Checked);
            progressBar.Style = ProgressBarStyle.Continuous;
            progressBar.Maximum = 1;
            progressBar.Value = 1;
            pathLabel.Text = result.Path;
            SetStatus($"تم حفظ {result.RowCount:N0} دواء.");
            OpenFile(result.Path, () => SetStatus($"تم حفظ {result.RowCount:N0} دواء في مجلد المستندات."));
        }
        catch (Exception ex)
        {
            ShowExportError(ex, SetStatus, progressBar);
        }
        finally
        {
            EndRun();
        }
    }

    private async Task ReadTablesAsync()
    {
        if (run != null)
        {
            return;
        }

        string pageUrl;
        try
        {
            pageUrl = PageUrl.Sanitize(urlBox.Text);
        }
        catch (InvalidOperationException ex)
        {
            tableStatusLabel.Text = ex.Message;
            return;
        }

        urlBox.Text = pageUrl;
        cleanUrlLabel.Text = "الرابط بعد التنظيف: " + pageUrl;
        tables.Clear();
        tableList.Items.Clear();
        saveTableButton.Enabled = false;
        tablePathLabel.Text = "";

        run = new CancellationTokenSource();
        SetBusy(true);
        tableStatusLabel.Text = "جارٍ البدء...";
        var progress = new Progress<string>(text => tableStatusLabel.Text = text);

        try
        {
            var export = new PageTableExport();
            var found = await export.ReadAsync(pageUrl, progress, run.Token);
            tables.AddRange(found);
            for (var i = 0; i < tables.Count; i++)
            {
                tableList.Items.Add(tables[i].Label(i + 1));
            }

            tableList.SelectedIndex = 0;
            saveTableButton.Enabled = true;
            tableStatusLabel.Text = tables.Count == 1
                ? "وُجد جدول واحد. يمكنك حفظه في إكسل."
                : $"وُجد {tables.Count} جداول. اختر واحداً ثم احفظه.";
        }
        catch (Exception ex)
        {
            ShowExportError(ex, text => tableStatusLabel.Text = text, null);
        }
        finally
        {
            EndRun();
        }
    }

    private void SaveSelectedTable()
    {
        if (tableList.SelectedIndex < 0 || tableList.SelectedIndex >= tables.Count)
        {
            tableStatusLabel.Text = "اختر جدولاً أولاً.";
            return;
        }

        try
        {
            var output = NextOutputPath("جداول الصفحات", "جدول");
            PageTableExport.Save(output, tables[tableList.SelectedIndex]);
            tablePathLabel.Text = output;
            tableStatusLabel.Text = "تم حفظ الجدول.";
            OpenFile(output, () => tableStatusLabel.Text = "تم حفظ الجدول في مجلد المستندات.");
        }
        catch (IOException)
        {
            tableStatusLabel.Text = "تعذّر حفظ الملف. أغلق ملف الإكسل إن كان مفتوحاً ثم أعد المحاولة.";
        }
        catch (Exception ex)
        {
            tableStatusLabel.Text = ex is InvalidOperationException ? ex.Message : "تعذّر حفظ الجدول.";
        }
    }

    private void SetBusy(bool busy)
    {
        updateButton.Enabled = !busy;
        detailsCheck.Enabled = !busy;
        readTablesButton.Enabled = !busy;
        urlBox.Enabled = !busy;
        saveTableButton.Enabled = !busy && tables.Count > 0;
    }

    private void EndRun()
    {
        run?.Dispose();
        run = null;
        SetBusy(false);
    }

    private static void ShowExportError(Exception ex, Action<string> setStatus, ProgressBar? bar)
    {
        if (bar != null)
        {
            bar.Style = ProgressBarStyle.Continuous;
            bar.Value = 0;
        }

        if (ex is OperationCanceledException)
        {
            setStatus("توقف التحديث.");
        }
        else if (ex is IOException)
        {
            setStatus("تعذّر حفظ الملف. أغلق ملف الإكسل إن كان مفتوحاً ثم أعد المحاولة.");
        }
        else if (ex is InvalidOperationException)
        {
            setStatus(ex.Message);
        }
        else
        {
            setStatus("تعذّر إكمال العملية. تحقق من الإنترنت ثم أعد المحاولة.");
        }
    }

    private static void OpenFile(string path, Action fallback)
    {
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch
        {
            fallback();
        }
    }

    private void SetStatus(string text)
    {
        statusLabel.Text = text;
    }

    private void OnFormClosing(object? sender, FormClosingEventArgs e)
    {
        if (run == null)
        {
            return;
        }

        var answer = MessageBox.Show(
            this,
            "ما زالت العملية جارية. هل تريد الإغلاق؟",
            "تصدير إلى إكسل",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question,
            MessageBoxDefaultButton.Button2,
            MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
        if (answer != DialogResult.Yes)
        {
            e.Cancel = true;
            return;
        }

        run.Cancel();
    }

    private static string NextOutputPath(string folderName, string filePrefix)
    {
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), folderName);
        Directory.CreateDirectory(folder);
        var stamp = DateTime.Now.ToString("yyyy-MM-dd-HH-mm");
        var path = Path.Combine(folder, $"{filePrefix} {stamp}.xlsx");
        if (!File.Exists(path))
        {
            return path;
        }

        return Path.Combine(folder, $"{filePrefix} {DateTime.Now:yyyy-MM-dd-HH-mm-ss}.xlsx");
    }
}
