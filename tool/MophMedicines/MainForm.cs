using System.Diagnostics;

namespace MophMedicines;

internal sealed class MainForm : Form
{
    private readonly Button updateButton = new();
    private readonly Label statusLabel = new();
    private readonly ProgressBar progressBar = new();
    private readonly Label pathLabel = new();
    private CancellationTokenSource? run;

    public MainForm()
    {
        Text = "MOPH medicines";
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        ClientSize = new Size(520, 340);
        Font = new Font("Segoe UI", 11F);
        BackColor = Color.White;

        var title = new Label
        {
            Text = "MOPH medicines",
            Font = new Font("Segoe UI", 18F, FontStyle.Bold),
            AutoSize = true,
            Location = new Point(28, 24),
        };
        var arabic = new Label
        {
            Text = "الدليل الوطني للأدوية المسجّلة في لبنان",
            AutoSize = true,
            Location = new Point(28, 62),
            ForeColor = Color.FromArgb(40, 70, 100),
        };
        var help = new Label
        {
            Text = "Click the button to download the current ministry list into one Excel file on your Desktop.\r\nA browser window will open. Leave it open until this window says the file is ready.\r\nاضغط الزر لحفظ القائمة الحالية في ملف إكسل على سطح المكتب.",
            Location = new Point(28, 98),
            Size = new Size(464, 78),
        };

        updateButton.Text = "Update Excel    تحديث ملف الإكسل";
        updateButton.Location = new Point(28, 186);
        updateButton.Size = new Size(464, 44);
        updateButton.BackColor = Color.FromArgb(31, 78, 121);
        updateButton.ForeColor = Color.White;
        updateButton.FlatStyle = FlatStyle.Flat;
        updateButton.FlatAppearance.BorderSize = 0;
        updateButton.Click += async (_, _) => await UpdateExcelAsync();

        progressBar.Location = new Point(28, 244);
        progressBar.Size = new Size(464, 16);
        progressBar.Style = ProgressBarStyle.Continuous;

        statusLabel.Location = new Point(28, 268);
        statusLabel.Size = new Size(464, 40);
        statusLabel.Text = "Ready.    جاهز.";

        pathLabel.Location = new Point(28, 308);
        pathLabel.Size = new Size(464, 22);
        pathLabel.ForeColor = Color.FromArgb(70, 70, 70);
        pathLabel.AutoEllipsis = true;

        Controls.Add(title);
        Controls.Add(arabic);
        Controls.Add(help);
        Controls.Add(updateButton);
        Controls.Add(progressBar);
        Controls.Add(statusLabel);
        Controls.Add(pathLabel);

        FormClosing += OnFormClosing;
    }

    private async Task UpdateExcelAsync()
    {
        if (run != null)
        {
            return;
        }

        run = new CancellationTokenSource();
        updateButton.Enabled = false;
        progressBar.Style = ProgressBarStyle.Marquee;
        pathLabel.Text = "";
        SetStatus("Starting...");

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
            var output = NextOutputPath();
            var export = new MedicineExport();
            var result = await export.RunAsync(output, progress, run.Token);
            progressBar.Style = ProgressBarStyle.Continuous;
            progressBar.Maximum = 1;
            progressBar.Value = 1;
            pathLabel.Text = result.Path;
            SetStatus($"Saved {result.RowCount:N0} medicines.    تم حفظ الملف.");
            try
            {
                Process.Start(new ProcessStartInfo(result.Path) { UseShellExecute = true });
            }
            catch
            {
                SetStatus($"Saved {result.RowCount:N0} medicines on the Desktop.    الملف على سطح المكتب.");
            }
        }
        catch (OperationCanceledException)
        {
            SetStatus("Stopped. The previous Excel file was not changed.");
        }
        catch (Exception ex)
        {
            progressBar.Style = ProgressBarStyle.Continuous;
            progressBar.Value = 0;
            SetStatus(ex.Message);
        }
        finally
        {
            run.Dispose();
            run = null;
            updateButton.Enabled = true;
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
            "The Excel file is still being updated. Close anyway?",
            "MOPH medicines",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question);
        if (answer != DialogResult.Yes)
        {
            e.Cancel = true;
            return;
        }

        run.Cancel();
    }

    private static string NextOutputPath()
    {
        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        var stamp = DateTime.Now.ToString("yyyy-MM-dd");
        var path = Path.Combine(desktop, $"MOPH medicines {stamp}.xlsx");
        if (!File.Exists(path))
        {
            return path;
        }

        return Path.Combine(desktop, $"MOPH medicines {DateTime.Now:yyyy-MM-dd HHmm}.xlsx");
    }
}
