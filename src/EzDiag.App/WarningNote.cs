using System.Drawing.Drawing2D;

namespace EzDiag.App;

/// <summary>Svetločervený pásik s výstražnou ikonou; prvé slovo textu je tučné („Upozornenie:“). Výšku si nastaví podľa zalomenia textu.</summary>
internal sealed class WarningNote : Control
{
    private const int PadX = 10, PadY = 8, IconSize = 16, IconGap = 8, Radius = 6;

    public WarningNote(string lead, string text)
    {
        Lead = lead;
        Text = text;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor | ControlStyles.ResizeRedraw, true);
        BackColor = Color.Transparent;
        ForeColor = Theme.ErrBadge.Fore;
        Font = Theme.Ui(8.75f);
        TabStop = false;
    }

    public string Lead { get; }

    private float DpiScale => DeviceDpi / 96f;

    private Font BoldFont => _bold ??= new Font(Font, FontStyle.Bold);
    private Font? _bold;

    protected override void OnFontChanged(EventArgs e)
    {
        _bold?.Dispose();
        _bold = null;
        base.OnFontChanged(e);
        UpdateHeight();
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        UpdateHeight();
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        UpdateHeight();
    }

    private void UpdateHeight()
    {
        if (Width <= 0)
            return;
        var lines = LayoutWords(null, out var lineHeight);
        var h = (int)Math.Ceiling(2 * PadY * DpiScale + Math.Max(lines * lineHeight, IconSize * DpiScale));
        if (Height != h)
            Height = h;
    }

    /// <summary>Rozloží slová do riadkov; s grafikou ich aj vykreslí. Vráti počet riadkov.</summary>
    private int LayoutWords(Graphics? g, out int lineHeight)
    {
        const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
        var s = DpiScale;
        var left = (int)((PadX + IconSize + IconGap) * s);
        var right = Width - (int)(PadX * s);
        var top = (int)(PadY * s);
        lineHeight = Math.Max(TextRenderer.MeasureText("Ag", Font, Size.Empty, flags).Height, TextRenderer.MeasureText("Ag", BoldFont, Size.Empty, flags).Height) + (int)(2 * s);
        var space = TextRenderer.MeasureText("a a", Font, Size.Empty, flags).Width - TextRenderer.MeasureText("aa", Font, Size.Empty, flags).Width;

        var words = new List<(string Word, Font Font)>();
        words.AddRange(Lead.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => (w, BoldFont)));
        words.AddRange(Text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => (w, Font)));

        int x = left, line = 0;
        foreach (var (word, font) in words)
        {
            var w = TextRenderer.MeasureText(word, font, Size.Empty, flags).Width;
            if (x > left && x + w > right)
            {
                line++;
                x = left;
            }
            if (g is not null)
                TextRenderer.DrawText(g, word, font, new Point(x, top + line * lineHeight), ForeColor, flags);
            x += w + space;
        }
        return line + 1;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var s = DpiScale;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var path = Theme.RoundRect(new RectangleF(0, 0, Width - 1, Height - 1), Radius * s))
        using (var b = new SolidBrush(Theme.ErrBadge.Back))
            g.FillPath(b, path);

        // výstražný trojuholník s výkričníkom (obrys)
        var ix = PadX * s;
        var iy = (PadY + 1) * s;
        var k = IconSize * s / 24f;
        PointF P(float x, float y) => new(ix + x * k, iy + y * k);
        using (var pen = new Pen(ForeColor, 2f * k) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            g.DrawPolygon(pen, [P(12, 3), P(22, 20), P(2, 20)]);
            g.DrawLine(pen, P(12, 10), P(12, 14));
            g.DrawLine(pen, P(12, 17), P(12, 17.2f));
        }

        g.SmoothingMode = SmoothingMode.None;
        LayoutWords(g, out _);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _bold?.Dispose();
        base.Dispose(disposing);
    }
}
