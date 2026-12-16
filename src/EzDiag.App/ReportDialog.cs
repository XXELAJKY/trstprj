using EzDiag.Core.Reporting;

namespace EzDiag.App;

/// <summary>Dialóg „Report pre helpdesk“ ako v prototype: text správy, Kopírovať, Uložiť ako súbor, Zavrieť.</summary>
internal sealed class ReportDialog : Form
{
    private readonly string _text;
    private readonly string _json;
    private readonly string _fileName;
    private readonly Label _message = new() { AutoSize = true, ForeColor = Theme.OkBadge.Fore, Dock = DockStyle.Left, Padding = new Padding(0, 9, 0, 0) };

    public ReportDialog(DiagnosticReport report)
        : this(ReportWriter.ToText(report), ReportWriter.ToJson(report), $"eZdravie-diagnostika-{report.MachineName}-{DateTime.Now:yyyyMMdd-HHmm}")
    {
    }

    public ReportDialog(string reportText, string json, string fileName)
    {
        _text = reportText;
        _json = json;
        _fileName = fileName;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96f, 96f);
        Text = "Report pre helpdesk";
        Icon = Theme.AppIcon;
        ClientSize = new Size(660, 520);
        MinimumSize = new Size(480, 380);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = false;
        MaximizeBox = false;
        BackColor = Color.White;
        Font = Theme.Ui(10f);

        var head = new Panel { Dock = DockStyle.Top, Height = 72, Padding = new Padding(22, 18, 22, 0) };
        head.Controls.Add(new Label
        {
            Text = "Pošlite tento text alebo súbor technickej podpore. Neobsahuje PIN ani privátne kľúče.",
            Dock = DockStyle.Top,
            AutoSize = true,
            ForeColor = Theme.TextBody,
            Font = Theme.Ui(9.75f),
            Padding = new Padding(0, 4, 0, 0),
        });
        head.Controls.Add(new Label { Text = "Report pre helpdesk", Dock = DockStyle.Top, AutoSize = true, Font = Theme.Semibold(13.5f) });

        var textHost = new Panel { Dock = DockStyle.Fill, Padding = new Padding(22, 10, 22, 14) };
        var frame = new RoundedPanel { Dock = DockStyle.Fill, Fill = Color.FromArgb(0xF7, 0xF7, 0xF7), Radius = 4, Padding = new Padding(10) };
        var text = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            BorderStyle = BorderStyle.None,
            BackColor = Color.FromArgb(0xF7, 0xF7, 0xF7),
            Font = new Font("Consolas", 9f),
            Text = reportText.ReplaceLineEndings("\r\n"),
        };
        frame.Controls.Add(text);
        textHost.Controls.Add(frame);

        var footer = new Panel { Dock = DockStyle.Bottom, Height = 66, BackColor = Theme.StatusBar, Padding = new Padding(22, 16, 22, 16) };
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, WrapContents = false, BackColor = Theme.StatusBar };
        var copy = new FlatButton("Kopírovať", primary: false) { Margin = new Padding(0, 0, 8, 0), Font = Theme.Ui(10f), MinimumSize = new Size(0, 34) };
        var save = new FlatButton("Uložiť ako súbor…", primary: true) { Margin = new Padding(0, 0, 8, 0), Font = Theme.Ui(10f), MinimumSize = new Size(0, 34) };
        var close = new FlatButton("Zavrieť", primary: false) { Margin = Padding.Empty, Font = Theme.Ui(10f), MinimumSize = new Size(0, 34), DialogResult = DialogResult.Cancel };
        buttons.Controls.AddRange([copy, save, close]);
        _message.BackColor = Theme.StatusBar;
        footer.Controls.Add(_message);
        footer.Controls.Add(buttons);
        footer.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 1, BackColor = Theme.Border });

        Controls.Add(textHost);
        Controls.Add(head);
        Controls.Add(footer);
        CancelButton = close;

        copy.Click += (_, _) =>
        {
            Clipboard.SetText(text.Text);
            _message.Text = "Skopírované do schránky.";
        };
        save.Click += (_, _) => Save();
    }

    private void Save()
    {
        using var dialog = new SaveFileDialog
        {
            Filter = "Textová správa (*.txt)|*.txt|JSON (*.json)|*.json",
            FileName = _fileName + ".txt",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;
        File.WriteAllText(dialog.FileName, dialog.FilterIndex == 2 ? _json : _text);
        _message.Text = "Uložené: " + Path.GetFileName(dialog.FileName);
    }
}
