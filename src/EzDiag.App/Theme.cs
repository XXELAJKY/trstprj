using System.Reflection;

namespace EzDiag.App;

/// <summary>Farby a prvky vzhľadu podľa loga eZdravie.</summary>
internal static class Theme
{
    public static readonly Color Blue = Color.FromArgb(0, 82, 147);
    public static readonly Color BlueDark = Color.FromArgb(0, 62, 112);
    public static readonly Color BlueLight = Color.FromArgb(232, 240, 248);
    public static readonly Color Red = Color.FromArgb(198, 12, 48);
    public static readonly Color Background = Color.FromArgb(246, 248, 251);
    public static readonly Color Border = Color.FromArgb(218, 225, 234);
    public static readonly Color Text = Color.FromArgb(28, 36, 48);
    public static readonly Color Muted = Color.FromArgb(92, 104, 120);

    public static Font Ui(float size = 9.5f, FontStyle style = FontStyle.Regular) => new("Segoe UI", size, style);

    public static Icon? AppIcon => Load(s => new Icon(s), "EzDiag.App.app.ico");
    public static Image? Logo => Load(Image.FromStream, "EzDiag.App.logo.png");

    private static T? Load<T>(Func<Stream, T> factory, string name) where T : class
    {
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
        if (s is null) return null;
        var ms = new MemoryStream();
        s.CopyTo(ms);
        ms.Position = 0;
        return factory(ms);
    }

    /// <summary>Hlavné (modré) tlačidlo.</summary>
    public static Button Primary(string text) => Style(new Button { Text = text }, Blue, Color.White, BlueDark);

    /// <summary>Vedľajšie (biele s rámikom) tlačidlo.</summary>
    public static Button Secondary(string text) => Style(new Button { Text = text }, Color.White, Blue, BlueLight);

    private static Button Style(Button b, Color back, Color fore, Color hover)
    {
        b.FlatStyle = FlatStyle.Flat;
        b.BackColor = back;
        b.ForeColor = fore;
        b.FlatAppearance.BorderColor = back == Color.White ? Border : back;
        b.FlatAppearance.MouseOverBackColor = hover;
        b.FlatAppearance.MouseDownBackColor = hover;
        b.Font = Ui(9.5f, back == Color.White ? FontStyle.Regular : FontStyle.Bold);
        b.AutoSize = true;
        b.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        b.Padding = new Padding(10, 4, 10, 4);
        b.Margin = new Padding(0, 0, 8, 0);
        b.Cursor = Cursors.Hand;
        b.UseVisualStyleBackColor = false;
        return b;
    }
}
