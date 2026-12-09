using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace PencereCarki;

/// <summary>
/// Alt+Tab'i yakalayan düşük seviyeli klavye kancası.
/// Windows Alt+Tab'i RegisterHotKey ile kaydetmeye izin vermez; bu yüzden Tab tuşu
/// Alt basılıyken burada yutulur ve Windows'un kendi geçiş ekranı hiç açılmaz.
/// Uygulama kapanınca kanca kalkar ve normal Alt+Tab geri gelir.
/// </summary>
internal sealed class KeyboardHook : IDisposable
{
    private const int WH_KEYBOARD_LL = 13;
    private const int WM_KEYDOWN = 0x0100, WM_KEYUP = 0x0101, WM_SYSKEYDOWN = 0x0104, WM_SYSKEYUP = 0x0105;
    private const int VK_TAB = 0x09, VK_SHIFT = 0x10, VK_ESCAPE = 0x1B;
    private const uint LLKHF_INJECTED = 0x10, LLKHF_ALTDOWN = 0x20;

    [StructLayout(LayoutKind.Sequential)]
    private struct KBDLLHOOKSTRUCT { public uint vkCode, scanCode, flags, time; public IntPtr extra; }

    private delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int id, HookProc proc, IntPtr hMod, uint threadId);
    [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string? name);

    private readonly HookProc _proc; // GC toplamasın diye alanda tutulur
    private IntPtr _hook;

    /// <summary>Alt basılıyken Tab'e basıldı. Parametre: Shift de basılı mı (geri git).</summary>
    public event Action<bool>? AltTab;

    /// <summary>Çark açıkken Esc'ye basıldı.</summary>
    public event Action? Escape;

    /// <summary>Çarkın açık olup olmadığını söyler (Esc yalnızca o zaman yutulur).</summary>
    public Func<bool>? IsWheelOpen;

    public KeyboardHook()
    {
        _proc = Callback;
        using var mod = Process.GetCurrentProcess().MainModule;
        _hook = SetWindowsHookEx(WH_KEYBOARD_LL, _proc, GetModuleHandle(mod?.ModuleName), 0);
        if (_hook == IntPtr.Zero)
            throw new InvalidOperationException("Klavye kancası kurulamadı (hata " + Marshal.GetLastWin32Error() + ").");
    }

    private IntPtr Callback(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code >= 0)
        {
            var k = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);
            bool alt = (k.flags & LLKHF_ALTDOWN) != 0;

            int msg = wParam.ToInt32();
            bool down = msg == WM_SYSKEYDOWN || msg == WM_KEYDOWN;

            // Yazılımla gönderilen tuşlar da (makro, uzak masaüstü, otomatik demo) kabul edilir.
            if (k.vkCode == VK_TAB && alt)
            {
                if (down) AltTab?.Invoke(Native.KeyDown(VK_SHIFT));
                return new IntPtr(1); // Tab'i yut: Windows'un Alt+Tab ekranı açılmasın
            }

            // Çark açıkken Alt+Esc Windows'a gitmesin, çarkı kapatsın.
            if (k.vkCode == VK_ESCAPE && IsWheelOpen?.Invoke() == true)
            {
                if (down) Escape?.Invoke();
                return new IntPtr(1);
            }
        }
        return CallNextHookEx(_hook, code, wParam, lParam);
    }

    public void Dispose()
    {
        if (_hook != IntPtr.Zero)
        {
            UnhookWindowsHookEx(_hook);
            _hook = IntPtr.Zero;
        }
    }
}
