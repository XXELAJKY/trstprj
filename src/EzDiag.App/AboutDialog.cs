namespace EzDiag.App;

/// <summary>Okienko „O autorovi“ po kliknutí na VIAIMAGIA.COM v stavovom riadku: odkaz na autora, Buy me a coffee a QR kód.</summary>
internal sealed class AboutDialog : Form
{
    internal const string AuthorUrl = "https://viaimagia.com";
    internal const string CoffeeUrl = "https://buymeacoffee.com/viaimagia.com";

    private static readonly Color CoffeeYellow = Color.FromArgb(0xFF, 0xDD, 0x00);
    private static readonly Color CoffeeYellowDark = Color.FromArgb(0xF0, 0xCE, 0x00);

    private readonly AppUpdater _updater;
    private readonly Label _updateStatus = new() { AutoSize = true, ForeColor = Theme.Muted, Margin = new Padding(0, 2, 0, 0) };
    private readonly LinkLabel _updateCheck = new()
    {
        Text = "Skontrolovať aktualizácie",
        AutoSize = true,
        LinkColor = Theme.Blue,
        ActiveLinkColor = Theme.BlueDark,
        VisitedLinkColor = Theme.Blue,
        LinkBehavior = LinkBehavior.HoverUnderline,
        Margin = Padding.Empty,
    };

    public AboutDialog(AppUpdater updater)
    {
        _updater = updater;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96f, 96f);
        Text = "O autorovi";
        Icon = Theme.AppIcon;
        ClientSize = new Size(440, 262);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = false;
        MaximizeBox = false;
        BackColor = Color.White;
        Font = Theme.Ui(10f);

        // ľavý stĺpec: autor, veta, tlačidlo kávy
        var left = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Margin = new Padding(0, 0, 20, 0),
        };
        left.Controls.Add(new Label { Text = "Autor", AutoSize = true, ForeColor = Theme.Muted, Font = Theme.Ui(9f), Margin = Padding.Empty });
        var author = new LinkLabel
        {
            Text = "VIAIMAGIA.COM",
            AutoSize = true,
            Font = Theme.Ui(14f, FontStyle.Bold),
            LinkColor = Theme.Blue,
            ActiveLinkColor = Theme.BlueDark,
            VisitedLinkColor = Theme.Blue,
            LinkBehavior = LinkBehavior.HoverUnderline,
            Margin = new Padding(0, 0, 0, 12),
        };
        author.LinkClicked += (_, _) => MainForm.OpenUrl(AuthorUrl);
        left.Controls.Add(author);
        left.Controls.Add(new Label
        {
            Text = "Ak vám aplikácia pomohla, môžete autora podporiť kávou.",
            AutoSize = true,
            MaximumSize = new Size(230, 0),
            ForeColor = Theme.TextBody,
            Font = Theme.Ui(9.75f),
            Margin = new Padding(0, 0, 0, 14),
        });
        var coffee = new Button
        {
            Text = "Buy me a coffee",
            FlatStyle = FlatStyle.Flat,
            UseVisualStyleBackColor = false,
            BackColor = CoffeeYellow,
            ForeColor = Theme.Text,
            Font = Theme.Semibold(10f),
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(0, 36),
            Padding = new Padding(10, 0, 10, 0),
            Margin = Padding.Empty,
            Cursor = Cursors.Hand,
        };
        coffee.FlatAppearance.BorderColor = CoffeeYellow;
        coffee.FlatAppearance.MouseOverBackColor = CoffeeYellowDark;
        coffee.FlatAppearance.MouseDownBackColor = CoffeeYellowDark;
        coffee.Click += (_, _) => MainForm.OpenUrl(CoffeeUrl);
        left.Controls.Add(coffee);

        // pravý stĺpec: QR kód
        var right = new FlowLayoutPanel
        {
            AutoSize = true,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Margin = Padding.Empty,
        };
        var qr = new PictureBox
        {
            Image = Theme.BuyMeACoffeeQr,
            SizeMode = PictureBoxSizeMode.Zoom,
            Size = new Size(132, 132),
            Margin = Padding.Empty,
            Cursor = Cursors.Hand,
        };
        qr.Click += (_, _) => MainForm.OpenUrl(CoffeeUrl);
        right.Controls.Add(qr);
        right.Controls.Add(new Label
        {
            Text = "Naskenujte mobilom",
            AutoSize = false,
            Width = 132,
            Height = 20,
            TextAlign = ContentAlignment.MiddleCenter,
            ForeColor = Theme.Muted,
            Font = Theme.Ui(8.25f),
            Margin = new Padding(0, 4, 0, 0),
        });

        var content = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Padding = new Padding(24, 20, 24, 12),
        };
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        content.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        content.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        content.Controls.Add(left, 0, 0);
        content.Controls.Add(right, 1, 0);

        var footer = new Panel { Dock = DockStyle.Bottom, Height = 60, BackColor = Theme.StatusBar, Padding = new Padding(22, 12, 18, 12) };
        var close = new FlatButton("Zavrieť", primary: true)
        {
            Dock = DockStyle.Right,
            Font = Theme.Ui(10f),
            MinimumSize = new Size(96, 34),
            DialogResult = DialogResult.Cancel,
        };
        footer.Controls.Add(close);
        var updates = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = Padding.Empty };
        _updateCheck.Font = Theme.Ui(9f);
        _updateStatus.Font = Theme.Ui(8.25f);
        updates.Controls.Add(_updateCheck);
        updates.Controls.Add(_updateStatus);
        footer.Controls.Add(updates);
        updates.BringToFront();
        _updateCheck.LinkClicked += async (_, _) => await _updater.CheckAsync();
        _updater.StateChanged += ShowUpdateState;
        FormClosed += (_, _) => _updater.StateChanged -= ShowUpdateState;
        ShowUpdateState();

        Controls.Add(content);
        Controls.Add(new Panel { Dock = DockStyle.Bottom, Height = 1, BackColor = Theme.Border });
        Controls.Add(footer);
        AcceptButton = close;
        CancelButton = close;
    }

    private void ShowUpdateState()
    {
        _updateCheck.Enabled = AppUpdater.Enabled && _updater.State is not (UpdateState.Checking or UpdateState.Ready);
        _updateStatus.Text = !AppUpdater.Enabled
            ? $"Verzia {MainForm.AppVersion} (vývojová zostava, bez aktualizácií)"
            : _updater.State switch
            {
                UpdateState.Checking => "Kontrolujem a sťahujem…",
                UpdateState.UpToDate => $"Verzia {MainForm.AppVersion} je najnovšia.",
                UpdateState.Ready => $"Verzia {_updater.ReadyVersion} je pripravená, nainštalujte ju v hlavnom okne.",
                UpdateState.Failed => "Kontrola zlyhala: " + (_updater.LastError ?? "neznáma chyba"),
                _ => $"Verzia {MainForm.AppVersion}",
            };
    }
}
