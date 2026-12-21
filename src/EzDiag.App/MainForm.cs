using System.Diagnostics;
using System.Reflection;
using EzDiag.Core.Checks;
using EzDiag.Core.Environments;
using EzDiag.Core.Platform;
using EzDiag.Core.Reporting;
using EzDiag.Platform.Windows;

namespace EzDiag.App;

/// <summary>
/// Hlavné okno podľa schváleného prototypu: vľavo karta s logom a označením TEST a navigácia,
/// vpravo kontrola inštalácie (zoznam kontrol s ikonami + detail) a dole stavový riadok s autorom a verziou.
/// </summary>
internal sealed class MainForm : Form
{
    private readonly PlatformServices _platform = WindowsPlatform.Create();
    private readonly CheckRunner _runner = new();
    private readonly Dictionary<string, ICheck> _checks = [];
    private readonly Dictionary<string, CheckResult> _results = [];
    private readonly List<string> _order = [];
    private CancellationTokenSource? _cts;
    private bool _ranOnce;
    private int _lastIndex = -1;

    // navigácia
    private readonly NavItem _navInstall = new("Kontrola inštalácie") { IconKind = "pc", Dock = DockStyle.Top };
    private readonly NavItem _navCard = new("Kontrola karty ePZP") { IconKind = "card", Dock = DockStyle.Top };
    private readonly ComboBox _environment = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 110, FlatStyle = FlatStyle.System };

    // stránky
    private readonly Panel _installPage = new() { Dock = DockStyle.Fill, BackColor = Color.White };
    private readonly CardPage _cardPage;

    // kontrola inštalácie
    private readonly FlatButton _export = new("Exportovať report", primary: false) { Enabled = false };
    private readonly FlatButton _run = new("Spustiť test", primary: true);
    private readonly Panel _progressArea = new() { Dock = DockStyle.Top, Height = 44, Visible = false };
    private readonly Label _progressText = new() { AutoSize = true, Location = new Point(0, 14) };
    private readonly ThinProgress _progressBar = new() { Location = new Point(0, 36), Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top };
    private readonly FlowLayoutPanel _chips = new() { Dock = DockStyle.Top, Height = 44, Padding = new Padding(0, 16, 0, 0), Visible = false, WrapContents = false };
    private readonly Pill _chipOk = new() { Margin = new Padding(0, 0, 8, 0) };
    private readonly Pill _chipWarn = new() { Margin = new Padding(0, 0, 8, 0) };
    private readonly Pill _chipErr = new() { Margin = new Padding(0, 0, 8, 0) };
    private readonly ListBox _list = new()
    {
        Dock = DockStyle.Fill,
        BorderStyle = BorderStyle.None,
        DrawMode = DrawMode.OwnerDrawVariable,
        IntegralHeight = false,
        BackColor = Color.White,
    };

    // detail
    private readonly FlowLayoutPanel _detail = new() { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, BackColor = Theme.Panel, Padding = new Padding(18) };
    private readonly Label _detailCaption = new() { Text = "DETAIL", AutoSize = true, ForeColor = Theme.Muted };
    private readonly Label _detailName = new() { AutoSize = true, ForeColor = Theme.Text, Margin = new Padding(0, 4, 0, 0) };
    private readonly Pill _detailBadge = new() { Margin = new Padding(0, 10, 0, 0) };
    private readonly Label _foundCaption = Caption("Zistené");
    private readonly Label _found = Body();
    private readonly Label _detailsCaption = Caption("Podrobnosti");
    private readonly Label _details = Body();
    private readonly RoundedPanel _hintBox = new() { Fill = Color.White, Padding = new Padding(12), Margin = new Padding(0, 14, 0, 0) };
    private readonly Label _hintTitle = new() { Text = "Ako opraviť", AutoSize = true, Dock = DockStyle.Top };
    private readonly Label _hint = new() { AutoSize = true, Dock = DockStyle.Top, ForeColor = Color.FromArgb(0x33, 0x33, 0x33), Padding = new Padding(0, 4, 0, 0) };
    private readonly FlatButton _fixButton = new("Opraviť automaticky", primary: true) { Dock = DockStyle.Top, MinimumSize = new Size(0, 32) };
    private readonly Label _idle = new() { AutoSize = true, ForeColor = Theme.Muted, Margin = new Padding(0, 14, 0, 0) };

    // aktualizácie
    private readonly AppUpdater _updater;
    private readonly Panel _updateBanner = new() { Dock = DockStyle.Top, Height = 52, BackColor = Theme.BlueSoft, Visible = false, Padding = new Padding(20, 8, 20, 8) };
    private readonly Label _updateText = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Theme.BlueSoftText };
    private readonly FlatButton _updateInstall = new("Nainštalovať", primary: true) { Dock = DockStyle.Right, MinimumSize = new Size(0, 34) };

    // stavový riadok
    private readonly Label _statusReader = StatusLabel();
    private readonly Label _statusServices = StatusLabel();

    public MainForm(EnvironmentProfile environment)
    {
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96f, 96f);
        Text = $"Diagnostika eZdravia TEST {AppVersion}";
        Icon = Theme.AppIcon;
        ClientSize = new Size(1240, 820);
        MinimumSize = new Size(940, 600);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Theme.Window;
        Font = Theme.Ui(10f);
        ForeColor = Theme.Text;

        _updater = new AppUpdater(); // až po vytvorení ovládacích prvkov, aby zachytil UI SynchronizationContext
        _cardPage = new CardPage(_platform, new WindowsCardPinVerifier(), () => SelectedEnvironment) { Visible = false };
        _environment.Items.AddRange([.. EnvironmentProfile.All]);
        _environment.SelectedItem = environment;
        _fixButton.Font = Theme.Ui(10f);

        var body = new Panel { Dock = DockStyle.Fill };
        var main = new Panel { Dock = DockStyle.Fill, BackColor = Color.White };
        main.Controls.Add(_installPage);
        main.Controls.Add(_cardPage);
        main.Controls.Add(_updateBanner);
        main.Controls.Add(new Panel { Dock = DockStyle.Left, Width = 1, BackColor = Color.FromArgb(0xE5, 0xE5, 0xE5) });
        body.Controls.Add(main);
        body.Controls.Add(BuildNav());

        Controls.Add(body);
        Controls.Add(BuildStatusBar());

        BuildInstallPage();
        BuildUpdateBanner();
        SelectPage(install: true);

        _run.Click += async (_, _) => await RunAllAsync();
        _export.Click += (_, _) => ShowReport();
        _fixButton.Click += async (_, _) => await FixSelectedAsync();
        _list.MeasureItem += (_, e) => e.ItemHeight = Scale(_list.Items[e.Index] is string ? 30 : 62);
        _list.DrawItem += DrawRow;
        _list.SelectedIndexChanged += (_, _) => OnSelectionChanged();
        _list.DoubleClick += async (_, _) => await FixSelectedAsync();
        _environment.SelectedIndexChanged += (_, _) => { if (IsHandleCreated && _cts is null) ResetResults(); };
        _navInstall.Click += (_, _) => SelectPage(install: true);
        _navCard.Click += (_, _) => SelectPage(install: false);
        FormClosing += (_, _) => _cts?.Cancel();
        FormClosed += (_, _) => _updater.Dispose();
        _detail.Resize += (_, _) => FitDetailWidths();

        PopulateRows();
        UpdateStatusBar();
    }

    private EnvironmentProfile SelectedEnvironment => (EnvironmentProfile)_environment.SelectedItem!;

    internal static string AppVersion =>
        typeof(MainForm).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "0.0.0";

    private int Scale(int px) => (int)Math.Round(px * DeviceDpi / 96f);

    // ---------- stavba okna ----------

    private Control BuildNav()
    {
        var nav = new Panel { Dock = DockStyle.Left, Width = 250, Padding = new Padding(10, 18, 10, 14), BackColor = Theme.Window };

        // karta s logom a označením TEST
        var logoCard = new RoundedPanel { Dock = DockStyle.Top, Height = 104, Radius = 8, BorderColor = Theme.Card, Padding = new Padding(13, 14, 13, 12) };
        var test = new Pill { Rounded = false, LetterSpacing = 1, Font = Theme.Ui(9f, FontStyle.Bold), Dock = DockStyle.Left };
        test.Set("TEST", (Theme.Red, Color.White));
        var testRow = new Panel { Dock = DockStyle.Bottom, Height = 22, BackColor = Color.White };
        testRow.Controls.Add(test);
        var logo = new PictureBox { Image = Theme.Logo, SizeMode = PictureBoxSizeMode.Zoom, Dock = DockStyle.Left, Width = 180, BackColor = Color.White };
        var logoHost = new Panel { Dock = DockStyle.Top, Height = 40, BackColor = Color.White };
        logoHost.Controls.Add(logo);
        logoCard.Controls.Add(logoHost);
        logoCard.Controls.Add(testRow);

        // spodná informácia o prostredí a počítači
        var info = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.TopDown, AutoSize = true, Padding = new Padding(10, 10, 10, 0), WrapContents = false };
        var envRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        envRow.Controls.Add(new Label { Text = "Prostredie:", AutoSize = true, ForeColor = Theme.Muted, Font = Theme.Ui(9f), Margin = new Padding(0, 6, 6, 0) });
        _environment.Font = Theme.Ui(9f, FontStyle.Bold);
        envRow.Controls.Add(_environment);
        info.Controls.Add(envRow);
        info.Controls.Add(new Label { Text = "Počítač: " + _platform.Host.MachineName, AutoSize = true, ForeColor = Theme.Muted, Font = Theme.Ui(9f), Margin = new Padding(0, 6, 0, 0) });
        if (!_platform.Host.IsElevated)
        {
            var elevate = new LinkLabel { Text = "Spustiť ako správca", AutoSize = true, Font = Theme.Ui(9f), LinkColor = Theme.Blue, ActiveLinkColor = Theme.BlueDark, LinkBehavior = LinkBehavior.HoverUnderline, Margin = new Padding(0, 6, 0, 0) };
            elevate.LinkClicked += (_, _) => RestartElevated();
            info.Controls.Add(elevate);
        }

        nav.Controls.Add(_navCard);
        nav.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 2 });
        nav.Controls.Add(_navInstall);
        nav.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 12 });
        nav.Controls.Add(new WarningNote("Upozornenie:", "Toto nie je oficiálny program NCZI") { Dock = DockStyle.Top });
        nav.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 8 });
        nav.Controls.Add(logoCard);
        nav.Controls.Add(info);
        return nav;
    }

    private Control BuildStatusBar()
    {
        var bar = new Panel { Dock = DockStyle.Bottom, Height = 29, BackColor = Theme.StatusBar };
        var left = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Padding = new Padding(14, 6, 0, 0) };
        left.Controls.Add(_statusReader);
        left.Controls.Add(_statusServices);
        var right = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, WrapContents = false, Padding = new Padding(0, 6, 14, 0) };
        var author = new LinkLabel
        {
            Text = "VIAIMAGIA.COM",
            AutoSize = true,
            Font = Theme.Ui(9f, FontStyle.Bold),
            LinkColor = Theme.Blue,
            ActiveLinkColor = Theme.BlueDark,
            LinkBehavior = LinkBehavior.HoverUnderline,
            Margin = new Padding(0, 0, 18, 0),
        };
        author.LinkClicked += (_, _) =>
        {
            using var about = new AboutDialog(_updater);
            about.ShowDialog(this);
        };
        right.Controls.Add(author);
        var version = StatusLabel("Verzia " + AppVersion);
        version.Margin = Padding.Empty;
        right.Controls.Add(version);
        bar.Controls.Add(left);
        bar.Controls.Add(right);
        bar.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 1, BackColor = Theme.Border });
        return bar;
    }

    private void BuildInstallPage()
    {
        _installPage.Padding = new Padding(28, 24, 28, 20);

        // nadpis, popis a tlačidlá
        var header = new Panel { Dock = DockStyle.Top, Height = 84 };
        var title = new Label { Text = "Kontrola inštalácie", AutoSize = true, Font = Theme.Semibold(19.5f), ForeColor = Theme.BlueDark, Location = new Point(0, 0) };
        var desc = new Label
        {
            Text = "Overí, či má tento počítač všetko, čo eZdravie potrebuje: certifikáty, čítačku, kartu, nastavenia systému a spojenie so službami NCZI.",
            AutoSize = true,
            MaximumSize = new Size(560, 0),
            Font = Theme.Ui(10.5f),
            ForeColor = Theme.TextBody,
            Location = new Point(1, 44),
        };
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, WrapContents = false, Padding = new Padding(0, 4, 0, 0) };
        _export.Margin = new Padding(0, 0, 8, 0);
        _run.Margin = Padding.Empty;
        buttons.Controls.Add(_export);
        buttons.Controls.Add(_run);
        header.Controls.Add(title);
        header.Controls.Add(desc);
        header.Controls.Add(buttons);

        _progressText.ForeColor = Theme.TextBody;
        _progressText.Font = Theme.Ui(9.75f);
        _progressArea.Controls.Add(_progressText);
        _progressArea.Controls.Add(_progressBar);
        _progressArea.Resize += (_, _) => _progressBar.Width = _progressArea.ClientSize.Width;

        _chipOk.Font = Theme.Ui(9.75f);
        _chipWarn.Font = Theme.Ui(9.75f);
        _chipErr.Font = Theme.Ui(9.75f);
        _chips.Controls.AddRange([_chipOk, _chipWarn, _chipErr]);

        // zoznam kontrol a detail vedľa seba
        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Padding = new Padding(0, 18, 0, 0) };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 56f));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 44f));
        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        var listCard = new RoundedPanel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 8, 0), Padding = new Padding(1, 3, 1, 3) };
        listCard.Controls.Add(_list);
        var detailCard = new RoundedPanel { Dock = DockStyle.Fill, Fill = Theme.Panel, Margin = new Padding(8, 0, 0, 0), Padding = new Padding(1, 3, 1, 3) };
        detailCard.Controls.Add(_detail);
        grid.Controls.Add(listCard, 0, 0);
        grid.Controls.Add(detailCard, 1, 0);

        _detailCaption.Font = Theme.Ui(9f);
        _detailName.Font = Theme.Semibold(13.5f);
        _hintTitle.Font = Theme.Semibold(10f);
        _hint.Font = Theme.Ui(10f);
        _hintBox.AutoSize = true;
        _hintBox.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        _hintBox.Controls.Add(_fixButton);
        _hintBox.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 10, BackColor = Color.White });
        _hintBox.Controls.Add(_hint);
        _hintBox.Controls.Add(_hintTitle);
        _hint.BackColor = Color.White;
        _hintTitle.BackColor = Color.White;
        _detail.Controls.AddRange([_detailCaption, _detailName, _detailBadge, _foundCaption, _found, _detailsCaption, _details, _hintBox, _idle]);

        _installPage.Controls.Add(grid);
        _installPage.Controls.Add(_chips);
        _installPage.Controls.Add(_progressArea);
        _installPage.Controls.Add(header);
    }

    private void BuildUpdateBanner()
    {
        _updateText.Font = Theme.Ui(10f);
        _updateInstall.Font = Theme.Ui(10f);
        _updateBanner.Controls.Add(_updateText);
        _updateBanner.Controls.Add(_updateInstall);
        _updateBanner.Controls.Add(new Panel { Dock = DockStyle.Bottom, Height = 1, BackColor = Theme.Border });
        _updateInstall.Click += (_, _) => InstallUpdate();
        _updater.StateChanged += () =>
        {
            if (_updater.State != UpdateState.Ready)
                return;
            _updateText.Text = $"Nová verzia {_updater.ReadyVersion} je stiahnutá a pripravená. Inštalácia trvá pár sekúnd, program sa potom znova spustí.";
            _updateBanner.Visible = true;
        };
    }

    private void InstallUpdate()
    {
        if (_cts is not null)
        {
            MessageBox.Show(this, "Počkajte, kým sa dokončí test, alebo ho zastavte.", "Aktualizácia", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (_updater.InstallNow(SelectedEnvironment.Name))
            Close();
    }

    private void SelectPage(bool install)
    {
        _navInstall.Active = install;
        _navCard.Active = !install;
        _installPage.Visible = install;
        _cardPage.Visible = !install;
    }

    private static Label Caption(string text) => new() { Text = text, AutoSize = true, ForeColor = Theme.Muted, Font = Theme.Ui(9.75f), Margin = new Padding(0, 16, 0, 0) };
    private static Label Body() => new() { AutoSize = true, ForeColor = Theme.Text, Font = Theme.Ui(9.75f), Margin = new Padding(0, 2, 0, 0) };
    private static Label StatusLabel(string text = "") => new() { Text = text, AutoSize = true, ForeColor = Theme.TextBody, Font = Theme.Ui(9f), Margin = new Padding(0, 0, 18, 0) };

    private void FitDetailWidths()
    {
        var w = Math.Max(120, _detail.ClientSize.Width - _detail.Padding.Horizontal - SystemInformation.VerticalScrollBarWidth);
        foreach (var l in new[] { _detailName, _found, _details, _idle })
            l.MaximumSize = new Size(w, 0);
        _hintBox.MinimumSize = new Size(w, 0);
        _hintBox.MaximumSize = new Size(w, 0);
        _hint.MaximumSize = new Size(w - _hintBox.Padding.Horizontal - 2, 0);
    }

    // ---------- zoznam kontrol ----------

    private void PopulateRows()
    {
        var checks = CheckCatalog.Build(SelectedEnvironment, _platform, Environment.Is64BitOperatingSystem);
        _checks.Clear();
        _results.Clear();
        _order.Clear();
        _list.BeginUpdate();
        _list.Items.Clear();
        string? category = null;
        foreach (var check in checks)
        {
            if (check.Category != category)
            {
                category = check.Category;
                _list.Items.Add(category);
            }
            _checks[check.Id] = check;
            _order.Add(check.Id);
            _list.Items.Add(check);
        }
        _list.EndUpdate();
        SelectFirstCheck();
    }

    private void SelectFirstCheck()
    {
        for (var i = 0; i < _list.Items.Count; i++)
            if (_list.Items[i] is ICheck)
            {
                _list.SelectedIndex = i;
                return;
            }
    }

    private (string Icon, string Label, (Color Back, Color Fore) Colors, string Summary) Describe(ICheck check)
    {
        if (_results.TryGetValue(check.Id, out var r))
            return r.Status switch
            {
                CheckStatus.Ok => ("ok", "OK", Theme.OkBadge, r.Summary),
                CheckStatus.Warning => ("warn", "Upozornenie", Theme.WarnBadge, r.Summary),
                CheckStatus.Error => ("err", "Chyba", Theme.ErrBadge, r.Summary),
                CheckStatus.Info => ("info", "Info", Theme.InfoBadge, r.Summary),
                _ => ("pending", "Preskočené", Theme.GrayBadge, r.Summary),
            };
        return _cts is not null
            ? ("running", "Prebieha", Theme.InfoBadge, "Overujem…")
            : ("pending", "Nespustené", Theme.GrayBadge, "Kontrola ešte nebežala.");
    }

    private void DrawRow(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0)
            return;
        var g = e.Graphics;
        var b = e.Bounds;
        var k = DeviceDpi / 96f;

        if (_list.Items[e.Index] is string category)
        {
            g.FillRectangle(Brushes.White, b);
            using var f = Theme.Semibold(8.5f);
            TextRenderer.DrawText(g, category.ToUpperInvariant(), f, new Rectangle(b.X + (int)(14 * k), b.Y + (int)(9 * k), b.Width, b.Height), Theme.Muted, TextFormatFlags.Left | TextFormatFlags.Top);
            using var line = new Pen(Theme.Divider);
            g.DrawLine(line, b.X, b.Bottom - 1, b.Right, b.Bottom - 1);
            return;
        }

        var check = (ICheck)_list.Items[e.Index];
        var selected = (e.State & DrawItemState.Selected) != 0;
        using (var bg = new SolidBrush(selected ? Theme.BlueSoft : Color.White))
            g.FillRectangle(bg, b);
        if (selected)
        {
            using var stripe = new SolidBrush(Theme.Blue);
            g.FillRectangle(stripe, b.X, b.Y, 3 * k, b.Height);
        }
        using (var line = new Pen(Theme.Divider))
            g.DrawLine(line, b.X, b.Bottom - 1, b.Right, b.Bottom - 1);

        var (icon, label, colors, summary) = Describe(check);
        Theme.DrawStatusIcon(g, new RectangleF(b.X + 14 * k, b.Y + (b.Height - 18 * k) / 2, 18 * k, 18 * k), icon);

        // štítok vpravo
        using var badgeFont = Theme.Ui(9f);
        var ts = TextRenderer.MeasureText(label, badgeFont, Size.Empty, TextFormatFlags.NoPadding);
        var bw = ts.Width + 16 * k;
        var bh = ts.Height + 4 * k;
        var br = new RectangleF(b.Right - 14 * k - bw, b.Y + (b.Height - bh) / 2, bw, bh);
        Theme.FillPill(g, br, colors.Back);
        TextRenderer.DrawText(g, label, badgeFont, Rectangle.Round(br), colors.Fore, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

        // názov a zhrnutie
        var textLeft = (int)(46 * k);
        var textWidth = (int)(br.X - b.X - textLeft - 12 * k);
        using var nameFont = Theme.Semibold(10.5f);
        using var sumFont = Theme.Ui(9f);
        TextRenderer.DrawText(g, check.Name, nameFont, new Rectangle(b.X + textLeft, b.Y + (int)(11 * k), textWidth, (int)(22 * k)), Theme.Text,
            TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        TextRenderer.DrawText(g, summary, sumFont, new Rectangle(b.X + textLeft, b.Y + (int)(35 * k), textWidth, (int)(20 * k)), Theme.Muted,
            TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
    }

    private void OnSelectionChanged()
    {
        var i = _list.SelectedIndex;
        if (i >= 0 && _list.Items[i] is string)
        {
            // hlavičky skupín sa nevyberajú: posunúť sa v smere pohybu
            var dir = i < _lastIndex ? -1 : 1;
            var j = i + dir;
            while (j >= 0 && j < _list.Items.Count && _list.Items[j] is string) j += dir;
            if (j < 0 || j >= _list.Items.Count)
                j = i - dir;
            if (j >= 0 && j < _list.Items.Count && _list.Items[j] is ICheck)
            {
                _list.SelectedIndex = j;
                return;
            }
        }
        _lastIndex = i;
        ShowSelected();
    }

    private ICheck? SelectedCheck => _list.SelectedIndex >= 0 ? _list.Items[_list.SelectedIndex] as ICheck : null;

    private void ShowSelected()
    {
        var check = SelectedCheck;
        _detail.SuspendLayout();
        try
        {
            if (check is null)
            {
                _detailName.Text = "";
                _detailBadge.Visible = _foundCaption.Visible = _found.Visible = _detailsCaption.Visible = _details.Visible = _hintBox.Visible = _idle.Visible = false;
                return;
            }

            var (_, label, colors, _) = Describe(check);
            _detailName.Text = check.Name;
            _detailBadge.Set(label, colors);
            _detailBadge.Visible = true;

            _results.TryGetValue(check.Id, out var r);
            _idle.Visible = r is null;
            _idle.Text = _cts is not null ? "Kontrola prebieha…" : "Kontrola ešte nebežala. Stlačte „Spustiť test“.";
            _foundCaption.Visible = _found.Visible = r is not null;
            _found.Text = r?.Summary ?? "";
            _detailsCaption.Visible = _details.Visible = r is not null;
            _details.Text = string.IsNullOrWhiteSpace(r?.Detail)
                ? $"Trvanie: {r?.Duration.TotalMilliseconds:0} ms"
                : r!.Detail.ReplaceLineEndings(Environment.NewLine) + $"{Environment.NewLine}{Environment.NewLine}Trvanie: {r.Duration.TotalMilliseconds:0} ms";

            var showHint = r is not null && (!string.IsNullOrWhiteSpace(r.Hint) || r.Fix is not null) && r.Status is not CheckStatus.Ok;
            _hintBox.Visible = showHint;
            _hint.Text = r?.Hint ?? "";
            _hint.Visible = !string.IsNullOrWhiteSpace(r?.Hint);
            _fixButton.Visible = r?.Fix is not null;
            if (r?.Fix is not null)
                _fixButton.Text = "Opraviť automaticky" + (r.Fix.RequiresAdmin ? " (vyžaduje správcu)" : "");
            _fixButton.Enabled = _cts is null;
            FitDetailWidths();
        }
        finally
        {
            _detail.ResumeLayout();
        }
    }

    // ---------- spúšťanie kontrol ----------

    private async Task RunAllAsync()
    {
        if (_cts is not null)
            return;
        _cts = new CancellationTokenSource();
        PopulateRows();
        SetBusy(true);

        var checks = _order.Select(id => _checks[id]).ToList();
        var done = 0;
        UpdateProgress(done, checks.Count);
        var progress = new Progress<CheckResult>(r =>
        {
            _results[r.Id] = r;
            done++;
            UpdateProgress(done, checks.Count);
            InvalidateCheck(r.Id);
            if (SelectedCheck?.Id == r.Id)
                ShowSelected();
        });

        try
        {
            // kontroly bežia paralelne (sieťové sú pomalé), poradie v zozname sa nemení
            var token = _cts.Token;
            await Task.WhenAll(checks.Select(c => Task.Run(async () =>
            {
                var r = await _runner.RunOneAsync(c, token);
                ((IProgress<CheckResult>)progress).Report(r);
            })));
            // Progress<T> doručuje asynchrónne, počkáme na posledné hlásenia
            await Task.Delay(50);
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            _cts.Dispose();
            _cts = null;
            _ranOnce = true;
            SetBusy(false);
            SelectWorst();
            UpdateSummary();
        }
    }

    private void SelectWorst()
    {
        var worst = _order.Select(id => _results.GetValueOrDefault(id)).FirstOrDefault(r => r?.Status == CheckStatus.Error)
            ?? _order.Select(id => _results.GetValueOrDefault(id)).FirstOrDefault(r => r?.Status == CheckStatus.Warning);
        if (worst is null)
            return;
        for (var i = 0; i < _list.Items.Count; i++)
            if (_list.Items[i] is ICheck c && c.Id == worst.Id)
            {
                _list.SelectedIndex = i;
                return;
            }
    }

    private void InvalidateCheck(string id)
    {
        for (var i = 0; i < _list.Items.Count; i++)
            if (_list.Items[i] is ICheck c && c.Id == id)
            {
                _list.Invalidate(_list.GetItemRectangle(i));
                return;
            }
    }

    private void UpdateProgress(int done, int total)
    {
        _progressText.Text = $"Kontrolujem {Math.Min(done + 1, total)} z {total}…";
        _progressBar.Value = total == 0 ? 0 : (float)done / total;
    }

    private async Task RerunAsync(string id)
    {
        if (!_checks.TryGetValue(id, out var check))
            return;
        var r = await Task.Run(() => _runner.RunOneAsync(check, CancellationToken.None));
        _results[r.Id] = r;
        InvalidateCheck(r.Id);
    }

    private void SetBusy(bool busy)
    {
        _progressArea.Visible = busy;
        _chips.Visible = !busy && _ranOnce;
        _run.Enabled = !busy;
        _run.Text = busy ? "Prebieha…" : "Spustiť test";
        _export.Enabled = !busy && _results.Count > 0;
        _environment.Enabled = !busy;
        UseWaitCursor = busy;
        _list.Invalidate();
        ShowSelected();
    }

    // Po zmene prostredia staré výsledky neplatia; test sa spustí až tlačidlom.
    private void ResetResults()
    {
        PopulateRows();
        _ranOnce = false;
        SetBusy(false);
        UpdateSummary();
        ShowSelected();
    }

    private void UpdateSummary()
    {
        var report = CurrentReport();
        var ok = report.Count(CheckStatus.Ok) + report.Count(CheckStatus.Info);
        var warn = report.Count(CheckStatus.Warning);
        var err = report.Count(CheckStatus.Error);
        _chipOk.Set($"{ok} v poriadku", Theme.OkBadge);
        _chipWarn.Set($"{warn} {Plural(warn, "upozornenie", "upozornenia", "upozornení")}", Theme.WarnBadge);
        _chipErr.Set($"{err} {Plural(err, "chyba", "chyby", "chýb")}", Theme.ErrBadge);
        _chips.Visible = _ranOnce;
        UpdateStatusBar();
    }

    internal static string Plural(int n, string one, string few, string many) => n == 1 ? one : n is >= 2 and <= 4 ? few : many;

    private void UpdateStatusBar()
    {
        var reader = _results.GetValueOrDefault("card:reader");
        _statusReader.Text = "Čítačka: " + (reader is null ? "nekontrolovaná" : reader.Status switch
        {
            CheckStatus.Ok => "karta vložená",
            CheckStatus.Warning when reader.Summary.Contains("nie je vložená", StringComparison.Ordinal) => "pripojená, bez karty",
            CheckStatus.Warning => "upozornenie",
            _ => "nenájdená",
        });
        var network = _results.Values.Where(r => r.Category == CheckCategory.Network).ToList();
        var failed = network.Count(r => r.Status == CheckStatus.Error);
        _statusServices.Text = "Služby eZdravia: " + (network.Count == 0 ? "nekontrolované" : failed == 0 ? "dostupné" : $"nedostupné ({failed})");
    }

    // ---------- opravy ----------

    private async Task FixSelectedAsync()
    {
        var check = SelectedCheck;
        if (check is null || _cts is not null || !_results.TryGetValue(check.Id, out var r) || r.Fix is null)
            return;

        if (r.Fix.RequiresAdmin && !_platform.Host.IsElevated)
        {
            var answer = MessageBox.Show(this,
                "Táto oprava mení nastavenia počítača (služby alebo register HKLM) a vyžaduje práva správcu." + Environment.NewLine + Environment.NewLine +
                "Reštartovať aplikáciu ako správca?",
                "Potrebné práva správcu", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
            if (answer == DialogResult.Yes)
                RestartElevated();
            return;
        }

        _fixButton.Enabled = false;
        string message;
        bool success;
        try
        {
            var outcome = await r.Fix.ApplyAsync(CancellationToken.None);
            (success, message) = (outcome.Success, outcome.Message);
        }
        catch (Exception ex)
        {
            (success, message) = (false, r.Fix.Label + ": " + ex.Message);
        }
        await RerunAsync(check.Id);
        ShowSelected();
        UpdateSummary();
        MessageBox.Show(this, message, "Výsledok opravy", MessageBoxButtons.OK, success ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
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

    internal static void OpenUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (System.ComponentModel.Win32Exception)
        {
        }
    }

    // ---------- report ----------

    internal static DiagnosticReport CreateReport(EnvironmentProfile env, PlatformServices platform, IReadOnlyList<CheckResult> results) =>
        new(DateTimeOffset.Now, env.Name, platform.Host.MachineName, platform.Host.UserName, platform.Host.OsDescription,
            platform.Host.IsElevated, AppVersion, results);

    private DiagnosticReport CurrentReport() =>
        CreateReport(SelectedEnvironment, _platform, _order.Where(_results.ContainsKey).Select(id => _results[id]).ToList());

    private void ShowReport()
    {
        using var dialog = new ReportDialog(CurrentReport());
        dialog.ShowDialog(this);
    }
}
