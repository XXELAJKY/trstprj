using System.Drawing.Drawing2D;
using System.Reflection;

namespace EzDiag.App;

/// <summary>Farby, písma a vlastné ovládacie prvky podľa schváleného prototypu (Windows 11 vzhľad, farby loga eZdravie).</summary>
internal static class Theme
{
    public static readonly Color Blue = Color.FromArgb(0x00, 0x52, 0x93);
    public static readonly Color BlueDark = Color.FromArgb(0x00, 0x3A, 0x6B);
    public static readonly Color BlueSoft = Color.FromArgb(0xE6, 0xEE, 0xF6);
    public static readonly Color BlueSoftText = Color.FromArgb(0x00, 0x3F, 0x73);
    public static readonly Color Red = Color.FromArgb(0xC6, 0x0C, 0x30);
    public static readonly Color Window = Color.FromArgb(0xF4, 0xF6, 0xF9);
    public static readonly Color Card = Color.FromArgb(0xDD, 0xE3, 0xEA);
    public static readonly Color Border = Color.FromArgb(0xE0, 0xE0, 0xE0);
    public static readonly Color Divider = Color.FromArgb(0xEC, 0xEC, 0xEC);
    public static readonly Color Panel = Color.FromArgb(0xFA, 0xFA, 0xFA);
    public static readonly Color StatusBar = Color.FromArgb(0xF3, 0xF3, 0xF3);
    public static readonly Color Text = Color.FromArgb(0x1B, 0x1B, 0x1B);
    public static readonly Color TextBody = Color.FromArgb(0x4A, 0x4A, 0x4A);
    public static readonly Color Muted = Color.FromArgb(0x5D, 0x5D, 0x5D);
    public static readonly Color ButtonBorder = Color.FromArgb(0xC5, 0xC5, 0xC5);

    public static readonly Color OkIcon = Color.FromArgb(0x0F, 0x7B, 0x0F);
    public static readonly Color WarnIcon = Color.FromArgb(0xC2, 0x7A, 0x00);
    public static readonly Color ErrIcon = Color.FromArgb(0xC4, 0x2B, 0x1C);

    public static readonly (Color Back, Color Fore) OkBadge = (Color.FromArgb(0xDF, 0xF6, 0xDD), Color.FromArgb(0x0E, 0x5C, 0x0E));
    public static readonly (Color Back, Color Fore) WarnBadge = (Color.FromArgb(0xFF, 0xF4, 0xCE), Color.FromArgb(0x6B, 0x43, 0x00));
    public static readonly (Color Back, Color Fore) ErrBadge = (Color.FromArgb(0xFD, 0xE7, 0xE9), Color.FromArgb(0xA4, 0x26, 0x2C));
    public static readonly (Color Back, Color Fore) InfoBadge = (BlueSoft, BlueSoftText);
    public static readonly (Color Back, Color Fore) GrayBadge = (Color.FromArgb(0xEC, 0xEC, 0xEC), TextBody);

    private static readonly string Family = PickFamily();

    private static string PickFamily()
    {
        using var probe = new Font("Segoe UI Variable Text", 9f);
        return probe.Name == "Segoe UI Variable Text" ? "Segoe UI Variable Text" : "Segoe UI";
    }

    public static Font Ui(float size, FontStyle style = FontStyle.Regular) => new(Family, size, style);

    /// <summary>Polotučné písmo (Segoe UI Semibold), ak je k dispozícii.</summary>
    public static Font Semibold(float size)
    {
        var f = new Font("Segoe UI Semibold", size);
        if (f.Name == "Segoe UI Semibold")
            return f;
        f.Dispose();
        return Ui(size, FontStyle.Bold);
    }

    public static Icon? AppIcon => Load(s => new Icon(s), "EzDiag.App.app.ico");
    public static Image? Logo => Load(Image.FromStream, "EzDiag.App.logo.png");
    public static Image? BuyMeACoffeeQr => Load(Image.FromStream, "EzDiag.App.qr-buymeacoffee.png");

    private static T? Load<T>(Func<Stream, T> factory, string name) where T : class
    {
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
        if (s is null) return null;
        var ms = new MemoryStream();
        s.CopyTo(ms);
        ms.Position = 0;
        return factory(ms);
    }

    public static GraphicsPath RoundRect(RectangleF r, float radius)
    {
        var path = new GraphicsPath();
        var d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        if (d <= 0.5f)
        {
            path.AddRectangle(r);
            return path;
        }
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static void FillPill(Graphics g, RectangleF r, Color back)
    {
        using var path = RoundRect(r, r.Height / 2);
        using var b = new SolidBrush(back);
        g.FillPath(b, path);
    }

    /// <summary>Ikona stavu ako v prototype: zelený krúžok s fajkou, oranžový trojuholník, červený krúžok s krížikom, prerušovaný krúžok.</summary>
    public static void DrawStatusIcon(Graphics g, RectangleF r, string kind)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var s = r.Width / 18f;
        PointF P(float x, float y) => new(r.X + x * s, r.Y + y * s);
        switch (kind)
        {
            case "ok":
            {
                using var b = new SolidBrush(OkIcon);
                g.FillEllipse(b, r.X + s, r.Y + s, 16 * s, 16 * s);
                using var p = new Pen(Color.White, 1.8f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
                g.DrawLines(p, [P(5, 9.2f), P(7.6f, 11.8f), P(13, 6.4f)]);
                break;
            }
            case "warn":
            {
                using var b = new SolidBrush(WarnIcon);
                g.FillPolygon(b, [P(9, 1.5f), P(17, 16), P(1, 16)]);
                using var p = new Pen(Color.White, 1.8f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                g.DrawLine(p, P(9, 6.5f), P(9, 10.5f));
                g.DrawLine(p, P(9, 12.8f), P(9, 13.1f));
                break;
            }
            case "err":
            {
                using var b = new SolidBrush(ErrIcon);
                g.FillEllipse(b, r.X + s, r.Y + s, 16 * s, 16 * s);
                using var p = new Pen(Color.White, 1.8f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                g.DrawLine(p, P(6, 6), P(12, 12));
                g.DrawLine(p, P(12, 6), P(6, 12));
                break;
            }
            case "info":
            {
                using var b = new SolidBrush(Blue);
                g.FillEllipse(b, r.X + s, r.Y + s, 16 * s, 16 * s);
                using var p = new Pen(Color.White, 1.8f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                g.DrawLine(p, P(9, 8), P(9, 13));
                g.DrawLine(p, P(9, 5.2f), P(9, 5.4f));
                break;
            }
            case "running":
            {
                using var bg = new Pen(Color.FromArgb(0xD0, 0xD0, 0xD0), 2 * s);
                g.DrawEllipse(bg, r.X + 2 * s, r.Y + 2 * s, 14 * s, 14 * s);
                using var fg = new Pen(Blue, 2 * s);
                g.DrawArc(fg, r.X + 2 * s, r.Y + 2 * s, 14 * s, 14 * s, -90, 90);
                break;
            }
            default:
            {
                using var p = new Pen(Color.FromArgb(0xB5, 0xB5, 0xB5), 1.5f * s) { DashPattern = [2f, 2f] };
                g.DrawEllipse(p, r.X + 2 * s, r.Y + 2 * s, 14 * s, 14 * s);
                break;
            }
        }
    }
}

/// <summary>Panel s okrúhlenými rohmi a tenkým rámikom (karta, zoznam, detail).</summary>
internal sealed class RoundedPanel : Panel
{
    public Color BorderColor { get; set; } = Theme.Border;
    public int Radius { get; set; } = 6;
    public Color Fill { get; set; } = Color.White;

    public RoundedPanel()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        SetStyle(ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Padding = new Padding(1);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        base.OnPaintBackground(e);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        using var path = Theme.RoundRect(r, Radius * DeviceDpi / 96f);
        using var b = new SolidBrush(Fill);
        e.Graphics.FillPath(b, path);
        using var p = new Pen(BorderColor);
        e.Graphics.DrawPath(p, path);
    }
}

/// <summary>Malý zaoblený štítok (OK, Chyba, TEST, počty).</summary>
internal sealed class Pill : Control
{
    public Color Fill { get; set; } = Theme.GrayBadge.Back;
    public bool Rounded { get; set; } = true;
    public float LetterSpacing { get; set; }

    public Pill()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor | ControlStyles.ResizeRedraw, true);
        BackColor = Color.Transparent;
        Font = Theme.Ui(9f);
        TabStop = false;
    }

    public void Set(string text, (Color Back, Color Fore) colors)
    {
        Text = text;
        Fill = colors.Back;
        ForeColor = colors.Fore;
        Size = GetPreferredSize(Size.Empty);
        Invalidate();
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        var t = TextRenderer.MeasureText(DisplayText, Font, Size.Empty, TextFormatFlags.NoPadding);
        var k = DeviceDpi / 96f;
        return new Size(t.Width + (int)(18 * k), t.Height + (int)(6 * k));
    }

    private string DisplayText => LetterSpacing > 0 ? string.Join("\u200A", Text.ToCharArray()) : Text;

    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);
        Size = GetPreferredSize(Size.Empty);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new RectangleF(0, 0, Width - 1, Height - 1);
        using (var path = Theme.RoundRect(r, Rounded ? r.Height / 2 : 4 * DeviceDpi / 96f))
        using (var b = new SolidBrush(Fill))
            e.Graphics.FillPath(b, path);
        TextRenderer.DrawText(e.Graphics, DisplayText, Font, ClientRectangle, ForeColor,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
    }
}

/// <summary>Tlačidlo vo vzhľade Windows 11 / prototypu: modré hlavné alebo biele s rámikom.</summary>
internal sealed class FlatButton : Button
{
    public FlatButton(string text, bool primary)
    {
        Text = text;
        FlatStyle = FlatStyle.Flat;
        UseVisualStyleBackColor = false;
        BackColor = primary ? Theme.Blue : Color.White;
        ForeColor = primary ? Color.White : Theme.Text;
        FlatAppearance.BorderColor = primary ? Theme.Blue : Theme.ButtonBorder;
        FlatAppearance.MouseOverBackColor = primary ? Theme.BlueDark : Color.FromArgb(0xF5, 0xF5, 0xF5);
        FlatAppearance.MouseDownBackColor = primary ? Theme.BlueDark : Color.FromArgb(0xEB, 0xEB, 0xEB);
        Font = Theme.Ui(10.5f);
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        MinimumSize = new Size(0, 36);
        Padding = new Padding(12, 0, 12, 0);
        Cursor = Cursors.Hand;
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        Cursor = Enabled ? Cursors.Hand : Cursors.Default;
    }
}

/// <summary>Položka navigácie vľavo: aktívna má svetlomodré pozadie a červený pruh vľavo.</summary>
internal sealed class NavItem : Control
{
    private bool _active;
    private bool _hover;
    public string IconKind { get; init; } = "pc";

    public bool Active
    {
        get => _active;
        set { _active = value; Invalidate(); }
    }

    public NavItem(string text)
    {
        Text = text;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        Font = Theme.Ui(10.5f);
        Height = 40;
        Cursor = Cursors.Hand;
        TabStop = true;
        AccessibleRole = AccessibleRole.PushButton;
        AccessibleName = text;
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Enter or Keys.Space)
            OnClick(EventArgs.Empty);
        base.OnKeyDown(e);
    }

    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var k = DeviceDpi / 96f;
        g.Clear(Parent?.BackColor ?? Theme.Window);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new RectangleF(0, 0, Width - 1, Height - 1);
        if (_active || _hover)
        {
            using var path = Theme.RoundRect(r, 4 * k);
            using var b = new SolidBrush(_active ? Theme.BlueSoft : Color.FromArgb(0xEA, 0xEE, 0xF3));
            g.FillPath(b, path);
        }
        if (_active)
        {
            using var red = new SolidBrush(Theme.Red);
            g.FillRectangle(red, 0, 0, 3 * k, Height);
        }
        if (Focused)
        {
            using var p = new Pen(Theme.Blue, 2 * k);
            using var path = Theme.RoundRect(new RectangleF(1, 1, Width - 3, Height - 3), 4 * k);
            g.DrawPath(p, path);
        }

        // ikona
        var ir = new RectangleF(12 * k, (Height - 18 * k) / 2, 18 * k, 18 * k);
        using (var pen = new Pen(Theme.Text, 1.4f * k))
        {
            float s = k;
            if (IconKind == "card")
            {
                g.DrawRectangle(pen, ir.X + 2 * s, ir.Y + 4 * s, 14 * s, 10 * s);
                g.DrawRectangle(pen, ir.X + 4.5f * s, ir.Y + 7 * s, 3.5f * s, 3 * s);
                g.DrawLine(pen, ir.X + 10 * s, ir.Y + 8 * s, ir.X + 14 * s, ir.Y + 8 * s);
                g.DrawLine(pen, ir.X + 10 * s, ir.Y + 10.5f * s, ir.X + 13 * s, ir.Y + 10.5f * s);
            }
            else
            {
                g.DrawRectangle(pen, ir.X + 2 * s, ir.Y + 3 * s, 14 * s, 10 * s);
                g.DrawLine(pen, ir.X + 6 * s, ir.Y + 16 * s, ir.X + 12 * s, ir.Y + 16 * s);
                g.DrawLine(pen, ir.X + 9 * s, ir.Y + 13 * s, ir.X + 9 * s, ir.Y + 16 * s);
                g.DrawLines(pen, [new PointF(ir.X + 6 * s, ir.Y + 8 * s), new PointF(ir.X + 8 * s, ir.Y + 10 * s), new PointF(ir.X + 12 * s, ir.Y + 6 * s)]);
            }
        }

        using var font = _active ? Theme.Semibold(10.5f) : null;
        var tr = new Rectangle((int)(40 * k), 0, Width - (int)(44 * k), Height);
        TextRenderer.DrawText(g, Text, font ?? Font, tr, Theme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
    }
}

/// <summary>Tenký 4 px priebeh ako v prototype.</summary>
internal sealed class ThinProgress : Control
{
    private float _value;

    public float Value
    {
        get => _value;
        set { _value = Math.Clamp(value, 0f, 1f); Invalidate(); }
    }

    public ThinProgress()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Height = 4;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(Color.FromArgb(0xE5, 0xE5, 0xE5));
        using var b = new SolidBrush(Theme.Blue);
        e.Graphics.FillRectangle(b, 0, 0, Width * _value, Height);
    }
}
