using System.Diagnostics;

namespace MophMedicines;

internal sealed class MainForm : Form
{
    private const int FormWidth = 680;
    private const int CardsMaxHeight = 260;

    private readonly TabControl tabs = new();
    private readonly FlowLayoutPanel medicineStack = CreateStack();
    private readonly FlowLayoutPanel tableStack = CreateStack();
    private readonly Button updateButton = new();
    private readonly CheckBox detailsCheck = new();
    private readonly Label statusLabel = new();
    private readonly ProgressBar progressBar = new();
    private readonly Label pathLabel = new();
    private readonly TextBox urlBox = new();
    private readonly CheckBox loginCheck = new();
    private readonly Button readTablesButton = new();
    private readonly TableLayoutPanel sessionActionsPanel = new();
    private readonly Button scanOpenButton = new();
    private readonly Button closeBrowserButton = new();
    private readonly Panel tableCardsHost = new();
    private readonly Button saveTableButton = new();
    private readonly Label tableStatusLabel = new();
    private readonly Label tablePathLabel = new();
    private readonly List<PageTable> tables = [];
    private BrowserSession? tableSession;
    private CancellationTokenSource? run;
    private int selectedTable = -1;
    private bool fitting;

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
        ClientSize = new Size(FormWidth, 360);
        Font = new Font("Segoe UI", 11F);
        BackColor = Color.White;

        tabs.Dock = DockStyle.Fill;
        tabs.Padding = new Point(16, 8);
        tabs.RightToLeft = RightToLeft.Yes;
        tabs.RightToLeftLayout = true;
        tabs.SelectedIndexChanged += (_, _) => FitWindow();
        tabs.TabPages.Add(BuildMedicinePage());
        tabs.TabPages.Add(BuildTablePage());
        Controls.Add(tabs);

        FormClosing += OnFormClosing;
        FormClosed += (_, _) => DisposeTableSessionSync();
        Shown += (_, _) => FitWindow();
    }

    private TabPage BuildMedicinePage()
    {
        var page = CreatePage("أدوية وزارة الصحة", medicineStack);
        medicineStack.Controls.Add(MakeLabel("أدوية وزارة الصحة", new Font("Segoe UI", 18F, FontStyle.Bold), Color.Black));
        medicineStack.Controls.Add(MakeLabel("الدليل الوطني للأدوية المسجّلة في لبنان", Font, Color.FromArgb(40, 70, 100)));
        medicineStack.Controls.Add(MakeHelp(
            "احفظ قائمة الوزارة الحالية في ملف إكسل داخل مجلد المستندات.\r\nستُفتح نافذة متصفح. اتركها مفتوحة حتى يظهر أن الملف جاهز.\r\nإذا طلب المتصفح تأكيد أنك شخص، أكمل ذلك التحقق."));

        detailsCheck.Text = "جلب التفاصيل الإضافية لكل دواء";
        detailsCheck.Checked = true;
        detailsCheck.AutoSize = true;
        detailsCheck.RightToLeft = RightToLeft.Yes;
        detailsCheck.Margin = new Padding(3, 10, 3, 8);
        medicineStack.Controls.Add(detailsCheck);

        StylePrimary(updateButton, "تحديث ملف الإكسل");
        updateButton.Click += async (_, _) => await UpdateExcelAsync();
        medicineStack.Controls.Add(updateButton);

        progressBar.Height = 18;
        progressBar.Style = ProgressBarStyle.Continuous;
        progressBar.RightToLeft = RightToLeft.Yes;
        progressBar.Visible = false;
        progressBar.Margin = new Padding(3, 12, 3, 6);
        medicineStack.Controls.Add(progressBar);

        PrepareMessage(statusLabel, 72);
        PrepareMessage(pathLabel, 48);
        pathLabel.ForeColor = Color.FromArgb(70, 70, 70);
        medicineStack.Controls.Add(statusLabel);
        medicineStack.Controls.Add(pathLabel);
        return page;
    }

    private TabPage BuildTablePage()
    {
        var page = CreatePage("جدول من صفحة", tableStack);
        tableStack.Controls.Add(MakeHelp(
            "الصق رابط صفحة واحدة. البرنامج يفتحها ويعرض الجداول الموجودة فيها.\r\nإن كانت الصفحة تحتاج تسجيل دخول، سجّل دخولك في المتصفح ثم اضغط «تم، اقرأ الجداول».\r\nالصفحات المقسّمة على أكثر من صفحة غير مدعومة بعد."));
        tableStack.Controls.Add(MakeLabel("رابط الصفحة", Font, Color.Black));

        urlBox.AutoSize = false;
        urlBox.Height = 32;
        urlBox.RightToLeft = RightToLeft.No;
        urlBox.Margin = new Padding(3, 4, 3, 6);
        tableStack.Controls.Add(urlBox);

        loginCheck.Text = "الموقع يحتاج تسجيل دخول أولاً";
        loginCheck.Checked = false;
        loginCheck.AutoSize = true;
        loginCheck.RightToLeft = RightToLeft.Yes;
        loginCheck.Margin = new Padding(3, 2, 3, 8);
        loginCheck.CheckedChanged += (_, _) => RefreshTableButtons();
        tableStack.Controls.Add(loginCheck);

        StylePrimary(readTablesButton, "قراءة الجداول");
        readTablesButton.Click += async (_, _) => await ReadTablesAsync();
        tableStack.Controls.Add(readTablesButton);

        sessionActionsPanel.ColumnCount = 2;
        sessionActionsPanel.RowCount = 1;
        sessionActionsPanel.Height = 44;
        sessionActionsPanel.RightToLeft = RightToLeft.Yes;
        sessionActionsPanel.Visible = false;
        sessionActionsPanel.Margin = new Padding(3, 6, 3, 2);
        sessionActionsPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 70F));
        sessionActionsPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30F));

        StylePrimary(scanOpenButton, "تم، اقرأ الجداول");
        scanOpenButton.Dock = DockStyle.Fill;
        scanOpenButton.Margin = new Padding(3, 0, 3, 0);
        scanOpenButton.Click += async (_, _) => await ScanOpenPageAsync();

        closeBrowserButton.Text = "إغلاق المتصفح";
        closeBrowserButton.Dock = DockStyle.Fill;
        closeBrowserButton.RightToLeft = RightToLeft.Yes;
        closeBrowserButton.BackColor = Color.FromArgb(244, 247, 250);
        closeBrowserButton.ForeColor = Color.FromArgb(45, 58, 72);
        closeBrowserButton.FlatStyle = FlatStyle.Flat;
        closeBrowserButton.FlatAppearance.BorderColor = Color.FromArgb(206, 214, 222);
        closeBrowserButton.Margin = new Padding(3, 0, 3, 0);
        closeBrowserButton.Click += async (_, _) => await CloseTableBrowserAsync("تم إغلاق المتصفح.");

        sessionActionsPanel.Controls.Add(scanOpenButton, 0, 0);
        sessionActionsPanel.Controls.Add(closeBrowserButton, 1, 0);
        tableStack.Controls.Add(sessionActionsPanel);

        PrepareMessage(tableStatusLabel, 40);
        tableStack.Controls.Add(tableStatusLabel);

        tableCardsHost.Visible = false;
        tableCardsHost.AutoScroll = true;
        tableCardsHost.RightToLeft = RightToLeft.Yes;
        tableCardsHost.BackColor = Color.White;
        tableCardsHost.Margin = new Padding(3, 10, 3, 6);
        tableStack.Controls.Add(tableCardsHost);

        saveTableButton.Text = "حفظ الجدول في إكسل";
        saveTableButton.Height = 40;
        saveTableButton.RightToLeft = RightToLeft.Yes;
        saveTableButton.Enabled = false;
        saveTableButton.Visible = false;
        saveTableButton.Click += (_, _) => SaveSelectedTable();
        tableStack.Controls.Add(saveTableButton);

        PrepareMessage(tablePathLabel, 40);
        tablePathLabel.ForeColor = Color.FromArgb(70, 70, 70);
        tableStack.Controls.Add(tablePathLabel);
        return page;
    }

    private static TabPage CreatePage(string title, FlowLayoutPanel stack)
    {
        var page = new TabPage(title)
        {
            BackColor = Color.White,
            Padding = new Padding(8),
            RightToLeft = RightToLeft.Yes,
        };
        page.Controls.Add(stack);
        return page;
    }

    private static FlowLayoutPanel CreateStack()
    {
        return new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = false,
            Padding = new Padding(8, 8, 8, 4),
            RightToLeft = RightToLeft.Yes,
            BackColor = Color.White,
        };
    }

    private static Panel MakeHelp(string text)
    {
        var panel = new Panel
        {
            BackColor = Color.FromArgb(244, 247, 250),
            Padding = new Padding(12, 10, 12, 10),
            RightToLeft = RightToLeft.Yes,
            Margin = new Padding(3, 4, 3, 12),
            Height = 72,
        };
        panel.Controls.Add(new Label
        {
            Name = "help",
            Text = text,
            AutoSize = false,
            RightToLeft = RightToLeft.Yes,
            ForeColor = Color.FromArgb(45, 58, 72),
        });
        return panel;
    }

    private static Label MakeLabel(string text, Font font, Color color)
    {
        return new Label
        {
            Text = text,
            Font = font,
            ForeColor = color,
            AutoSize = true,
            RightToLeft = RightToLeft.Yes,
            Margin = new Padding(3, 2, 3, 4),
        };
    }

    private static void PrepareMessage(Label label, int height)
    {
        label.Height = height;
        label.RightToLeft = RightToLeft.Yes;
        label.AutoEllipsis = false;
        label.Visible = false;
        label.Margin = new Padding(3, 4, 3, 4);
    }

    private static void StylePrimary(Button button, string text)
    {
        button.Text = text;
        button.Height = 44;
        button.RightToLeft = RightToLeft.Yes;
        button.BackColor = Color.FromArgb(31, 78, 121);
        button.ForeColor = Color.White;
        button.FlatStyle = FlatStyle.Flat;
        button.FlatAppearance.BorderSize = 0;
        button.Margin = new Padding(3, 4, 3, 4);
    }

    private async Task UpdateExcelAsync()
    {
        if (run != null)
        {
            return;
        }

        run = new CancellationTokenSource();
        SetBusy(true);
        progressBar.Visible = true;
        progressBar.Style = ProgressBarStyle.Marquee;
        ShowMessage(pathLabel, "");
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
            ShowMessage(pathLabel, result.Path);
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
            SetTableStatus(ex.Message);
            return;
        }

        urlBox.Text = pageUrl;
        ResetTableResults();

        run = new CancellationTokenSource();
        SetBusy(true);
        SetTableStatus("جارٍ فتح الصفحة...");
        var progress = new Progress<string>(SetTableStatus);
        var waitForLogin = loginCheck.Checked;
        var reusedSession = tableSession != null && tableSession.IsAlive;
        BrowserSession? session = null;

        try
        {
            if (tableSession != null && !tableSession.IsAlive)
            {
                await DisposeTableSessionAsync();
            }

            session = tableSession ?? await BrowserSession.OpenAsync(run.Token);
            tableSession = session;
            await PageTableExport.OpenPageAsync(session, pageUrl, progress, waitForTables: !waitForLogin, run.Token);

            if (waitForLogin)
            {
                await BringBrowserToFrontAsync(session, run.Token);
                SetTableStatus("سجّل دخولك في نافذة المتصفح، وعندما تظهر الصفحة التي تحتوي على الجدول اضغط «تم، اقرأ الجداول».");
                return;
            }

            var scan = await PageTableExport.ScanCurrentAsync(session, progress, run.Token);
            if (scan.HasPasswordInput)
            {
                await BringBrowserToFrontAsync(session, run.Token);
                SetTableStatus("يبدو أن الصفحة تطلب تسجيل الدخول. سجّل دخولك في نافذة المتصفح، وعندما تظهر الصفحة المطلوبة اضغط «تم، اقرأ الجداول».");
                return;
            }

            if (scan.Tables.Count == 0)
            {
                await BringBrowserToFrontAsync(session, run.Token);
                SetTableStatus("لم يُعثر على جدول في الصفحة الحالية. إن كنت بحاجة لتسجيل الدخول أو الانتقال إلى الصفحة المطلوبة في نافذة المتصفح، فافعل ذلك ثم اضغط «تم، اقرأ الجداول».");
                return;
            }

            ShowFoundTables(scan.Tables);
            if (!reusedSession)
            {
                await DisposeTableSessionAsync();
            }
        }
        catch (Exception ex)
        {
            if (tableSession != null && !tableSession.IsAlive)
            {
                await DisposeTableSessionAsync();
            }

            ShowExportError(ex, SetTableStatus, null);
        }
        finally
        {
            EndRun();
        }
    }

    private async Task ScanOpenPageAsync()
    {
        if (run != null)
        {
            return;
        }

        if (tableSession == null || !tableSession.IsAlive)
        {
            await DisposeTableSessionAsync();
            RefreshTableButtons();
            SetTableStatus("أُغلق المتصفح. اضغط «قراءة الجداول» لفتحه من جديد.");
            return;
        }

        ResetTableResults();
        run = new CancellationTokenSource();
        SetBusy(true);
        SetTableStatus("جارٍ البحث عن الجداول...");
        var progress = new Progress<string>(SetTableStatus);

        try
        {
            var scan = await PageTableExport.ScanCurrentAsync(tableSession, progress, run.Token);
            if (scan.Tables.Count == 0)
            {
                SetTableStatus("لم يُعثر على جدول في الصفحة المفتوحة بعد. انتقل إلى الصفحة التي تحتوي على الجدول ثم اضغط «تم، اقرأ الجداول».");
                return;
            }

            ShowFoundTables(scan.Tables);
        }
        catch (Exception ex)
        {
            if (tableSession != null && !tableSession.IsAlive)
            {
                await DisposeTableSessionAsync();
            }

            ShowExportError(ex, SetTableStatus, null);
        }
        finally
        {
            EndRun();
        }
    }

    private async Task CloseTableBrowserAsync(string message)
    {
        if (run != null)
        {
            return;
        }

        await DisposeTableSessionAsync();
        RefreshTableButtons();
        SetTableStatus(message);
    }

    private void ResetTableResults()
    {
        tables.Clear();
        ClearTableCards();
        saveTableButton.Enabled = false;
        saveTableButton.Visible = false;
        ShowMessage(tablePathLabel, "");
    }

    private void ShowFoundTables(IReadOnlyList<PageTable> found)
    {
        tables.AddRange(found);
        ShowTableCards();
        saveTableButton.Visible = true;
        saveTableButton.Enabled = true;
        SetTableStatus(tables.Count == 1
            ? "وُجد جدول واحد. يمكنك حفظه في إكسل."
            : $"وُجد {tables.Count} جداول. اختر واحداً ثم احفظه.");
    }

    private static async Task BringBrowserToFrontAsync(BrowserSession session, CancellationToken cancellationToken)
    {
        try
        {
            await session.Client.BringToFrontAsync(cancellationToken);
        }
        catch
        {
            // Bringing the browser window forward is best-effort.
        }
    }

    private async Task DisposeTableSessionAsync()
    {
        var session = tableSession;
        tableSession = null;
        if (session != null)
        {
            try
            {
                await session.DisposeAsync();
            }
            catch
            {
                // Best-effort cleanup of the temporary browser session.
            }
        }
    }

    private void DisposeTableSessionSync()
    {
        var session = tableSession;
        tableSession = null;
        if (session != null)
        {
            try
            {
                Task.Run(() => session.DisposeAsync().AsTask()).Wait(2000);
            }
            catch
            {
                // Best-effort cleanup when the form closes.
            }
        }
    }

    private void RefreshTableButtons()
    {
        var hasOpenSession = tableSession != null && tableSession.IsAlive;
        sessionActionsPanel.Visible = hasOpenSession;
        readTablesButton.Text = !hasOpenSession && loginCheck.Checked
            ? "فتح الصفحة لتسجيل الدخول"
            : "قراءة الجداول";
        FitWindow();
    }

    private void SaveSelectedTable()
    {
        if (selectedTable < 0 || selectedTable >= tables.Count)
        {
            SetTableStatus("اختر جدولاً أولاً.");
            return;
        }

        try
        {
            var output = NextOutputPath("جداول الصفحات", "جدول");
            PageTableExport.Save(output, tables[selectedTable]);
            ShowMessage(tablePathLabel, output);
            SetTableStatus("تم حفظ الجدول.");
            OpenFile(output, () => SetTableStatus("تم حفظ الجدول في مجلد المستندات."));
        }
        catch (IOException)
        {
            SetTableStatus("تعذّر حفظ الملف. أغلق ملف الإكسل إن كان مفتوحاً ثم أعد المحاولة.");
        }
        catch (Exception ex)
        {
            SetTableStatus(ex is InvalidOperationException ? ex.Message : "تعذّر حفظ الجدول.");
        }
    }

    private void SetBusy(bool busy)
    {
        updateButton.Enabled = !busy;
        detailsCheck.Enabled = !busy;
        readTablesButton.Enabled = !busy;
        loginCheck.Enabled = !busy;
        scanOpenButton.Enabled = !busy;
        closeBrowserButton.Enabled = !busy;
        urlBox.Enabled = !busy;
        saveTableButton.Enabled = !busy && tables.Count > 0;
    }

    private void EndRun()
    {
        run?.Dispose();
        run = null;
        SetBusy(false);
        RefreshTableButtons();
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
        ShowMessage(statusLabel, text);
    }

    private void SetTableStatus(string text)
    {
        ShowMessage(tableStatusLabel, text);
    }

    private void ShowMessage(Label label, string text)
    {
        label.Text = text;
        label.Visible = text.Length > 0;
        FitWindow();
    }

    private void FitWindow()
    {
        if (fitting || !IsHandleCreated || tabs.SelectedTab == null)
        {
            return;
        }

        fitting = true;
        try
        {
            var stack = tabs.SelectedTab == tabs.TabPages[0] ? medicineStack : tableStack;
            Stretch(stack);
            LayoutHelp(stack);
            LayoutWrappedLabel(tableStatusLabel);
            LayoutTableCards();
            stack.PerformLayout();

            var lowest = 0;
            foreach (Control control in stack.Controls)
            {
                if (control.Visible)
                {
                    lowest = Math.Max(lowest, control.Bottom);
                }
            }

            var contentBottom = stack.PointToScreen(new Point(0, lowest + stack.Padding.Bottom)).Y;
            var clientBottom = PointToScreen(new Point(0, ClientSize.Height)).Y;
            var height = ClientSize.Height - (clientBottom - contentBottom) + 12;
            height = Math.Max(height, 220);
            if (ClientSize.Height != height)
            {
                ClientSize = new Size(FormWidth, height);
            }

            var screen = Screen.FromControl(this).WorkingArea;
            if (Bottom > screen.Bottom)
            {
                Top = Math.Max(screen.Top, screen.Bottom - Height);
            }
        }
        finally
        {
            fitting = false;
        }
    }

    private void ClearTableCards()
    {
        selectedTable = -1;
        tableCardsHost.Controls.Clear();
        tableCardsHost.Visible = false;
        tableCardsHost.AutoScrollMinSize = Size.Empty;
    }

    private void ShowTableCards()
    {
        tableCardsHost.Controls.Clear();
        for (var i = 0; i < tables.Count; i++)
        {
            tableCardsHost.Controls.Add(CreateTableCard(i, tables[i]));
        }

        selectedTable = tables.Count > 0 ? 0 : -1;
        tableCardsHost.Visible = tables.Count > 0;
        LayoutTableCards();
        PaintTableSelection();
    }

    private Panel CreateTableCard(int index, PageTable table)
    {
        var card = new Panel
        {
            Tag = index,
            Cursor = Cursors.Hand,
            RightToLeft = RightToLeft.Yes,
            BackColor = Color.White,
            Padding = new Padding(10, 8, 10, 8),
        };
        var title = new Label
        {
            Name = "title",
            AutoSize = false,
            RightToLeft = RightToLeft.Yes,
            Font = new Font(Font, FontStyle.Bold),
            Text = CardTitle(index, table),
            Cursor = Cursors.Hand,
        };
        var columns = new Label
        {
            Name = "columns",
            AutoSize = false,
            RightToLeft = RightToLeft.Yes,
            ForeColor = Color.FromArgb(50, 60, 72),
            Text = CardColumns(table),
            Cursor = Cursors.Hand,
        };
        card.Controls.Add(title);
        card.Controls.Add(columns);
        card.Click += (_, _) => SelectTable(index);
        title.Click += (_, _) => SelectTable(index);
        columns.Click += (_, _) => SelectTable(index);
        card.Paint += (_, e) =>
        {
            var chosen = (int)card.Tag! == selectedTable;
            using var pen = new Pen(chosen ? Color.FromArgb(31, 78, 121) : Color.FromArgb(206, 214, 222), chosen ? 2 : 1);
            e.Graphics.DrawRectangle(pen, 0, 0, card.Width - 1, card.Height - 1);
        };
        return card;
    }

    private static string CardTitle(int index, PageTable table)
    {
        var name = table.Caption.Length > 0 ? table.Caption : "جدول " + (index + 1);
        return $"{name}  ·  {table.Rows.Count} صفوف";
    }

    private static string CardColumns(PageTable table)
    {
        if (table.Headers.Count == 0)
        {
            return "بدون أسماء أعمدة";
        }

        return string.Join("  ·  ", table.Headers);
    }

    private void SelectTable(int index)
    {
        selectedTable = index;
        PaintTableSelection();
    }

    private void PaintTableSelection()
    {
        foreach (Control control in tableCardsHost.Controls)
        {
            if (control is not Panel card || card.Tag is not int index)
            {
                continue;
            }

            card.BackColor = index == selectedTable ? Color.FromArgb(232, 240, 248) : Color.White;
            card.Invalidate();
        }
    }

    private void LayoutTableCards()
    {
        if (!tableCardsHost.Visible || tableCardsHost.Controls.Count == 0)
        {
            return;
        }

        PlaceTableCards();
        if (tableCardsHost.VerticalScroll.Visible)
        {
            PlaceTableCards();
        }
    }

    private void PlaceTableCards()
    {
        var width = Math.Max(200, tableCardsHost.ClientSize.Width - 8);
        var y = 2;
        foreach (Control control in tableCardsHost.Controls)
        {
            if (control is not Panel card)
            {
                continue;
            }

            card.Width = width;
            var inner = Math.Max(80, card.Width - card.Padding.Horizontal);
            var title = (Label)card.Controls["title"]!;
            var columns = (Label)card.Controls["columns"]!;
            title.Width = inner;
            columns.Width = inner;
            title.Height = MeasureWrap(title, inner);
            columns.Height = MeasureWrap(columns, inner);
            title.Location = new Point(card.Padding.Left, card.Padding.Top);
            columns.Location = new Point(card.Padding.Left, title.Bottom + 4);
            card.Height = columns.Bottom + card.Padding.Bottom;
            card.Location = new Point(2, y);
            y += card.Height + 6;
        }

        var contentHeight = y + 2;
        tableCardsHost.AutoScrollMinSize = new Size(0, contentHeight);
        tableCardsHost.Height = Math.Min(contentHeight, CardsMaxHeight);
    }

    private static void LayoutWrappedLabel(Label label)
    {
        if (!label.Visible || label.Width <= 0)
        {
            return;
        }

        label.Height = MeasureWrap(label, label.Width) + 4;
    }

    private static int MeasureWrap(Label label, int width)
    {
        var size = TextRenderer.MeasureText(
            label.Text,
            label.Font,
            new Size(width, 0),
            TextFormatFlags.RightToLeft | TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl);
        return Math.Max(label.Font.Height, size.Height);
    }

    private static void Stretch(FlowLayoutPanel stack)
    {
        var width = Math.Max(240, stack.ClientSize.Width - stack.Padding.Horizontal - 8);
        foreach (Control control in stack.Controls)
        {
            if (control is Label { AutoSize: true } label)
            {
                label.MaximumSize = new Size(width, 0);
            }
            else if (control is TextBox textBox)
            {
                // TextBox.AutoSize is true by default, which otherwise leaves the field at its tiny default width.
                textBox.AutoSize = false;
                textBox.Width = width;
            }
            else if (!control.AutoSize)
            {
                control.Width = width;
            }
        }
    }

    private static void LayoutHelp(FlowLayoutPanel stack)
    {
        foreach (Control control in stack.Controls)
        {
            if (control is not Panel panel || panel.Controls["help"] is not Label help)
            {
                continue;
            }

            var inner = Math.Max(80, panel.Width - panel.Padding.Horizontal);
            help.Width = inner;
            help.Height = MeasureWrap(help, inner);
            help.Location = new Point(panel.Padding.Left, panel.Padding.Top);
            panel.Height = help.Height + panel.Padding.Vertical;
        }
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
