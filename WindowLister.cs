using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PencereCarki;

public sealed class WinInfo
{
    public IntPtr Handle;
    public string Title = "";
    public string App = "";
    public ImageSource? Icon;
}

/// <summary>Görev çubuğunda görünen açık pencereleri en son kullanılandan başlayarak listeler.</summary>
internal static class WindowLister
{
    private static readonly Dictionary<string, (string name, ImageSource? icon)> ExeCache = new(StringComparer.OrdinalIgnoreCase);

    public static List<WinInfo> List(IntPtr exclude)
    {
        var result = new List<WinInfo>();
        var shell = Native.GetShellWindow();

        Native.EnumWindows((h, _) =>
        {
            if (h == exclude || h == shell || !Native.IsWindowVisible(h)) return true;

            int len = Native.GetWindowTextLength(h);
            if (len == 0) return true;

            long ex = Native.GetWindowLongPtr(h, Native.GWL_EXSTYLE).ToInt64();
            bool appWindow = (ex & Native.WS_EX_APPWINDOW) != 0;
            if (!appWindow)
            {
                if ((ex & Native.WS_EX_TOOLWINDOW) != 0) return true;
                if ((ex & Native.WS_EX_NOACTIVATE) != 0) return true;
                if (Native.GetWindow(h, Native.GW_OWNER) != IntPtr.Zero) return true;
            }

            // Başka sanal masaüstündeki ya da gizlenmiş (cloaked) pencereler.
            if (Native.DwmGetWindowAttribute(h, Native.DWMWA_CLOAKED, out int cloaked, 4) == 0 && cloaked != 0)
                return true;

            var sb = new StringBuilder(len + 1);
            Native.GetWindowText(h, sb, sb.Capacity);
            var info = new WinInfo { Handle = h, Title = sb.ToString() };

            Native.GetWindowThreadProcessId(h, out uint pid);
            string? path = ProcessPath(pid);
            bool uwpFrame = path != null && path.EndsWith("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase);

            if (path != null && !uwpFrame)
            {
                if (!ExeCache.TryGetValue(path, out var cached))
                {
                    cached = (AppName(path), ExeIcon(path));
                    ExeCache[path] = cached;
                }
                info.App = cached.name;
                // Açıklaması olmayan exe'ler (ör. yeni Paint: "mspaint.exe") için başlığın son kısmını kullan.
                if (info.App.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    int dash = info.Title.LastIndexOf(" - ", StringComparison.Ordinal);
                    info.App = dash >= 0 ? info.Title[(dash + 3)..] : Path.GetFileNameWithoutExtension(info.App);
                }
                info.Icon = cached.icon;
            }
            else
            {
                info.App = info.Title;
            }

            info.Icon ??= WindowIcon(h);
            result.Add(info);
            return true;
        }, IntPtr.Zero);

        return result;
    }

    public static void Activate(IntPtr h)
    {
        if (!Native.IsWindow(h)) return;
        Native.ForceForeground(h, allowAltTrick: true);
    }

    private static string? ProcessPath(uint pid)
    {
        var hp = Native.OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, pid);
        if (hp == IntPtr.Zero) return null;
        try
        {
            var sb = new StringBuilder(1024);
            int size = sb.Capacity;
            return Native.QueryFullProcessImageName(hp, 0, sb, ref size) ? sb.ToString() : null;
        }
        finally { Native.CloseHandle(hp); }
    }

    private static string AppName(string path)
    {
        try
        {
            var desc = FileVersionInfo.GetVersionInfo(path).FileDescription;
            if (!string.IsNullOrWhiteSpace(desc)) return desc.Trim();
        }
        catch { /* bazı sistem dosyaları okunamaz */ }
        return Path.GetFileNameWithoutExtension(path);
    }

    /// <summary>Exe dosyasının 64 px simgesi (pencere simgesinden daha net).</summary>
    private static ImageSource? ExeIcon(string path)
    {
        try
        {
            if (Native.SHDefExtractIcon(path, 0, 0, out var large, out var small, 64) != 0 || large == IntPtr.Zero)
                return null;
            try { return FromHIcon(large); }
            finally
            {
                Native.DestroyIcon(large);
                if (small != IntPtr.Zero) Native.DestroyIcon(small);
            }
        }
        catch { return null; }
    }

    private static ImageSource? WindowIcon(IntPtr h)
    {
        Native.SendMessageTimeout(h, Native.WM_GETICON, new IntPtr(Native.ICON_BIG), IntPtr.Zero, Native.SMTO_ABORTIFHUNG, 50, out var hi);
        if (hi == IntPtr.Zero)
            Native.SendMessageTimeout(h, Native.WM_GETICON, new IntPtr(Native.ICON_SMALL2), IntPtr.Zero, Native.SMTO_ABORTIFHUNG, 50, out hi);
        if (hi == IntPtr.Zero) hi = Native.GetClassLongPtr(h, Native.GCLP_HICON);
        if (hi == IntPtr.Zero) hi = Native.GetClassLongPtr(h, Native.GCLP_HICONSM);
        if (hi == IntPtr.Zero) return null;
        try { return FromHIcon(hi); } catch { return null; }
    }

    private static ImageSource FromHIcon(IntPtr hIcon)
    {
        var src = Imaging.CreateBitmapSourceFromHIcon(hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
        src.Freeze();
        return src;
    }
}
