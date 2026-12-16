using System.Drawing.Drawing2D;
using System.Globalization;
using EzDiag.Core.Card;
using EzDiag.Core.Environments;
using EzDiag.Core.Nzis;
using EzDiag.Core.Platform;
using EzDiag.Core.Reporting;

namespace EzDiag.App;

/// <summary>
/// Stránka „Kontrola karty ePZP“ podľa prototypu: 1. vloženie karty, 2. PIN, 3. výsledok
/// (pracovník, poskytovateľ, odbornosti, pracovnoprávne vzťahy) z registra JRÚZ cez DajZPr_v1.
/// </summary>
internal sealed class CardPage : Panel
{
    private enum Step { Insert, Pin, Reading, Result }

    private static readonly CultureInfo Sk = CultureInfo.GetCultureInfo("sk-SK");

    private readonly PlatformServices _platform;
    private readonly ICardPinVerifier _pinVerifier;
    private readonly Func<EnvironmentProfile> _environment;
    private readonly System.Windows.Forms.Timer _poll = new() { Interval = 1500 };
    private readonly System.Windows.Forms.Timer _spin = new() { Interval = 120 };

    private Step _step = Step.Insert;
    private IReadOnlyList<ProfessionalCertificate> _cards = [];
    private ProfessionalCertificate? _card;
    private CardReport? _report;
    private bool _busy;
    private bool _cardWasAbsent = true;
    private int _spinFrame;

    // spoločné
    private readonly FlowLayoutPanel _steps = new() { AutoSize = true, WrapContents = false, Margin = new Padding(0, 20, 0, 0) };
    private readonly Pill[] _stepPills = [new(), new(), new()];
    private readonly Panel _stage = new() { Dock = DockStyle.Fill, Padding = new Padding(0, 22, 0, 0) };

    // 1. vloženie karty
    private readonly RoundedPanel _insertBox = new() { Padding = new Padding(28) };
    private readonly Label _insertStatus = new() { AutoSize = true, ForeColor = Theme.TextBody, Font = Theme.Ui(9.75f), Margin = new Padding(0, 14, 0, 0) };
    private readonly Label _insertHint = new() { AutoSize = true, ForeColor = Theme.Muted, Font = Theme.Ui(9f), MaximumSize = new Size(520, 0), Margin = new Padding(0, 6, 0, 0) };
    private readonly ComboBox _certCombo = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 420, Margin = new Padding(0, 4, 0, 0), Visible = false };
    private readonly Label _certComboLabel = new() { Text = "Certifikát pracovníka", AutoSize = true, Font = Theme.Semibold(9.75f), Margin = new Padding(0, 16, 0, 0), Visible = false };
    private readonly FlatButton _continue = new("Pokračovať", primary: true) { Margin = new Padding(0, 18, 0, 0), Enabled = false };

    // 2. PIN
    private readonly RoundedPanel _pinBox = new() { Padding = new Padding(28) };
    private readonly Label _pinCard = new() { AutoSize = true, ForeColor = Theme.OkBadge.Fore, Font = Theme.Ui(9.75f), MaximumSize = new Size(520, 0) };
    private readonly TextBox _pin = new() { UseSystemPasswordChar = true, MaxLength = 8, Width = 220, Font = Theme.Ui(14f), Margin = new Padding(0, 4, 0, 0) };
    private readonly Label _pinError = new() { AutoSize = true, ForeColor = Theme.ErrBadge.Fore, Font = Theme.Ui(9.75f), Margin = new Padding(0, 8, 0, 0), MaximumSize = new Size(520, 0), Visible = false };
    private readonly FlatButton _verify = new("Overiť", primary: true) { Margin = new Padding(0, 0, 8, 0) };
    private readonly FlatButton _cancelPin = new("Zrušiť", primary: false) { Margin = Padding.Empty };
    private readonly LinkLabel _contextToggle = new() { Text = "Kontext prihlásenia (nepovinné)", AutoSize = true, Margin = new Padding(0, 16, 0, 0), LinkColor = Theme.Blue, Font = Theme.Ui(9f) };
    private readonly TableLayoutPanel _contextPanel = new() { AutoSize = true, ColumnCount = 2, Visible = false, Margin = new Padding(0, 6, 0, 0) };
    private readonly TextBox _ctxSpecialization = new() { Width = 150, Text = UserContext.Default.SpecializationCode };
    private readonly TextBox _ctxOupzs = new() { Width = 150, Text = UserContext.Default.OupzsCode };

    // 3. priebeh
    private readonly RoundedPanel _readingBox = new() { Padding = new Padding(28) };
    private readonly Label _readingTitle = new() { AutoSize = true, Font = Theme.Semibold(13.5f) };
    private readonly Label[] _readingLines = [new(), new(), new()];

    // 4. výsledok
    private readonly FlowLayoutPanel _result = new() { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true };

    public CardPage(PlatformServices platform, ICardPinVerifier pinVerifier, Func<EnvironmentProfile> environment)
    {
        _platform = platform;
        _pinVerifier = pinVerifier;
        _environment = environment;
        Dock = DockStyle.Fill;
        BackColor = Color.White;
        Padding = new Padding(28, 24, 28, 20);

        var header = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        header.Controls.Add(new Label { Text = "Kontrola karty ePZP", AutoSize = true, Font = Theme.Semibold(19.5f), ForeColor = Theme.BlueDark });
        header.Controls.Add(new Label
        {
            Text = "Overí kartu zdravotníckeho pracovníka: kto je držiteľ, akú má odbornosť, v akých pracovnoprávnych vzťahoch je a ku ktorému poskytovateľovi patrí.",
            AutoSize = true,
            MaximumSize = new Size(640, 0),
            Font = Theme.Ui(10.5f),
            ForeColor = Theme.TextBody,
            Margin = new Padding(1, 8, 0, 0),
        });
        foreach (var p in _stepPills)
        {
            p.Font = Theme.Ui(9.75f);
            p.Margin = new Padding(0, 0, 8, 0);
            _steps.Controls.Add(p);
        }
        header.Controls.Add(_steps);

        BuildInsert();
        BuildPin();
        BuildReading();

        // Všetky kroky sú v okne od začiatku (skryté), aby ich Windows prepočítal pre DPI spolu s oknom.
        foreach (var box in new Control[] { _insertBox, _pinBox, _readingBox })
            box.Location = new Point(0, _stage.Padding.Top);
        _stage.Controls.AddRange([_result, _insertBox, _pinBox, _readingBox]);
        Controls.Add(_stage);
        Controls.Add(header);

        _poll.Tick += (_, _) => PollCard();
        _spin.Tick += (_, _) => { _spinFrame++; UpdateReading(null); };
        VisibleChanged += (_, _) => { if (Visible && _step == Step.Insert) { PollCard(); _poll.Start(); } else if (!Visible) _poll.Stop(); };
        Disposed += (_, _) => { _poll.Dispose(); _spin.Dispose(); };

        ShowStep(Step.Insert);
    }

    // ---------- stavba ----------

    private void BuildInsert()
    {
        _insertBox.Width = 760;
        _insertBox.Height = 300;
        var row = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, BackColor = Color.White };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 230));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row.Controls.Add(new CardIllustration { Size = new Size(200, 150), Anchor = AnchorStyles.Left, Margin = new Padding(0, 0, 28, 0) }, 0, 0);

        var text = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Color.White };
        text.Controls.Add(new Label { Text = "Vložte kartu ePZP do čítačky", AutoSize = true, Font = Theme.Semibold(13.5f) });
        text.Controls.Add(new Label { Text = "Čipom nahor, smerom do čítačky. Karta sa rozpozná automaticky.", AutoSize = true, MaximumSize = new Size(480, 0), Font = Theme.Ui(10.5f), ForeColor = Theme.TextBody, Margin = new Padding(0, 6, 0, 0) });
        text.Controls.Add(_insertStatus);
        text.Controls.Add(_insertHint);
        text.Controls.Add(_certComboLabel);
        text.Controls.Add(_certCombo);
        text.Controls.Add(_continue);
        row.Controls.Add(text, 1, 0);
        _insertBox.Controls.Add(row);

        _certCombo.Format += (_, e) => e.Value = e.ListItem is ProfessionalCertificate c ? Describe(c) : e.Value;
        _continue.Click += (_, _) => GoToPin();
    }

    private void BuildPin()
    {
        _pinBox.Width = 560;
        _pinBox.Height = 420;
        var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Color.White };
        flow.Controls.Add(_pinCard);
        flow.Controls.Add(new Label { Text = "Zadajte PIN ku karte", AutoSize = true, Font = Theme.Semibold(13.5f), Margin = new Padding(0, 14, 0, 0) });
        flow.Controls.Add(new Label { Text = "PIN sa posiela len do karty, aplikácia ho neukladá. Po troch nesprávnych pokusoch sa PIN zablokuje.", AutoSize = true, MaximumSize = new Size(500, 0), Font = Theme.Ui(9.75f), ForeColor = Theme.TextBody, Margin = new Padding(0, 4, 0, 0) });
        flow.Controls.Add(new Label { Text = "PIN (4 až 8 číslic)", AutoSize = true, Font = Theme.Semibold(9.75f), Margin = new Padding(0, 16, 0, 0) });
        flow.Controls.Add(_pin);
        flow.Controls.Add(_pinError);
        var buttons = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 18, 0, 0), BackColor = Color.White };
        buttons.Controls.Add(_verify);
        buttons.Controls.Add(_cancelPin);
        flow.Controls.Add(buttons);

        _contextPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _contextPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _contextPanel.Controls.Add(new Label { Text = "Odbornosť (kód JRÚZ)", AutoSize = true, Font = Theme.Ui(9f), Anchor = AnchorStyles.Left, Margin = new Padding(0, 4, 10, 4) }, 0, 0);
        _contextPanel.Controls.Add(_ctxSpecialization, 1, 0);
        _contextPanel.Controls.Add(new Label { Text = "OUPZS (kód JRÚZ)", AutoSize = true, Font = Theme.Ui(9f), Anchor = AnchorStyles.Left, Margin = new Padding(0, 4, 10, 4) }, 0, 1);
        _contextPanel.Controls.Add(_ctxOupzs, 1, 1);
        flow.Controls.Add(_contextToggle);
        flow.Controls.Add(_contextPanel);
        _pinBox.Controls.Add(flow);

        _pin.KeyPress += (_, e) => { if (!char.IsControl(e.KeyChar) && !char.IsAsciiDigit(e.KeyChar)) e.Handled = true; };
        _pin.KeyDown += async (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; await VerifyAsync(); } };
        _pin.TextChanged += (_, _) => _pinError.Visible = false;
        _verify.Click += async (_, _) => await VerifyAsync();
        _cancelPin.Click += (_, _) => Reset();
        _contextToggle.LinkClicked += (_, _) =>
        {
            _contextPanel.Visible = !_contextPanel.Visible;
            _pinBox.Height = _contextPanel.Visible ? 500 : 420;
        };
    }

    private void BuildReading()
    {
        _readingBox.Width = 560;
        _readingBox.Height = 200;
        var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Color.White };
        flow.Controls.Add(_readingTitle);
        foreach (var l in _readingLines)
        {
            l.AutoSize = true;
            l.Font = Theme.Ui(10f);
            l.ForeColor = Theme.TextBody;
            l.Margin = new Padding(0, 10, 0, 0);
            flow.Controls.Add(l);
        }
        _readingBox.Controls.Add(flow);
    }

    // ---------- kroky ----------

    private void ShowStep(Step step)
    {
        _step = step;
        _insertBox.Visible = step == Step.Insert;
        _pinBox.Visible = step == Step.Pin;
        _readingBox.Visible = step == Step.Reading;
        _result.Visible = step == Step.Result;

        var current = step switch { Step.Insert => 0, Step.Pin or Step.Reading => 1, _ => 2 };
        string[] labels = ["Vložte kartu", "Zadajte PIN", "Výsledok"];
        for (var i = 0; i < 3; i++)
        {
            var done = i < current || step == Step.Result;
            _stepPills[i].Font = i == current ? Theme.Semibold(9.75f) : Theme.Ui(9.75f);
            _stepPills[i].Set($"{(done ? "✓" : (i + 1).ToString(CultureInfo.InvariantCulture))}   {labels[i]}", i == current ? Theme.InfoBadge : Theme.GrayBadge);
        }

        if (step == Step.Insert && Visible)
        {
            PollCard();
            _poll.Start();
        }
        else
        {
            _poll.Stop();
        }
        if (step == Step.Pin)
            BeginInvoke(() => _pin.Focus());
    }

    private void PollCard()
    {
        if (_step != Step.Insert)
            return;
        IReadOnlyList<SmartCardReaderState> readers;
        try
        {
            readers = _platform.Readers.GetReaders();
        }
        catch (SmartCardServiceUnavailableException)
        {
            readers = [];
        }
        catch (Exception ex)
        {
            SetInsert("Čítačky sa nepodarilo zistiť: " + ex.Message, null, []);
            return;
        }

        if (readers.Count == 0)
        {
            SetInsert("Nenašla sa žiadna čítačka kariet.", "Pripojte čítačku. Ak je pripojená, skontrolujte ovládač v časti Kontrola inštalácie.", []);
            return;
        }
        var withCard = readers.FirstOrDefault(r => r.CardPresent);
        if (withCard is null)
        {
            _cardWasAbsent = true;
            SetInsert($"Čakám na kartu… ({string.Join(", ", readers.Select(r => r.Name))})", null, []);
            return;
        }

        var now = DateTime.Now;
        var cards = ProfessionalCertificateFinder.Find(_platform.Certificates.GetPersonalCertificates())
            .Where(c => c.Certificate.NotAfter > now && c.Certificate.NotBefore <= now)
            .OrderByDescending(c => c.Certificate.NotBefore)
            .ToList();
        if (cards.Count == 0)
        {
            SetInsert($"Karta je vložená v čítačke {withCard.Name}, ale certifikát pracovníka sa vo Windows nenašiel.",
                "Certifikáty z karty sprístupňuje ovládač karty ePZP (služba šírenia certifikátov). Vyberte a znova vložte kartu, alebo skontrolujte inštaláciu ovládača.", []);
            return;
        }
        SetInsert($"Karta rozpoznaná v čítačke {withCard.Name}.", null, cards);
    }

    private void SetInsert(string status, string? hint, IReadOnlyList<ProfessionalCertificate> cards)
    {
        _insertStatus.Text = status;
        _insertHint.Text = hint ?? "";
        _insertHint.Visible = hint is not null;
        var changed = cards.Count != _cards.Count || cards.Where((c, i) => c.Certificate.Thumbprint != _cards[i].Certificate.Thumbprint).Any();
        if (changed)
        {
            _cards = cards;
            _certCombo.Items.Clear();
            _certCombo.Items.AddRange([.. cards]);
            if (cards.Count > 0)
                _certCombo.SelectedIndex = 0;
        }
        _certCombo.Visible = _certComboLabel.Visible = cards.Count > 1;
        _continue.Enabled = cards.Count > 0;

        // Novo vložená karta s jedným certifikátom: rovno na PIN, ako v prototype.
        if (_cardWasAbsent && cards.Count == 1)
            GoToPin();
    }

    private void GoToPin()
    {
        if (_certCombo.SelectedItem is not ProfessionalCertificate card)
            return;
        _card = card;
        _cardWasAbsent = false;
        _pin.Text = "";
        _pinError.Visible = false;
        _pinCard.Text = "✓  Karta rozpoznaná: " + Describe(card);
        ShowStep(Step.Pin);
    }

    private async Task VerifyAsync()
    {
        if (_busy || _card is null)
            return;
        var pin = _pin.Text;
        if (pin.Length is < 4 or > 8)
        {
            ShowPinError("PIN musí mať 4 až 8 číslic.");
            return;
        }

        _busy = true;
        var card = _card;
        var env = _environment();
        var context = new UserContext(
            string.IsNullOrWhiteSpace(_ctxSpecialization.Text) ? UserContext.Default.SpecializationCode : _ctxSpecialization.Text.Trim(),
            string.IsNullOrWhiteSpace(_ctxOupzs.Text) ? UserContext.Default.OupzsCode : _ctxOupzs.Text.Trim());
        try
        {
            ShowStep(Step.Reading);
            _spin.Start();
            UpdateReading(0);

            var pinResult = await Task.Run(() => _pinVerifier.Verify(card.Certificate, pin));
            _pin.Text = "";
            pin = "";
            if (pinResult.Status is PinStatus.WrongPin or PinStatus.Cancelled)
            {
                ShowStep(Step.Pin);
                ShowPinError(pinResult.Message);
                return;
            }
            if (pinResult.Status is not (PinStatus.Ok or PinStatus.NotSupported))
            {
                ShowFailure(card, env, pinResult.Message, ["PIN: " + pinResult.Message + (pinResult.Detail is null ? "" : $" ({pinResult.Detail})")]);
                return;
            }

            UpdateReading(1);
            var service = new CardCheckService(env, c => new HttpNzisTransport(c.Certificate));
            var progress = new Progress<CardCheckStage>(s => UpdateReading(s == CardCheckStage.Token ? 1 : 2));
            var outcome = await service.RunAsync(card, context, progress, CancellationToken.None);
            ShowResult(card, env, outcome);
        }
        catch (CardCheckException ex)
        {
            ShowFailure(card, env, ex.Message, ex.Log);
        }
        catch (Exception ex)
        {
            ShowFailure(card, env, ex.Message, [ex.ToString()]);
        }
        finally
        {
            _spin.Stop();
            _busy = false;
        }
    }

    private void ShowPinError(string text)
    {
        _pinError.Text = text;
        _pinError.Visible = true;
        _pin.Focus();
    }

    private int _readingStage;

    private void UpdateReading(int? stage)
    {
        if (stage is { } s)
            _readingStage = s;
        string[] spinner = ["◐", "◓", "◑", "◒"];
        _readingTitle.Text = spinner[_spinFrame % 4] + "  Overujem kartu…";
        string[] lines = ["Overujem PIN v karte", "Prihlasujem sa do eZdravia (IAM)", "Načítavam údaje z registra pracovníkov"];
        for (var i = 0; i < 3; i++)
        {
            _readingLines[i].Text = (i < _readingStage ? "✓  " : i == _readingStage ? "›  " : "○  ") + lines[i];
            _readingLines[i].ForeColor = i < _readingStage ? Theme.OkBadge.Fore : i == _readingStage ? Theme.Text : Theme.Muted;
            _readingLines[i].Font = i == _readingStage ? Theme.Semibold(10f) : Theme.Ui(10f);
        }
    }

    private void Reset()
    {
        _card = null;
        _report = null;
        _cards = [];
        _certCombo.Items.Clear();
        _pin.Text = "";
        ShowStep(Step.Insert);
    }

    // ---------- výsledok ----------

    private CardReport NewReport(ProfessionalCertificate card, EnvironmentProfile env, WorkerProfile? profile, string? error, IReadOnlyList<string> log) =>
        new(DateTimeOffset.Now, env.Name, _platform.Host.MachineName, _platform.Host.UserName, MainForm.AppVersion,
            card.Certificate.Subject, card.Certificate.Thumbprint, card.Certificate.NotAfter, card.JruzId, profile, error, log);

    private void ShowFailure(ProfessionalCertificate card, EnvironmentProfile env, string message, IReadOnlyList<string> log)
    {
        _report = NewReport(card, env, null, message, log);
        _result.SuspendLayout();
        _result.Controls.Clear();
        _result.Controls.Add(Banner(Theme.ErrBadge, "err", "Kartu sa nepodarilo overiť.", "", retry: true));
        var detail = Paragraph(message);
        detail.ForeColor = Theme.ErrBadge.Fore;
        detail.Font = Theme.Ui(10.5f);
        _result.Controls.Add(detail);
        _result.Controls.Add(Section("Čo skontrolovať"));
        _result.Controls.Add(Paragraph(
            "• Karta je vložená a PIN je správny.\r\n" +
            "• Kontrola inštalácie je bez chýb (certifikáty NCZI, čítačka, čas počítača).\r\n" +
            "• Počítač sa dostane na adresy NZIS (firewall, proxy).\r\n" +
            "• Exportujte report a pošlite ho helpdesku, obsahuje priebeh komunikácie (bez PIN a bez tokenu)."));
        ScaleNew();
        _result.ResumeLayout();
        ShowStep(Step.Result);
        FitResult();
    }

    private void ShowResult(ProfessionalCertificate card, EnvironmentProfile env, CardCheckOutcome outcome)
    {
        var p = outcome.Profile;
        var today = DateTime.Today;
        var pzs = PzsDirectory.Default;
        _report = NewReport(card, env, p, null, outcome.Log);
        var active = p.HasActiveRelation(today);

        _result.SuspendLayout();
        _result.Controls.Clear();
        _result.Controls.Add(active
            ? Banner(Theme.OkBadge, "ok", "Karta je platná.", "Pracovník má v registri aktívny pracovnoprávny vzťah.", retry: false)
            : Banner(Theme.WarnBadge, "warn", "Karta je platná, ale pracovník nemá aktívny pracovnoprávny vzťah.", "V registri JRÚZ nie je evidovaný platný vzťah k poskytovateľovi. Pracovník sa nemusí vedieť prihlásiť do služieb eZdravia.", retry: false));

        var activeRelation = p.Relations.FirstOrDefault(r => r.Validity is null || r.Validity.IsActive(today)) ?? p.Relations.FirstOrDefault();
        var workPlace = activeRelation?.WorkPlaces.FirstOrDefault(w => w.Validity is null || w.Validity.IsActive(today)) ?? activeRelation?.WorkPlaces.FirstOrDefault();
        var pzsEntry = pzs.Find(workPlace?.OupzsCode) ?? pzs.Find(activeRelation?.SubjectId);

        var cards = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, Height = 240, Margin = new Padding(0, 16, 0, 0), Tag = "stretch" };
        cards.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        cards.Controls.Add(InfoCard("Pracovník",
        [
            ("Meno", p.FullName ?? card.HolderName, true),
            ("ID pracovníka (JRÚZ)", p.ZprId ?? outcome.ZprId, false),
            ("Kód zdrav. pracovníka", p.WorkerCodes.Count > 0 ? string.Join(", ", p.WorkerCodes) : "—", false),
            ("Povolanie", p.Qualifications.Select(q => q.Profession?.Name).FirstOrDefault(n => n is not null) ?? workPlace?.Profession?.Name ?? "—", false),
            ("Certifikát karty", "platný do " + card.Certificate.NotAfter.ToString("d. M. yyyy", Sk), false),
            ("Stav v registri", active ? "aktívny" : "bez aktívneho vzťahu", false),
        ], new Padding(0, 0, 8, 0)), 0, 0);
        cards.Controls.Add(InfoCard("Poskytovateľ (PZS)",
        [
            ("Názov", pzsEntry?.Name ?? (activeRelation is null ? "—" : "nenašiel sa v zozname PZS"), true),
            ("Kód PZS", pzsEntry?.Code ?? "—", false),
            ("ID OUPZS (JRÚZ)", workPlace?.OupzsCode ?? activeRelation?.SubjectId ?? "—", false),
            ("Miesto výkonu", workPlace?.Place ?? "—", false),
            ("Odbornosť na pracovisku", workPlace?.Specialization?.Name ?? "—", false),
        ], new Padding(8, 0, 0, 0)), 1, 0);
        _result.Controls.Add(cards);

        _result.Controls.Add(Section("Odbornosti"));
        _result.Controls.Add(Table(["Kód", "Odbornosť", "Povolanie", "Platná od – do", "Stav"], [36, 120, 60, 60, 40],
            p.Qualifications.Select(q => new[]
            {
                q.Specialization.Code ?? "—",
                q.Specialization.Name ?? "—",
                q.Profession?.Name ?? "—",
                q.Validity?.ToString() ?? "—",
                q.Validity is null || q.Validity.IsActive(today) ? "platná" : "neplatná",
            }).ToList(), "Register neuvádza žiadnu odbornosť."));

        _result.Controls.Add(Section("Pracovnoprávne vzťahy"));
        _result.Controls.Add(Table(["Poskytovateľ", "Kód PZS", "Druh vzťahu", "Úväzok", "Odbornosť", "Od – do", "Stav"], [120, 50, 55, 30, 80, 55, 40],
            p.Relations.Select(r =>
            {
                var w = r.WorkPlaces.FirstOrDefault();
                return new[]
                {
                    CardReportWriter.PzsName(w, r, pzs),
                    CardReportWriter.PzsCode(w, r, pzs),
                    r.Type?.Name ?? "—",
                    CardReportWriter.Workload(r.Workload),
                    string.Join(", ", r.WorkPlaces.Select(x => x.Specialization?.Name).Where(n => n is not null).Distinct()) is { Length: > 0 } s ? s : "—",
                    r.Validity?.ToString() ?? "—",
                    r.Validity is null || r.Validity.IsActive(today) ? "aktívny" : "ukončený",
                };
            }).ToList(), "Register neuvádza žiadny pracovnoprávny vzťah."));

        _result.Controls.Add(Paragraph($"Údaje z registra JRÚZ (služba DajZPr_v1), prostredie {env.Name}. Názvy poskytovateľov podľa zoznamu PZS pribaleného k aplikácii."));
        ScaleNew();
        _result.ResumeLayout();
        ShowStep(Step.Result);
        FitResult();
    }

    /// <summary>Ovládacie prvky výsledku vznikajú až po prepočte okna pre DPI, preto ich treba zväčšiť ručne.</summary>
    private void ScaleNew()
    {
        var k = DeviceDpi / 96f;
        if (Math.Abs(k - 1f) < 0.01f)
            return;
        foreach (Control c in _result.Controls)
            c.Scale(new SizeF(k, k));
    }

    private Control Banner((Color Back, Color Fore) colors, string icon, string title, string text, bool retry)
    {
        var box = new RoundedPanel { Fill = colors.Back, BorderColor = colors.Back, Padding = new Padding(14, 10, 14, 10), Height = 64, Tag = "stretch", Margin = Padding.Empty };
        var iconBox = new StatusIcon(icon) { Dock = DockStyle.Left, Width = 30, BackColor = colors.Back };
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, WrapContents = false, BackColor = colors.Back, Padding = new Padding(0, 4, 0, 0) };
        if (retry)
        {
            var again = Small("Skúsiť znova", primary: true);
            again.Click += (_, _) => GoToPin();
            buttons.Controls.Add(again);
        }
        var export = Small("Exportovať report", primary: false);
        export.Click += (_, _) => ShowReport();
        var other = Small("Skontrolovať inú kartu", primary: false);
        other.Click += (_, _) => Reset();
        buttons.Controls.Add(export);
        buttons.Controls.Add(other);
        var label = new Label { Dock = DockStyle.Fill, BackColor = colors.Back, ForeColor = colors.Fore, Font = Theme.Ui(10f), Text = text.Length == 0 ? title : title + "  " + text, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };
        box.Controls.Add(label);
        box.Controls.Add(buttons);
        box.Controls.Add(iconBox);
        label.Font = Theme.Ui(10.5f);
        new ToolTip().SetToolTip(label, text.Length == 0 ? title : title + "\r\n" + text);
        return box;
    }

    private static FlatButton Small(string text, bool primary) =>
        new(text, primary) { Font = Theme.Ui(9.75f), MinimumSize = new Size(0, 32), Margin = new Padding(8, 0, 0, 0) };

    private static Label Section(string text) =>
        new() { Text = text, AutoSize = true, Font = Theme.Semibold(11.25f), Margin = new Padding(0, 22, 0, 8) };

    private static Label Paragraph(string text) =>
        new() { Text = text, AutoSize = true, Font = Theme.Ui(9.75f), ForeColor = Theme.TextBody, Margin = new Padding(0, 16, 0, 0), Tag = "wrap" };

    private static Control InfoCard(string title, IReadOnlyList<(string Key, string Value, bool Bold)> rows, Padding margin)
    {
        var card = new RoundedPanel { Dock = DockStyle.Fill, Padding = new Padding(18, 16, 18, 14), Margin = margin };
        var grid = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, BackColor = Color.White };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 170));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        grid.Controls.Add(new Label { Text = title, AutoSize = true, Font = Theme.Semibold(11.25f), Margin = new Padding(0, 0, 0, 8) }, 0, 0);
        grid.SetColumnSpan(grid.GetControlFromPosition(0, 0)!, 2);
        var row = 1;
        foreach (var (key, value, bold) in rows)
        {
            grid.Controls.Add(new Label { Text = key, AutoSize = true, ForeColor = Theme.Muted, Font = Theme.Ui(9.75f), Margin = new Padding(0, 3, 10, 3) }, 0, row);
            grid.Controls.Add(new Label { Text = value, AutoSize = true, ForeColor = Theme.Text, Font = bold ? Theme.Semibold(9.75f) : Theme.Ui(9.75f), Margin = new Padding(0, 3, 0, 3), MaximumSize = new Size(320, 0) }, 1, row);
            row++;
        }
        card.Controls.Add(grid);
        return card;
    }

    private static Control Table(string[] headers, int[] weights, IReadOnlyList<string[]> rows, string empty)
    {
        if (rows.Count == 0)
            return new Label { Text = empty, AutoSize = true, ForeColor = Theme.Muted, Font = Theme.Ui(9.75f) };
        var frame = new RoundedPanel { Padding = new Padding(1), Tag = "stretch", Margin = Padding.Empty };
        var list = new ListView
        {
            View = View.Details,
            FullRowSelect = true,
            HeaderStyle = ColumnHeaderStyle.Nonclickable,
            BorderStyle = BorderStyle.None,
            Dock = DockStyle.Fill,
            Font = Theme.Ui(9.75f),
            MultiSelect = false,
            Scrollable = true,
            Tag = weights,
        };
        foreach (var h in headers)
            list.Columns.Add(h);
        foreach (var r in rows)
            list.Items.Add(new ListViewItem(r));
        list.Resize += (_, _) => FitColumns(list);
        frame.Controls.Add(list);
        frame.Height = (rows.Count + 1) * 28 + 12;
        return frame;
    }

    private static void FitColumns(ListView list)
    {
        if (list.Tag is not int[] weights || list.Columns.Count != weights.Length)
            return;
        var total = weights.Sum();
        var width = list.ClientSize.Width - 2;
        for (var i = 0; i < weights.Length; i++)
            list.Columns[i].Width = Math.Max(40, width * weights[i] / total);
    }

    protected override void OnResize(EventArgs eventargs)
    {
        base.OnResize(eventargs);
        FitResult();
    }

    private void FitResult()
    {
        var width = _result.ClientSize.Width - _result.Padding.Horizontal - SystemInformation.VerticalScrollBarWidth - 4;
        if (width <= 0)
            return;
        foreach (Control c in _result.Controls)
        {
            if (Equals(c.Tag, "stretch"))
                c.Width = width;
            else if (Equals(c.Tag, "wrap") && c is Label l)
                l.MaximumSize = new Size(width, 0);

            if (c is RoundedPanel { Controls.Count: 1 } frame && frame.Controls[0] is ListView list && list.Items.Count > 0)
            {
                var rowHeight = list.GetItemRect(0).Height;
                var headerHeight = list.Items[0].Bounds.Top;
                frame.Height = headerHeight + rowHeight * list.Items.Count + frame.Padding.Vertical + 4;
            }
            else if (c is TableLayoutPanel cards && cards.ColumnCount == 2 && cards.RowCount == 1)
            {
                var needed = cards.Controls.OfType<RoundedPanel>()
                    .Select(card => card.Controls.OfType<TableLayoutPanel>().FirstOrDefault() is { } grid
                        ? grid.GetPreferredSize(new Size(card.ClientSize.Width - card.Padding.Horizontal, 0)).Height + card.Padding.Vertical + card.Margin.Vertical + 4
                        : 0)
                    .DefaultIfEmpty(0).Max();
                if (needed > 0)
                    cards.Height = needed;
            }
        }
    }

    private void ShowReport()
    {
        if (_report is null)
            return;
        using var dialog = new ReportDialog(CardReportWriter.ToText(_report, PzsDirectory.Default), CardReportWriter.ToJson(_report),
            $"eZdravie-karta-{_report.MachineName}-{DateTime.Now:yyyyMMdd-HHmm}");
        dialog.ShowDialog(FindForm());
    }

    private static string Describe(ProfessionalCertificate c) =>
        $"{c.HolderName}, {c.KindDisplay}, platný do {c.Certificate.NotAfter.ToString("d. M. yyyy", Sk)}";

    /// <summary>Ikona stavu (ok/warn/err) kreslená rovnako ako v zozname kontrol.</summary>
    private sealed class StatusIcon(string kind) : Control
    {
        protected override void OnPaint(PaintEventArgs e)
        {
            var k = DeviceDpi / 96f;
            var size = 20 * k;
            Theme.DrawStatusIcon(e.Graphics, new RectangleF(0, (Height - size) / 2, size, size), kind);
        }
    }

    /// <summary>Kresba karty nad čítačkou ako v prototype.</summary>
    private sealed class CardIllustration : Control
    {
        public CardIllustration()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Color.White;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var s = Math.Min(Width / 200f, Height / 150f);
            RectangleF R(float x, float y, float w, float h) => new(x * s, y * s, w * s, h * s);
            void FillRound(RectangleF r, float rad, Color fill, Color? stroke = null, float width = 1)
            {
                using var path = Theme.RoundRect(r, rad * s);
                using var b = new SolidBrush(fill);
                g.FillPath(b, path);
                if (stroke is { } st)
                {
                    using var p = new Pen(st, width * s);
                    g.DrawPath(p, path);
                }
            }
            FillRound(R(30, 92, 140, 44), 8, Color.FromArgb(0xE9, 0xED, 0xF1), Color.FromArgb(0x8A, 0x96, 0xA3));
            FillRound(R(50, 88, 100, 8), 2, Color.FromArgb(0x5F, 0x6B, 0x78));
            using (var led = new SolidBrush(Theme.OkIcon))
                g.FillEllipse(led, R(146, 110, 8, 8));
            FillRound(R(55, 14, 90, 80), 6, Color.White, Theme.Blue, 2);
            FillRound(R(68, 56, 20, 16), 2, Color.FromArgb(0xD8, 0xB4, 0x4A));
            using (var p = new Pen(Color.FromArgb(0x9F, 0xB7, 0xD1), 4 * s) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                g.DrawLine(p, 68 * s, 28 * s, 118 * s, 28 * s);
                g.DrawLine(p, 68 * s, 38 * s, 102 * s, 38 * s);
            }
            using (var p = new Pen(Theme.Blue, 2 * s))
            {
                g.DrawLine(p, 100 * s, 2 * s, 100 * s, 10 * s);
                g.DrawLines(p, [new PointF(94 * s, 6 * s), new PointF(100 * s, 12 * s), new PointF(106 * s, 6 * s)]);
            }
        }
    }
}
