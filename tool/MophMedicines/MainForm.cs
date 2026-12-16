using System.Diagnostics;

namespace MophMedicines;

internal sealed class MainForm : Form
{
    private readonly Button updateButton = new();
    private readonly CheckBox detailsCheck = new();
    private readonly Label statusLabel = new();
    private readonly ProgressBar progressBar = new();
    private readonly Label pathLabel = new();
    private CancellationTokenSource? run;

    public MainForm()
    {
        Text = "أدوية وزارة الصحة";
        RightToLeft = RightToLeft.Yes;
        RightToLeftLayout = true;
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        ClientSize = new Size(560, 528);
        Font = new Font("Segoe UI", 11F);
        BackColor = Color.White;

        var title = new Label
        {
            Text = "أدوية وزارة الصحة",
            Font = new Font("Segoe UI", 18F, FontStyle.Bold),
            AutoSize = true,
            Location = new Point(28, 22),
        };
        var subtitle = new Label
        {
            Text = "الدليل الوطني للأدوية المسجّلة في لبنان",
            AutoSize = true,
            Location = new Point(28, 62),
            ForeColor = Color.FromArgb(40, 70, 100),
        };
        var help = new Label
        {
            Text = "اضغط الزر لحفظ قائمة الوزارة الحالية في ملف إكسل واحد في مجلد المستندات.\r\nستُفتح نافذة متصفح. اتركها مفتوحة حتى تكتب هذه النافذة أن الملف جاهز.\r\nقد يستغرق التحديث عدة دقائق.\r\nإذا طلب المتصفح تأكيد أنك شخص، أكمل ذلك التحقق.",
            Location = new Point(28, 98),
            Size = new Size(504, 118),
        };

        detailsCheck.Text = "جلب التفاصيل الإضافية لكل دواء";
        detailsCheck.Checked = true;
        detailsCheck.AutoSize = true;
        detailsCheck.Location = new Point(28, 222);

        updateButton.Text = "تحديث ملف الإكسل";
        updateButton.Location = new Point(28, 258);
        updateButton.Size = new Size(504, 44);
        updateButton.BackColor = Color.FromArgb(31, 78, 121);
        updateButton.ForeColor = Color.White;
        updateButton.FlatStyle = FlatStyle.Flat;
        updateButton.FlatAppearance.BorderSize = 0;
        updateButton.Click += async (_, _) => await UpdateExcelAsync();

        progressBar.Location = new Point(28, 316);
        progressBar.Size = new Size(504, 18);
        progressBar.Style = ProgressBarStyle.Continuous;

        // Room for the longest status line after it wraps.
        statusLabel.Location = new Point(28, 344);
        statusLabel.Size = new Size(504, 84);
        statusLabel.AutoEllipsis = false;
        statusLabel.Text = "جاهز.";

        pathLabel.Location = new Point(28, 436);
        pathLabel.Size = new Size(504, 52);
        pathLabel.ForeColor = Color.FromArgb(70, 70, 70);
        pathLabel.AutoEllipsis = false;

        Controls.Add(title);
        Controls.Add(subtitle);
        Controls.Add(help);
        Controls.Add(detailsCheck);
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
        detailsCheck.Enabled = false;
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
            var output = NextOutputPath();
            var export = new MedicineExport();
            var result = await export.RunAsync(output, progress, run.Token, detailsCheck.Checked);
            progressBar.Style = ProgressBarStyle.Continuous;
            progressBar.Maximum = 1;
            progressBar.Value = 1;
            pathLabel.Text = result.Path;
            SetStatus($"تم حفظ {result.RowCount:N0} دواء.");
            try
            {
                Process.Start(new ProcessStartInfo(result.Path) { UseShellExecute = true });
            }
            catch
            {
                SetStatus($"تم حفظ {result.RowCount:N0} دواء في مجلد المستندات.");
            }
        }
        catch (OperationCanceledException)
        {
            SetStatus("توقف التحديث. لم يتغيّر ملف الإكسل السابق.");
        }
        catch (IOException)
        {
            progressBar.Style = ProgressBarStyle.Continuous;
            progressBar.Value = 0;
            SetStatus("تعذّر حفظ الملف. أغلق ملف الإكسل إن كان مفتوحاً ثم أعد المحاولة.");
        }
        catch (InvalidOperationException ex)
        {
            progressBar.Style = ProgressBarStyle.Continuous;
            progressBar.Value = 0;
            SetStatus(ex.Message);
        }
        catch (Exception)
        {
            progressBar.Style = ProgressBarStyle.Continuous;
            progressBar.Value = 0;
            SetStatus("تعذّر إكمال التحديث. تحقق من الإنترنت ثم أعد المحاولة.");
        }
        finally
        {
            run.Dispose();
            run = null;
            updateButton.Enabled = true;
            detailsCheck.Enabled = true;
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
            "ما زال تحديث ملف الإكسل جارياً. هل تريد الإغلاق؟",
            "أدوية وزارة الصحة",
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

    private static string NextOutputPath()
    {
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "MOPH medicines");
        Directory.CreateDirectory(folder);
        var stamp = DateTime.Now.ToString("yyyy-MM-dd-HH-mm");
        var path = Path.Combine(folder, $"MOPH medicines {stamp}.xlsx");
        if (!File.Exists(path))
        {
            return path;
        }

        // Same minute already has a file, so keep both.
        return Path.Combine(folder, $"MOPH medicines {DateTime.Now:yyyy-MM-dd-HH-mm-ss}.xlsx");
    }
}
