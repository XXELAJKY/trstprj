using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Reflection;
using EzDiag.Core.Checks;
using EzDiag.Core.Environments;
using EzDiag.Core.Platform;
using EzDiag.Core.Reporting;
using EzDiag.Platform.Windows;

namespace EzDiag.App;

/// <summary>Hlavné okno: zoznam kontrol podľa skupín, detail vybranej kontroly, opravy a export správy.</summary>
internal sealed class MainForm : Form
{
    private readonly PlatformServices _platform = WindowsPlatform.Create();
    private readonly CheckRunner _runner = new();
    private readonly Dictionary<string, ICheck> _checks = [];
    private readonly Dictionary<string, CheckResult> _results = [];
    private readonly List<string> _order = [];
    private CancellationTokenSource? _cts;

    private readonly ComboBox _environment = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 110, FlatStyle = FlatStyle.Flat, Margin = new Padding(0, 3, 16, 0) };
    private readonly Button _run = Theme.Primary("▶  Spustiť kontrolu");
    private readonly Button _fix = Theme.Secondary("Opraviť vybrané");
    private readonly Button _fixAll = Theme.Secondary("Opraviť všetko");
    private readonly Button _save = Theme.Secondary("Uložiť správu…");
    private readonly Button _copy = Theme.Secondary("Kopírovať správu");
    private readonly Button _elevate = Theme.Secondary("Spustiť ako správca");
    private readonly Label _summary = new() { AutoSize = false, Dock = DockStyle.Top, Height = 40, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(14, 0, 0, 0) };
    private readonly ListView _list = new()
    {
        Dock = DockStyle.Fill,
        View = View.Details,
        FullRowSelect = true,
        HideSelection = false,
        MultiSelect = false,
        ShowItemToolTips = true,
        BorderStyle = BorderStyle.None,
        Font = Theme.Ui(9.5f),
        ForeColor = Theme.Text,
    };
    private readonly TextBox _detail = new()
    {
        Dock = DockStyle.Fill,
        Multiline = true,
        ReadOnly = true,
        ScrollBars = ScrollBars.Vertical,
        Font = new Font("Consolas", 9.5f),
        BackColor = Color.White,
        ForeColor = Theme.Text,
        BorderStyle = BorderStyle.None,
    };
    private readonly ToolStripStatusLabel _statusText = new() { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly ToolStripProgressBar _progress = new() { Visible = false };

    public MainForm(EnvironmentProfile environment)
    {
        Text = "eZdravie – diagnostika pracovnej stanice";
        Icon = Theme.AppIcon;
        Width = 1180;
        Height = 780;
        MinimumSize = new Size(860, 540);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Theme.Background;
        Font = Theme.Ui(9.5f);

        _environment.Items.AddRange([.. EnvironmentProfile.All]);
        _environment.SelectedItem = environment;

        // Hlavička: logo eZdravie a pod ním označenie TEST (podľa schváleného prototypu).
        var header = new Panel { Dock = DockStyle.Top, Height = 96, BackColor = Color.White, Padding = new Padding(20, 12, 20, 10) };
        var logo = new PictureBox { Image = Theme.Logo, SizeMode = PictureBoxSizeMode.Zoom, Location = new Point(20, 12), Size = new Size(240, 50) };
        var testBadge = new Label
        {
            Text = "TEST",
            Font = Theme.Ui(9.5f, FontStyle.Bold),
            ForeColor = Color.White,
            BackColor = Theme.Red,
            AutoSize = false,
            Size = new Size(58, 22),
            TextAlign = ContentAlignment.MiddleCenter,
            Location = new Point(22, 66),
        };
        header.Controls.Add(logo);
        header.Controls.Add(testBadge);
        var accent = new Panel { Dock = DockStyle.Top, Height = 3, BackColor = Theme.Red };

        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(16, 10, 16, 10), WrapContents = true, BackColor = Theme.Background };
        toolbar.Controls.Add(new Label { Text = "Prostredie", AutoSize = true, ForeColor = Theme.Muted, Margin = new Padding(0, 7, 6, 0) });
        toolbar.Controls.AddRange([_environment, _run, _fix, _fixAll, _save, _copy]);
        if (!_platform.Host.IsElevated)
            toolbar.Controls.Add(_elevate);

        _list.Columns.Add("Stav", 120);
        _list.Columns.Add("Kontrola", 340);
        _list.Columns.Add("Výsledok", 640);
        _list.SmallImageList = BuildStatusIcons();

        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterDistance = 430, BackColor = Theme.Border, SplitterWidth = 6 };
        split.Panel1.BackColor = Color.White;
        split.Panel2.BackColor = Color.White;
        split.Panel2.Padding = new Padding(12, 10, 12, 10);
        split.Panel1.Controls.Add(_list);
        split.Panel2.Controls.Add(_detail);
        var content = new Panel { Dock = DockStyle.Fill, Padding = new Padding(16, 0, 16, 12) };
        content.Controls.Add(split);
        content.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 8 });
        content.Controls.Add(_summary);

        // Stavový riadok: vľavo priebeh, vpravo autor a verzia.
        var status = new StatusStrip { BackColor = Color.White, SizingGrip = true, Padding = new Padding(12, 2, 4, 2) };
        var author = new ToolStripStatusLabel("VIAIMAGIA.COM") { IsLink = true, LinkColor = Theme.Blue, ActiveLinkColor = Theme.Red, LinkBehavior = LinkBehavior.HoverUnderline, Font = Theme.Ui(9f, FontStyle.Bold) };
        author.Click += (_, _) => { try { Process.Start(new ProcessStartInfo("https://viaimagia.com") { UseShellExecute = true }); } catch (System.ComponentModel.Win32Exception) { } };
        var version = new ToolStripStatusLabel("verzia " + AppVersion) { ForeColor = Theme.Muted, BorderSides = ToolStripStatusLabelBorderSides.Left, BorderStyle = Border3DStyle.Etched, Padding = new Padding(6, 0, 0, 0) };
        _statusText.ForeColor = Theme.Muted;
        status.Items.AddRange([_statusText, _progress, author, version]);

        Controls.Add(content);
        Controls.Add(toolbar);
        Controls.Add(accent);
        Controls.Add(header);
        Controls.Add(status);

        _run.Click += async (_, _) => await RunAllAsync();
        _fix.Click += async (_, _) => await FixSelectedAsync();
        _fixAll.Click += async (_, _) => await FixAllAsync();
        _save.Click += (_, _) => SaveReport();
        _copy.Click += (_, _) => { Clipboard.SetText(ReportWriter.ToText(CurrentReport())); _statusText.Text = "Správa skopírovaná do schránky."; };
        _elevate.Click += (_, _) => RestartElevated();
        _list.SelectedIndexChanged += (_, _) => ShowSelected();
        _list.DoubleClick += async (_, _) => await FixSelectedAsync();
        _environment.SelectedIndexChanged += async (_, _) => { if (IsHandleCreated && _cts is null) await RunAllAsync(); };
        Shown += async (_, _) => await RunAllAsync();
        FormClosing += (_, _) => _cts?.Cancel();

        SetSummary(null, "Pripravené.");
    }

    private EnvironmentProfile SelectedEnvironment => (EnvironmentProfile)_environment.SelectedItem!;

    internal static string AppVersion =>
        typeof(MainForm).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "0.0.0";

    // ---------- spúšťanie kontrol ----------

    private async Task RunAllAsync()
    {
        if (_cts is not null)
            return;
        _cts = new CancellationTokenSource();
        SetBusy(true);
        _list.BeginUpdate();
        _list.Items.Clear();
        _list.Groups.Clear();
        _checks.Clear();
        _results.Clear();
        _order.Clear();

        var checks = CheckCatalog.Build(SelectedEnvironment, _platform, Environment.Is64BitOperatingSystem);
        foreach (var check in checks)
        {
            _checks[check.Id] = check;
            _order.Add(check.Id);
            var item = new ListViewItem(["čaká…", check.Name, ""]) { Name = check.Id, Group = GroupFor(check.Category), ImageKey = "pending" };
            _list.Items.Add(item);
        }
        _list.EndUpdate();

        _progress.Maximum = checks.Count;
        _progress.Value = 0;
        var progress = new Progress<CheckResult>(r =>
        {
            Apply(r);
            _progress.Value = Math.Min(_progress.Maximum, _progress.Value + 1);
            _statusText.Text = $"Kontrolujem… {_progress.Value}/{_progress.Maximum}";
        });

        try
        {
            // Sieťové kontroly sú pomalé, spustíme ich paralelne s ostatnými; poradie v zozname ostáva.
            await Task.WhenAll(checks.Select(c => Task.Run(async () =>
            {
                var r = await _runner.RunOneAsync(c, _cts.Token);
                ((IProgress<CheckResult>)progress).Report(r);
            })));
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            _cts.Dispose();
            _cts = null;
            SetBusy(false);
            UpdateSummary();
        }
    }

    private async Task RerunAsync(string id)
    {
        if (!_checks.TryGetValue(id, out var check))
            return;
        var r = await Task.Run(() => _runner.RunOneAsync(check, CancellationToken.None));
        Apply(r);
    }

    private void Apply(CheckResult r)
    {
        _results[r.Id] = r;
        var item = _list.Items[r.Id];
        if (item is null)
            return;
        item.SubItems[0].Text = StatusText.Of(r.Status) + (r.Fix is not null ? " ⚒" : "");
        item.SubItems[2].Text = r.Summary;
        item.ImageKey = r.Status.ToString();
        item.ToolTipText = r.Hint ?? r.Summary;
        if (item.Selected)
            ShowSelected();
        UpdateButtons();
    }

    // ---------- opravy ----------

    private async Task FixSelectedAsync()
    {
        if (_list.SelectedItems.Count == 0 || !_results.TryGetValue(_list.SelectedItems[0].Name, out var r) || r.Fix is null)
            return;
        await ApplyFixesAsync([r]);
    }

    private async Task FixAllAsync()
    {
        var fixable = _order.Select(id => _results.GetValueOrDefault(id)).Where(r => r?.Fix is not null).Cast<CheckResult>().ToList();
        if (fixable.Count == 0)
            return;
        var text = "Vykonajú sa tieto opravy:" + Environment.NewLine + Environment.NewLine
            + string.Join(Environment.NewLine, fixable.Select(f => "• " + f.Fix!.Label + (f.Fix.RequiresAdmin ? " (správca)" : "")));
        if (MessageBox.Show(this, text, "Opraviť všetko", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK)
            return;
        await ApplyFixesAsync(fixable);
    }

    private async Task ApplyFixesAsync(IReadOnlyList<CheckResult> items)
    {
        if (!_platform.Host.IsElevated && items.Any(i => i.Fix!.RequiresAdmin))
        {
            var answer = MessageBox.Show(this,
                "Niektoré opravy menia nastavenia počítača (služby, register HKLM) a vyžadujú práva správcu." + Environment.NewLine + Environment.NewLine +
                "Áno = reštartovať aplikáciu ako správca" + Environment.NewLine +
                "Nie = vykonať len opravy, ktoré práva správcu nepotrebujú",
                "Potrebné práva správcu", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning);
            if (answer == DialogResult.Cancel)
                return;
            if (answer == DialogResult.Yes)
            {
                RestartElevated();
                return;
            }
            items = items.Where(i => !i.Fix!.RequiresAdmin).ToList();
        }

        SetBusy(true);
        var messages = new List<string>();
        foreach (var item in items)
        {
            try
            {
                var outcome = await item.Fix!.ApplyAsync(CancellationToken.None);
                messages.Add((outcome.Success ? "✔ " : "✘ ") + outcome.Message);
            }
            catch (Exception ex)
            {
                messages.Add("✘ " + item.Fix!.Label + ": " + ex.Message);
            }
            await RerunAsync(item.Id);
        }
        SetBusy(false);
        UpdateSummary();
        if (messages.Count > 0)
            MessageBox.Show(this, string.Join(Environment.NewLine, messages), "Výsledok opráv", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private void RestartElevated()
    {
        try
        {
            Process.Start(new ProcessStartInfo(Environment.ProcessPath!, $"--env {SelectedEnvironment.Name}") { UseShellExecute = true, Verb = "runas" });
            Close();
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // používateľ zrušil okno UAC
        }
    }

    // ---------- správa ----------

    internal static DiagnosticReport CreateReport(EnvironmentProfile env, PlatformServices platform, IReadOnlyList<CheckResult> results) =>
        new(DateTimeOffset.Now, env.Name, platform.Host.MachineName, platform.Host.UserName, platform.Host.OsDescription,
            platform.Host.IsElevated, AppVersion, results);

    private DiagnosticReport CurrentReport() =>
        CreateReport(SelectedEnvironment, _platform, _order.Where(_results.ContainsKey).Select(id => _results[id]).ToList());

    private void SaveReport()
    {
        using var dialog = new SaveFileDialog
        {
            Filter = "Textová správa (*.txt)|*.txt|JSON (*.json)|*.json",
            FileName = $"eZdravie-diagnostika-{Environment.MachineName}-{DateTime.Now:yyyyMMdd-HHmm}.txt",
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;
        var report = CurrentReport();
        File.WriteAllText(dialog.FileName, dialog.FilterIndex == 2 ? ReportWriter.ToJson(report) : ReportWriter.ToText(report));
        _statusText.Text = "Správa uložená: " + dialog.FileName;
    }

    // ---------- UI pomocníci ----------

    private void ShowSelected()
    {
        if (_list.SelectedItems.Count == 0 || !_results.TryGetValue(_list.SelectedItems[0].Name, out var r))
        {
            _detail.Text = "";
            UpdateButtons();
            return;
        }
        var nl = Environment.NewLine;
        var text = $"{r.Name}{nl}{StatusText.Of(r.Status)}: {r.Summary}{nl}";
        if (!string.IsNullOrWhiteSpace(r.Hint))
            text += $"{nl}Odporúčanie:{nl}{r.Hint}{nl}";
        if (r.Fix is not null)
            text += $"{nl}Oprava: {r.Fix.Label}{(r.Fix.RequiresAdmin ? " (vyžaduje správcu)" : "")} – dvojklik alebo „Opraviť vybrané“.{nl}";
        if (!string.IsNullOrWhiteSpace(r.Detail))
            text += $"{nl}Podrobnosti:{nl}{r.Detail.ReplaceLineEndings(nl)}{nl}";
        text += $"{nl}Trvanie: {r.Duration.TotalMilliseconds:0} ms";
        _detail.Text = text;
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        var busy = _cts is not null;
        var selectedFixable = _list.SelectedItems.Count > 0 && _results.TryGetValue(_list.SelectedItems[0].Name, out var r) && r.Fix is not null;
        _fix.Enabled = !busy && selectedFixable;
        _fixAll.Enabled = !busy && _results.Values.Any(x => x.Fix is not null);
        _save.Enabled = _copy.Enabled = !busy && _results.Count > 0;
        _run.Enabled = !busy;
        _environment.Enabled = !busy;
    }

    private void SetBusy(bool busy)
    {
        _progress.Visible = busy;
        UseWaitCursor = busy;
        UpdateButtons();
        if (busy)
            _run.Enabled = _environment.Enabled = _fix.Enabled = _fixAll.Enabled = false;
    }

    private void UpdateSummary()
    {
        var report = CurrentReport();
        var errors = report.Count(CheckStatus.Error);
        var warnings = report.Count(CheckStatus.Warning);
        var text = report.Overall switch
        {
            CheckStatus.Error => $"Našli sa chyby: {errors}, upozornenia: {warnings}. Pracovná stanica nie je pripravená na eZdravie.",
            CheckStatus.Warning => $"Bez chýb, upozornenia: {warnings}.",
            _ => "Všetko v poriadku.",
        };
        SetSummary(report.Overall, text);
        _statusText.Text = $"Hotovo, {SelectedEnvironment.Name}, {DateTime.Now:HH:mm:ss}.";
    }

    private void SetSummary(CheckStatus? status, string text)
    {
        _summary.Text = text;
        _summary.Font = Theme.Ui(11f, FontStyle.Bold);
        (_summary.BackColor, _summary.ForeColor) = status switch
        {
            CheckStatus.Error => (Color.FromArgb(252, 232, 236), Theme.Red),
            CheckStatus.Warning => (Color.FromArgb(255, 244, 214), Color.FromArgb(120, 80, 0)),
            CheckStatus.Ok => (Color.FromArgb(226, 245, 232), Color.FromArgb(20, 100, 50)),
            _ => (Theme.BlueLight, Theme.Blue),
        };
    }

    private ListViewGroup GroupFor(string category)
    {
        foreach (ListViewGroup g in _list.Groups)
            if (g.Name == category)
                return g;
        var group = new ListViewGroup(category, category) { CollapsedState = ListViewGroupCollapsedState.Expanded };
        _list.Groups.Add(group);
        return group;
    }

    private static ImageList BuildStatusIcons()
    {
        var images = new ImageList { ImageSize = new Size(16, 16), ColorDepth = ColorDepth.Depth32Bit };
        images.Images.Add("pending", Dot(Color.Silver));
        images.Images.Add(nameof(CheckStatus.Ok), Dot(Color.FromArgb(46, 160, 67)));
        images.Images.Add(nameof(CheckStatus.Info), Dot(Theme.Blue));
        images.Images.Add(nameof(CheckStatus.Warning), Dot(Color.FromArgb(230, 160, 0)));
        images.Images.Add(nameof(CheckStatus.Error), Dot(Theme.Red));
        images.Images.Add(nameof(CheckStatus.Skipped), Dot(Color.Gray));
        return images;

        static Bitmap Dot(Color color)
        {
            var bmp = new Bitmap(16, 16);
            using var g = Graphics.FromImage(bmp);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var brush = new SolidBrush(color);
            g.FillEllipse(brush, 2, 2, 12, 12);
            return bmp;
        }
    }
}
