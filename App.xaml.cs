using System;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using SD = System.Drawing;
using WF = System.Windows.Forms;

namespace PencereCarki;

/// <summary>
/// Uygulama yalnızca açıkken çalışır: Alt+Tab'i yakalar, sistem tepsisinde durur.
/// Tepsiden "Çıkış" dendiğinde kanca kalkar ve Windows'un normal Alt+Tab'i geri gelir.
/// </summary>
public partial class App : Application
{
    private Mutex? _mutex;
    private KeyboardHook? _hook;
    private WF.NotifyIcon? _tray;
    private WheelWindow? _wheel;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _mutex = new Mutex(true, "PencereCarki_TekKopya", out bool firstInstance);
        if (!firstInstance && Array.IndexOf(e.Args, RestartArg) >= 0)
        {
            // Yönetici olarak yeniden başlatıldık: eski kopyanın kapanmasını bekle.
            try { firstInstance = _mutex.WaitOne(5000); }
            catch (AbandonedMutexException) { firstInstance = true; }
        }
        if (!firstInstance)
        {
            MessageBox.Show("Pencere Çarkı zaten çalışıyor (sistem tepsisine bak).", "Pencere Çarkı");
            Shutdown();
            return;
        }

        _wheel = new WheelWindow();

        try
        {
            _hook = new KeyboardHook();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Pencere Çarkı", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown();
            return;
        }

        // Kanca içinde uzun iş yapılmaz (Windows zaman aşımına düşürür); işi kuyruğa at.
        _hook.AltTab += back => Dispatcher.BeginInvoke(DispatcherPriority.Send, () => _wheel?.OnAltTab(back));
        _hook.Escape += () => Dispatcher.BeginInvoke(DispatcherPriority.Send, () => _wheel?.Cancel());
        _hook.IsWheelOpen = () => _wheel?.IsOpen == true;

        CreateTray();

        // İlk Alt+Tab'in de hızlı açılması için çarkı boşta iken önceden hazırla.
        Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => _wheel?.Warmup()));
    }

    private void CreateTray()
    {
        var menu = new WF.ContextMenuStrip();
        menu.Items.Add("Çarkı aç", null, (_, _) => _wheel?.Open(holdMode: false));
        if (!IsElevated)
            menu.Items.Add("Yönetici olarak yeniden başlat (oyunlarda da çalışsın)", null, (_, _) => RestartElevated());
        menu.Items.Add(new WF.ToolStripSeparator());
        menu.Items.Add("Çıkış (normal Alt+Tab'e dön)", null, (_, _) => Shutdown());

        _tray = new WF.NotifyIcon
        {
            Icon = MakeTrayIcon(),
            Text = IsElevated ? "Pencere Çarkı (Alt+Tab) · yönetici" : "Pencere Çarkı (Alt+Tab)",
            ContextMenuStrip = menu,
            Visible = true
        };
        _tray.DoubleClick += (_, _) => _wheel?.Open(holdMode: false);
        _tray.ShowBalloonTip(3000, "Pencere Çarkı çalışıyor",
            "Alt+Tab artık çarkı açar. Alt'ı basılı tut, fareyle ya da Tab'le seç, bırak.", WF.ToolTipIcon.None);
    }

    private const string RestartArg = "--yeniden";

    private static bool IsElevated
    {
        get
        {
            using var id = System.Security.Principal.WindowsIdentity.GetCurrent();
            return new System.Security.Principal.WindowsPrincipal(id)
                .IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
        }
    }

    /// <summary>
    /// Yönetici olarak çalışan bir oyun ya da program öndeyken Windows, normal yetkili bir
    /// uygulamanın tuşları yakalamasına izin vermez (UIPI). Çarkı yönetici olarak başlatmak bunu çözer.
    /// </summary>
    private void RestartElevated()
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = Environment.ProcessPath!,
                Arguments = RestartArg,
                UseShellExecute = true,
                Verb = "runas"
            });
            Shutdown();
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // Kullanıcı UAC sorusunda "Hayır" dedi: olduğu gibi çalışmaya devam.
        }
    }

    /// <summary>Tepsi simgesini kodla çizer: küçük neon bir çark.</summary>
    private static SD.Icon MakeTrayIcon()
    {
        using var bmp = new SD.Bitmap(32, 32);
        using (var g = SD.Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SD.Drawing2D.SmoothingMode.AntiAlias;
            g.Clear(SD.Color.Transparent);
            using var dim = new SD.Pen(SD.Color.FromArgb(255, 40, 60, 80), 7);
            using var lit = new SD.Pen(SD.Color.FromArgb(255, 0, 229, 255), 7);
            for (int i = 0; i < 6; i++)
                g.DrawArc(i == 0 ? lit : dim, 5, 5, 22, 22, -120 + i * 60 + 4, 52);
            using var hub = new SD.SolidBrush(SD.Color.FromArgb(255, 124, 77, 255));
            g.FillEllipse(hub, 13, 13, 6, 6);
        }
        return SD.Icon.FromHandle(bmp.GetHicon());
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _hook?.Dispose();
        if (_tray != null)
        {
            _tray.Visible = false;
            _tray.Dispose();
        }
        _mutex?.Dispose();
        base.OnExit(e);
    }
}
