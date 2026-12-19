using System.Drawing.Imaging;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using EzDiag.Core.Card;
using EzDiag.Core.Checks;
using EzDiag.Core.Environments;
using EzDiag.Core.Nzis;

namespace EzDiag.Screenshots;

/// <summary>
/// Screenshoty do návodu. Kontrola inštalácie beží naozaj (na počítači, kde sa nástroj spustí).
/// Kroky karty ePZP (PIN, overovanie, výsledok) sa bez fyzickej karty zobrazia s ukážkovými údajmi
/// (fiktívna MUDr. Jana Ukážková z testov) cez interné metódy okna; nič sa neposiela do NZIS.
/// </summary>
internal static class Program
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    private static string _out = "";

    [STAThread]
    private static int Main(string[] args)
    {
        _out = Path.GetFullPath(args.Length > 0 ? args[0] : "screenshots");
        Directory.CreateDirectory(_out);
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.SetDefaultFont(new Font("Segoe UI", 9f));

        try
        {
            Run(args.Length > 1 ? args[1] : null);
            return 0;
        }
        catch (Exception ex)
        {
            File.WriteAllText(Path.Combine(_out, "error.txt"), ex.ToString());
            Console.Error.WriteLine(ex);
            return 1;
        }
    }

    private static void Run(string? mode)
    {
        var asm = Assembly.Load("eZdravieDiagnostika");
        var mainType = asm.GetType("EzDiag.App.MainForm", throwOnError: true)!;
        var form = (Form)Activator.CreateInstance(mainType, Any, null, [EnvironmentProfile.Prod], null)!;
        form.StartPosition = FormStartPosition.Manual;
        form.Location = new Point(40, 40);
        form.Show();
        form.Activate();
        Pump(1500);

        // 1. kontrola inštalácie (spustí sa sama po zobrazení okna)
        WaitUntil(() => Get(form, "_cts") is null && (bool)Get(form, "_ranOnce")!, TimeSpan.FromMinutes(4));
        Pump(1000);
        if (mode == "certs-ok")
        {
            // druhý beh po nainštalovaní certifikátov NCZI: certifikáty sú zelené, vybraný koreňový
            var lb = (ListBox)Get(form, "_list")!;
            for (var i = 0; i < lb.Items.Count; i++)
                if (lb.Items[i] is ICheck) { lb.SelectedIndex = i; break; }
            lb.TopIndex = 0;
            Pump(600);
            Capture(form, "08-certifikaty-ok");
            form.Close();
            return;
        }
        Capture(form, "01-kontrola-instalacie");

        // 2. detail kontroly s tlačidlom opravy
        var results = (Dictionary<string, CheckResult>)Get(form, "_results")!;
        var list = (ListBox)Get(form, "_list")!;
        var fixable = results.Values.FirstOrDefault(r => r.Fix is not null && r.Status != CheckStatus.Ok && r.Category == CheckCategory.Certificates)
            ?? results.Values.FirstOrDefault(r => r.Fix is not null && r.Status != CheckStatus.Ok);
        if (fixable is not null)
        {
            for (var i = 0; i < list.Items.Count; i++)
                if (list.Items[i] is ICheck c && c.Id == fixable.Id)
                    list.SelectedIndex = i;
            Pump(600);
            Capture(form, "02-detail-oprava");
        }

        // 3. export reportu
        var report = Call(form, "CurrentReport")!;
        var dialog = (Form)Activator.CreateInstance(asm.GetType("EzDiag.App.ReportDialog", true)!, Any, null, [report], null)!;
        dialog.StartPosition = FormStartPosition.Manual;
        dialog.Location = new Point(form.Left + 120, form.Top + 90);
        dialog.Show(form);
        Pump(1000);
        Capture(dialog, "03-report");
        dialog.Close();
        Pump(300);

        // 4. kontrola karty: vloženie karty (skutočný stav čítačky)
        Call(form, "SelectPage", false);
        Pump(2500);
        Capture(form, "04-karta-vlozenie");

        // 5. PIN s ukážkovou kartou
        var page = Get(form, "_cardPage")!;
        using var rsa = RSA.Create(2048);
        var req = new CertificateRequest("CN=MUDr. Jana Ukážková, SERIALNUMBER=12345678901, C=SK", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var cert = req.CreateSelfSigned(new DateTimeOffset(2025, 3, 1, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2030, 2, 28, 0, 0, 0, TimeSpan.Zero));
        var card = new ProfessionalCertificate(cert, ProfessionalKind.Health, "12345678901");
        ((System.Windows.Forms.Timer)Get(page, "_poll")!).Stop();
        Set(page, "_cardWasAbsent", true);
        Call(page, "SetInsert", "Karta rozpoznaná v čítačke Identiv uTrust 2700 R.", null, new List<ProfessionalCertificate> { card });
        ((TextBox)Get(page, "_pin")!).Text = "1234";
        Pump(800);
        Capture(form, "05-pin");

        // 6. overovanie
        var stepType = asm.GetType("EzDiag.App.CardPage+Step", true)!;
        Call(page, "ShowStep", Enum.Parse(stepType, "Reading"));
        Call(page, "UpdateReading", (int?)1);
        Pump(500);
        Capture(form, "06-overovanie");

        // 7. výsledok (ukážková odpoveď DajZPr_v1)
        var profile = WorkerProfile.Parse(Ehtalk.ParseResponse(SampleData.DajZPrResponse).Data!);
        var outcome = new CardCheckOutcome(profile, "12345678901", null!, []);
        Call(page, "ShowResult", card, EnvironmentProfile.Prod, outcome);
        Pump(1000);
        Capture(form, "07-vysledok");

        form.Close();
    }

    // ---------- pomocné ----------

    private static object? Get(object target, string field) => Field(target, field).GetValue(target);
    private static void Set(object target, string field, object? value) => Field(target, field).SetValue(target, value);

    private static FieldInfo Field(object target, string name) =>
        target.GetType().GetField(name, Any) ?? throw new MissingFieldException(target.GetType().Name, name);

    private static object? Call(object target, string method, params object?[] args)
    {
        var m = target.GetType().GetMethods(Any).Single(x => x.Name == method && x.GetParameters().Length == args.Length);
        return m.Invoke(target, args);
    }

    private static void Pump(int ms)
    {
        var until = DateTime.UtcNow.AddMilliseconds(ms);
        while (DateTime.UtcNow < until)
        {
            Application.DoEvents();
            Thread.Sleep(15);
        }
    }

    private static void WaitUntil(Func<bool> condition, TimeSpan timeout)
    {
        var until = DateTime.UtcNow + timeout;
        while (!condition())
        {
            if (DateTime.UtcNow > until)
                throw new TimeoutException("Kontroly neskončili včas.");
            Pump(200);
        }
    }

    private static void Capture(Form form, string name)
    {
        form.Activate();
        form.Refresh();
        Pump(200);
        var path = Path.Combine(_out, name + ".png");

        // celé okno aj s titulkom (DWM), orezané na viditeľný rám
        GetWindowRect(form.Handle, out var wr);
        using var full = new Bitmap(wr.Right - wr.Left, wr.Bottom - wr.Top, PixelFormat.Format32bppArgb);
        bool ok;
        using (var g = Graphics.FromImage(full))
        {
            var hdc = g.GetHdc();
            ok = PrintWindow(form.Handle, hdc, 2 /* PW_RENDERFULLCONTENT */);
            g.ReleaseHdc(hdc);
        }
        if (ok && !IsBlank(full))
        {
            var crop = new Rectangle(0, 0, full.Width, full.Height);
            if (DwmGetWindowAttribute(form.Handle, 9 /* DWMWA_EXTENDED_FRAME_BOUNDS */, out var fr, Marshal.SizeOf<RECT>()) == 0)
                crop = Rectangle.Intersect(crop, new Rectangle(fr.Left - wr.Left, fr.Top - wr.Top, fr.Right - fr.Left, fr.Bottom - fr.Top));
            using var cut = full.Clone(crop, PixelFormat.Format32bppArgb);
            cut.Save(path, ImageFormat.Png);
            Console.WriteLine($"{name}: PrintWindow {cut.Width}x{cut.Height}");
            return;
        }

        // záloha: len obsah okna
        using var client = new Bitmap(form.ClientSize.Width, form.ClientSize.Height);
        form.DrawToBitmap(client, new Rectangle(Point.Empty, form.ClientSize));
        client.Save(path, ImageFormat.Png);
        Console.WriteLine($"{name}: DrawToBitmap {client.Width}x{client.Height}");
    }

    private static bool IsBlank(Bitmap b)
    {
        var first = b.GetPixel(b.Width / 2, b.Height / 2);
        for (var y = 10; y < b.Height; y += 37)
            for (var x = 10; x < b.Width; x += 41)
                if (b.GetPixel(x, y) != first)
                    return false;
        return true;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")] private static extern bool PrintWindow(IntPtr hWnd, IntPtr hdc, uint flags);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hWnd, int attribute, out RECT value, int size);
}
