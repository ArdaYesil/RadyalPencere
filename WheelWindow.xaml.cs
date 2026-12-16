using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using SD = System.Drawing;

namespace PencereCarki;

/// <summary>
/// Tam ekran radyal pencere seçici.
/// Basılı tutma modu: Alt+Q basılıyken fareyle dilim seçilir, bırakınca o pencereye geçilir.
/// Tıklama modu: Alt+Q'ya kısa basılırsa (ya da tepsiden açılırsa) çark açık kalır, tıklayarak seçilir.
/// </summary>
public partial class WheelWindow : Window
{
    // Çark ölçüleri (DIP). C: tuvalin merkezi.
    private const double C = 380, ROut = 340, RIn = 165, Gap = 4, PopOut = 14, DeadZone = 70;
    private const int PerPage = 12;
    private const double ThumbW = 230, ThumbH = 130, ThumbTop = C - 88;

    private static readonly Color Accent = Color.FromRgb(0x00, 0xE5, 0xFF);
    private static readonly Color Accent2 = Color.FromRgb(0x7C, 0x4D, 0xFF);

    private readonly IntPtr _hwnd;
    private readonly DispatcherTimer _timer;
    private readonly List<Slice> _slices = new();

    private List<WinInfo> _all = new();
    private int _page, _sel = -1;
    private bool _hold, _isOpen, _closing;
    private DateTime _openedAt;
    private IntPtr _thumb = IntPtr.Zero;

    private TextBlock _title = null!, _appName = null!, _pageText = null!, _placeholder = null!;

    private sealed class Slice
    {
        public Canvas Group = null!;
        public Path Shape = null!;
        public TextBlock Name = null!;
        public TextBlock? Num;
        public TranslateTransform Shift = null!;
        public double Angle;
    }

    public WheelWindow()
    {
        InitializeComponent();
        _hwnd = new WindowInteropHelper(this).EnsureHandle();

        _timer = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(15) };
        _timer.Tick += (_, _) => Tick();

        KeyDown += OnKeyDown;
        MouseLeftButtonUp += (_, _) => { if (!_hold) Commit(); };
        MouseRightButtonUp += (_, _) => Cancel();
        MouseDown += (_, e) => { if (e.ChangedButton == MouseButton.Middle) CloseSelected(); };
        MouseWheel += (_, e) => ChangePage(e.Delta < 0 ? 1 : -1);
        Deactivated += (_, _) => { if (_isOpen && !_closing) Cancel(); };
    }

    // ───────────────────────── Açma / kapama ─────────────────────────

    public bool IsOpen => _isOpen;

    private bool _warming;

    /// <summary>
    /// Uygulama açılırken bir kez çalışır: pencereyi ekran dışında gösterip gizleyerek WPF'in
    /// ilk çizim hazırlığını, çizim kodunu ve simge önbelleğini önceden ısıtır.
    /// Böylece ilk Alt+Tab, sonrakiler kadar hızlı açılır.
    /// </summary>
    public void Warmup()
    {
        if (_isOpen || _warming) return;
        _warming = true;
        try
        {
            Native.GetCursorPos(out var cur);
            var mon = Native.MonitorAt(cur);
            Backdrop.Source = Capture(mon);
            _all = WindowLister.List(_hwnd);
            _page = 0;
            _sel = -1;
            BuildPage();
            UpdateHint();

            ShowActivated = false;
            Native.SetWindowPos(_hwnd, Native.HWND_TOPMOST, -32000, -32000, mon.Width, mon.Height, Native.SWP_NOACTIVATE);
            Show();
            Native.SetWindowPos(_hwnd, Native.HWND_TOPMOST, -32000, -32000, mon.Width, mon.Height, Native.SWP_NOACTIVATE);
            UpdateLayout();
            if (_slices.Count > 0) Select(0);
        }
        catch
        {
            EndWarmup();
            return;
        }
        // İlk kare çizildikten sonra gizle.
        Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(EndWarmup));
    }

    private void EndWarmup()
    {
        if (!_warming) return;
        _warming = false;
        ClearThumb();
        Hide();
        ShowActivated = true;
        Backdrop.Source = null;
        Wheel.Children.Clear();
        _slices.Clear();
        _all.Clear();
        _sel = -1;
    }

    private bool _preparing;
    private IntPtr _restoreOnCancel;

    /// <summary>Alt+Tab: kapalıysa açar, açıksa sonraki (Shift ile önceki) dilime geçer.</summary>
    public async void OnAltTab(bool back)
    {
        if (_isOpen) { Step(back ? -1 : 1); return; }
        if (_preparing) return;

        // Oyunlar fareyi kendi penceresine kilitler (ClipCursor); kilidi kaldır ki çarkta fare çalışsın.
        Native.ClipCursor(IntPtr.Zero);

        var fg = Native.GetForegroundWindow();
        if (fg == IntPtr.Zero || fg == _hwnd || !Native.IsExclusiveFullscreen())
        {
            Open(holdMode: true);
            return;
        }

        // Özel tam ekran: oyun ekranı doğrudan sürdüğü için çark üstüne çizilemez.
        // Normal Alt+Tab'in yaptığı gibi oyunu küçült, masaüstü geri gelince çarkı aç.
        _preparing = true;
        try
        {
            var list = WindowLister.List(_hwnd); // küçültmeden önceki sıra: [0] oyun, [1] önceki pencere
            Native.ShowWindowAsync(fg, Native.SW_MINIMIZE);

            var started = DateTime.Now;
            while ((DateTime.Now - started).TotalMilliseconds < 1500 && !Native.IsIconic(fg))
                await System.Threading.Tasks.Task.Delay(30);
            await System.Threading.Tasks.Task.Delay(150); // ekran modu değişimi otursun

            if (!Native.KeyDown(Native.VK_MENU))
            {
                // Alt bu arada bırakıldı (hızlı Alt+Tab): doğrudan önceki pencereye geç.
                var target = list.Count > 1 ? list[1] : list.Count > 0 ? list[0] : null;
                if (target != null) WindowLister.Activate(target.Handle);
                return;
            }

            Open(holdMode: true, prebuilt: list, restoreOnCancel: fg);
        }
        finally { _preparing = false; }
    }

    public void Open(bool holdMode, List<WinInfo>? prebuilt = null, IntPtr restoreOnCancel = default)
    {
        if (_isOpen) return;
        EndWarmup(); // ısınma bitmeden Alt+Tab'e basıldıysa
        _restoreOnCancel = restoreOnCancel;

        Native.GetCursorPos(out var cur);
        var mon = Native.MonitorAt(cur);

        Backdrop.Source = Capture(mon);
        _all = prebuilt ?? WindowLister.List(_hwnd);
        _page = 0;
        _sel = -1;
        _hold = holdMode;
        _openedAt = DateTime.Now;
        _isOpen = true;
        _closing = false;

        BuildPage();
        UpdateHint();

        Layer.Opacity = 0;
        Native.SetWindowPos(_hwnd, Native.HWND_TOPMOST, mon.Left, mon.Top, mon.Width, mon.Height, Native.SWP_SHOWWINDOW);
        Show();
        // Farklı DPI'lı monitöre taşınınca WPF boyutu değiştirebilir; tekrar oturt.
        Native.SetWindowPos(_hwnd, Native.HWND_TOPMOST, mon.Left, mon.Top, mon.Width, mon.Height, Native.SWP_SHOWWINDOW);
        Activate();
        // Alt hâlâ basılı: sahte Alt göndermek bırakılmış sayılır, o yüzden Alt hilesi yok.
        Native.ForceForeground(_hwnd, allowAltTrick: false);
        UpdateLayout();

        // Normal Alt+Tab gibi: bir önceki pencere hazır seçili gelir, hızlı Alt+Tab ona geçer.
        if (holdMode && _slices.Count > 0) Select(_slices.Count > 1 ? 1 : 0);

        // İmleci çarkın ortasına al.
        Native.SetCursorPos(mon.Left + mon.Width / 2, mon.Top + mon.Height / 2);

        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        Layer.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(140)) { EasingFunction = ease });
        var scale = new DoubleAnimation(0.88, 1, TimeSpan.FromMilliseconds(180)) { EasingFunction = new BackEase { Amplitude = 0.35, EasingMode = EasingMode.EaseOut } };
        WheelScale.BeginAnimation(ScaleTransform.ScaleXProperty, scale);
        WheelScale.BeginAnimation(ScaleTransform.ScaleYProperty, scale);

        _timer.Start();
    }

    private void Commit()
    {
        if (!_isOpen) return;
        var target = Current(_sel);
        _closing = true;
        if (target != null) WindowLister.Activate(target.Handle);
        else if (_restoreOnCancel != IntPtr.Zero) WindowLister.Activate(_restoreOnCancel);
        _restoreOnCancel = IntPtr.Zero;
        Finish();
    }

    public void Cancel()
    {
        if (!_isOpen) return;
        _closing = true;
        var restore = _restoreOnCancel;
        _restoreOnCancel = IntPtr.Zero;
        Finish();
        // Çark tam ekran bir oyun küçültülerek açıldıysa, iptalde oyuna geri dön.
        if (restore != IntPtr.Zero) WindowLister.Activate(restore);
    }

    private void Finish()
    {
        _timer.Stop();
        ClearThumb();
        _isOpen = false;
        Hide();
        Backdrop.Source = null;
        Wheel.Children.Clear();
        _slices.Clear();
        _all.Clear();
        _closing = false;

        // Açılışta oluşan görüntü ve çizim nesnelerini beklemeden geri ver (arka planda, akışı durdurmadan).
        Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,
            new Action(() => { if (!_isOpen) GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: false); }));
    }

    // ───────────────────────── Girdi ─────────────────────────

    private void Tick()
    {
        // Pencereli/kenarlıksız tam ekran oyunlar fareyi sürekli yeniden kilitleyebilir.
        Native.ClipCursor(IntPtr.Zero);
        UpdateSelectionFromMouse();

        // Alt bırakıldı: seçili pencereye geç.
        if (_hold && !Native.KeyDown(Native.VK_MENU)) Commit();
    }

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        switch (key)
        {
            case Key.Escape:
                Cancel();
                break;
            case Key.Enter:
            case Key.Space:
                Commit();
                break;
            case Key.Left:
            case Key.Up:
                Step(-1);
                break;
            case Key.Right:
            case Key.Down:
            case Key.Tab:
                Step(1);
                break;
            case Key.Delete:
                CloseSelected();
                break;
            case Key.PageDown:
                ChangePage(1);
                break;
            case Key.PageUp:
                ChangePage(-1);
                break;
            default:
                int n = key >= Key.D1 && key <= Key.D9 ? key - Key.D1
                      : key >= Key.NumPad1 && key <= Key.NumPad9 ? key - Key.NumPad1 : -1;
                if (n >= 0 && n < _slices.Count)
                {
                    Select(n);
                    Commit();
                }
                break;
        }
        e.Handled = true;
    }

    private void Step(int d)
    {
        if (_slices.Count == 0) return;
        Select(_sel < 0 ? 0 : (_sel + d + _slices.Count) % _slices.Count);
    }

    private void UpdateSelectionFromMouse()
    {
        if (_slices.Count == 0) return;
        Native.GetCursorPos(out var p);
        Point m;
        try { m = Wheel.PointFromScreen(new Point(p.X, p.Y)); }
        catch (InvalidOperationException) { return; }

        double dx = m.X - C, dy = m.Y - C;
        if (Math.Sqrt(dx * dx + dy * dy) < DeadZone) return; // ortada: son seçim kalır

        double step = 2 * Math.PI / _slices.Count;
        double a = Math.Atan2(dy, dx) + Math.PI / 2; // üst = 0
        int idx = (int)Math.Round(a / step);
        idx = ((idx % _slices.Count) + _slices.Count) % _slices.Count;
        Select(idx);
    }

    private void ChangePage(int d)
    {
        int pages = PageCount;
        if (pages <= 1) return;
        _page = (_page + d + pages) % pages;
        _sel = -1;
        BuildPage();
    }

    private int PageCount => Math.Max(1, (int)Math.Ceiling(_all.Count / (double)PerPage));

    private WinInfo? Current(int idx)
    {
        int i = _page * PerPage + idx;
        return idx >= 0 && i < _all.Count ? _all[i] : null;
    }

    private void UpdateHint()
    {
        Hint.Text = _hold
            ? "Fareyle ya da Tab ile seç  ·  Alt'ı bırakınca geçilir  ·  Delete / orta tık / ✕: kapat  ·  Esc iptal"
            : "Tıklayarak seç  ·  1-9 hızlı seçim  ·  Delete / orta tık / ✕: kapat  ·  Tekerlek: sayfa  ·  Esc iptal";
    }

    // ───────────────────────── Çizim ─────────────────────────

    private void BuildPage()
    {
        ClearThumb();
        Wheel.Children.Clear();
        _slices.Clear();

        // Dış dekoratif halkalar
        AddCircle(ROut + 18, null, new SolidColorBrush(Color.FromArgb(0x30, Accent.R, Accent.G, Accent.B)), 1);
        AddCircle(ROut + 26, null, new SolidColorBrush(Color.FromArgb(0x14, Accent2.R, Accent2.G, Accent2.B)), 6);

        int count = Math.Min(PerPage, _all.Count - _page * PerPage);
        if (count > 0)
        {
            double step = 2 * Math.PI / count;
            for (int i = 0; i < count; i++)
                AddSlice(i, Current(i)!, -Math.PI / 2 + i * step, step);
        }

        // Merkez göbek
        AddCircle(RIn - 10, new SolidColorBrush(Color.FromArgb(0xF2, 0x0A, 0x0E, 0x16)),
                  new SolidColorBrush(Color.FromArgb(0x66, Accent.R, Accent.G, Accent.B)), 1.5);

        var box = new Border
        {
            Width = ThumbW, Height = ThumbH, CornerRadius = new CornerRadius(8),
            Background = new SolidColorBrush(Color.FromArgb(0x12, 0xFF, 0xFF, 0xFF)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x26, Accent.R, Accent.G, Accent.B)),
            BorderThickness = new Thickness(1)
        };
        _placeholder = new TextBlock
        {
            Text = count > 0 ? "Bir pencere seç" : "Açık pencere yok",
            Foreground = new SolidColorBrush(Color.FromArgb(0x80, 0xFF, 0xFF, 0xFF)),
            FontSize = 13, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
        };
        box.Child = _placeholder;
        Place(box, C - ThumbW / 2, ThumbTop);

        _title = MakeText(15, Colors.White, FontWeights.SemiBold, 250);
        Place(_title, C - 125, C + 50);
        _appName = MakeText(12, Accent, FontWeights.Normal, 250);
        Place(_appName, C - 125, C + 74);

        _pageText = MakeText(11, Color.FromArgb(0x99, 0xFF, 0xFF, 0xFF), FontWeights.Normal, 160);
        _pageText.Text = PageCount > 1 ? $"Sayfa {_page + 1}/{PageCount}  ·  {_all.Count} pencere" : $"{_all.Count} pencere";
        Place(_pageText, C - 80, C - 118);

        UpdateCenter();
    }

    private void AddSlice(int index, WinInfo w, double center, double step)
    {
        double a0 = center - step / 2, a1 = center + step / 2;
        var s = new Slice { Angle = center, Shift = new TranslateTransform() };
        s.Group = new Canvas { Width = 760, Height = 760, RenderTransform = s.Shift, IsHitTestVisible = false };

        s.Shape = new Path { Data = SliceGeometry(a0, a1), StrokeThickness = 1 };
        s.Group.Children.Add(s.Shape);

        double mid = (RIn + ROut) / 2 - 6;
        double ix = C + mid * Math.Cos(center), iy = C + mid * Math.Sin(center);
        const double iconSize = 44;

        if (w.Icon != null)
        {
            var img = new Image { Source = w.Icon, Width = iconSize, Height = iconSize };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            Canvas.SetLeft(img, ix - iconSize / 2);
            Canvas.SetTop(img, iy - iconSize / 2 - 8);
            s.Group.Children.Add(img);
        }
        else
        {
            var letter = new Border
            {
                Width = iconSize, Height = iconSize, CornerRadius = new CornerRadius(iconSize / 2),
                Background = new LinearGradientBrush(Accent, Accent2, 45),
                Child = new TextBlock
                {
                    Text = string.IsNullOrEmpty(w.App) ? "?" : w.App.Substring(0, 1).ToUpperInvariant(),
                    Foreground = Brushes.White, FontSize = 20, FontWeight = FontWeights.Bold,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
                }
            };
            Canvas.SetLeft(letter, ix - iconSize / 2);
            Canvas.SetTop(letter, iy - iconSize / 2 - 8);
            s.Group.Children.Add(letter);
        }

        s.Name = MakeText(12, Color.FromArgb(0xDD, 0xFF, 0xFF, 0xFF), FontWeights.Normal, 110);
        s.Name.Text = w.App;
        Canvas.SetLeft(s.Name, ix - 55);
        Canvas.SetTop(s.Name, iy + 18);
        s.Group.Children.Add(s.Name);

        if (index < 9)
        {
            double nr = ROut - 18;
            var num = MakeText(11, Color.FromArgb(0x70, 0xFF, 0xFF, 0xFF), FontWeights.SemiBold, 20);
            num.Text = (index + 1).ToString();
            Canvas.SetLeft(num, C + nr * Math.Cos(center) - 10);
            Canvas.SetTop(num, C + nr * Math.Sin(center) - 8);
            s.Group.Children.Add(num);
            s.Num = num;
        }

        _slices.Add(s);
        Wheel.Children.Add(s.Group);
        StyleSlice(s, false);
    }

    private static Geometry SliceGeometry(double a0, double a1)
    {
        // Kenarlarda sabit genişlikte boşluk: açı ofseti yarıçapa göre değişir.
        double i0 = a0 + Gap / RIn, i1 = a1 - Gap / RIn;
        double o0 = a0 + Gap / ROut, o1 = a1 - Gap / ROut;
        Point P(double r, double a) => new(C + r * Math.Cos(a), C + r * Math.Sin(a));

        var fig = new PathFigure { StartPoint = P(RIn, i0), IsClosed = true };
        fig.Segments.Add(new LineSegment(P(ROut, o0), true));
        fig.Segments.Add(new ArcSegment(P(ROut, o1), new Size(ROut, ROut), 0, o1 - o0 > Math.PI, SweepDirection.Clockwise, true));
        fig.Segments.Add(new LineSegment(P(RIn, i1), true));
        fig.Segments.Add(new ArcSegment(P(RIn, i0), new Size(RIn, RIn), 0, i1 - i0 > Math.PI, SweepDirection.Counterclockwise, true));
        var g = new PathGeometry(new[] { fig });
        g.Freeze();
        return g;
    }

    private static void StyleSlice(Slice s, bool on)
    {
        if (on)
        {
            s.Shape.Fill = new LinearGradientBrush(Color.FromArgb(0xE6, 0x00, 0xB8, 0xD4), Color.FromArgb(0xE6, Accent2.R, Accent2.G, Accent2.B), 45);
            s.Shape.Stroke = new SolidColorBrush(Color.FromRgb(0x9F, 0xF8, 0xFF));
            s.Shape.StrokeThickness = 2;
            s.Group.Effect = new DropShadowEffect { Color = Accent, BlurRadius = 34, ShadowDepth = 0, Opacity = 0.85 };
            s.Name.FontWeight = FontWeights.SemiBold;
            if (s.Num != null) s.Num.Visibility = Visibility.Hidden; // yerine ✕ düğmesi gelir
            s.Name.Foreground = Brushes.White;
        }
        else
        {
            s.Shape.Fill = new LinearGradientBrush(Color.FromArgb(0xD9, 0x16, 0x1C, 0x29), Color.FromArgb(0xD9, 0x0C, 0x10, 0x18), 90);
            s.Shape.Stroke = new SolidColorBrush(Color.FromArgb(0x40, Accent.R, Accent.G, Accent.B));
            s.Shape.StrokeThickness = 1;
            s.Group.Effect = null;
            s.Name.FontWeight = FontWeights.Normal;
            if (s.Num != null) s.Num.Visibility = Visibility.Visible;
            s.Name.Foreground = new SolidColorBrush(Color.FromArgb(0xCC, 0xFF, 0xFF, 0xFF));
        }

        var dur = TimeSpan.FromMilliseconds(110);
        double d = on ? PopOut : 0;
        s.Shift.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(d * Math.Cos(s.Angle), dur));
        s.Shift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(d * Math.Sin(s.Angle), dur));
    }

    private void Select(int idx)
    {
        if (idx == _sel) return;
        if (_sel >= 0 && _sel < _slices.Count) StyleSlice(_slices[_sel], false);
        _sel = idx;
        if (_sel >= 0 && _sel < _slices.Count) StyleSlice(_slices[_sel], true);
        PlaceCloseButton();
        UpdateCenter();
    }

    // ───────────────────────── Pencere kapatma ─────────────────────────

    private Border? _closeBtn;

    /// <summary>Seçili dilimin dış kenarında duran ✕ düğmesi.</summary>
    private void PlaceCloseButton()
    {
        if (_closeBtn == null)
        {
            var normal = new SolidColorBrush(Color.FromRgb(0x3A, 0x14, 0x22));
            var hover = new SolidColorBrush(Color.FromRgb(0xFF, 0x3B, 0x5C));
            _closeBtn = new Border
            {
                Width = 30, Height = 30, CornerRadius = new CornerRadius(15),
                Background = normal, BorderBrush = hover, BorderThickness = new Thickness(1.5),
                Cursor = Cursors.Hand, ToolTip = "Pencereyi kapat",
                Child = new TextBlock
                {
                    Text = "✕", Foreground = Brushes.White, FontSize = 14, FontWeight = FontWeights.Bold,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
                }
            };
            _closeBtn.MouseEnter += (_, _) => _closeBtn.Background = hover;
            _closeBtn.MouseLeave += (_, _) => _closeBtn.Background = normal;
            _closeBtn.MouseLeftButtonDown += (_, e) => e.Handled = true;
            _closeBtn.MouseLeftButtonUp += (_, e) => { e.Handled = true; CloseSelected(); };
        }

        Wheel.Children.Remove(_closeBtn);
        if (_sel < 0 || _sel >= _slices.Count) return;

        // Dilimin dış kenarının içinde, numaranın yerinde; çarkın dışına taşıp yazılarla çakışmaz.
        double r = ROut - 20 + PopOut, a = _slices[_sel].Angle;
        Canvas.SetLeft(_closeBtn, C + r * Math.Cos(a) - 15);
        Canvas.SetTop(_closeBtn, C + r * Math.Sin(a) - 15);
        Wheel.Children.Add(_closeBtn);
    }

    /// <summary>
    /// Seçili pencereye "kapan" mesajı yollar. Kapanınca çark yenilenir.
    /// Kapanmazsa (ör. "Kaydedilsin mi?" sorusu çıktıysa) çark kapanır ve o pencere öne getirilir.
    /// </summary>
    private void CloseSelected()
    {
        var w = Current(_sel);
        if (w == null || !_isOpen) return;
        if (_slices[_sel].Group.Opacity < 1) return; // zaten kapatılıyor

        int keep = _sel;
        var h = w.Handle;
        _slices[_sel].Group.Opacity = 0.35;
        Native.PostMessage(h, Native.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);

        int tries = 0;
        var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        t.Tick += (_, _) =>
        {
            if (!_isOpen) { t.Stop(); return; }
            bool gone = !Native.IsWindow(h) || !Native.IsWindowVisible(h);
            if (gone)
            {
                t.Stop();
                Refresh(keep);
            }
            else if (++tries >= 15)
            {
                // 1,5 sn geçti, hâlâ açık: büyük ihtimalle kullanıcıya soru soruyor, göster.
                t.Stop();
                _closing = true;
                WindowLister.Activate(h);
                Finish();
            }
        };
        t.Start();
    }

    private void Refresh(int keepIndex)
    {
        ClearThumb();
        _all = WindowLister.List(_hwnd);
        _page = Math.Min(_page, PageCount - 1);
        _sel = -1;
        BuildPage();
        if (_slices.Count > 0) Select(Math.Min(keepIndex, _slices.Count - 1));
    }

    private void UpdateCenter()
    {
        var w = Current(_sel);
        _title.Text = w?.Title ?? "";
        _appName.Text = w?.App ?? "";
        _placeholder.Visibility = w == null ? Visibility.Visible : Visibility.Hidden;
        ShowThumb(w?.Handle ?? IntPtr.Zero);
    }

    // ───────────────────────── Canlı önizleme (DWM) ─────────────────────────

    private void ShowThumb(IntPtr src)
    {
        ClearThumb();
        if (src == IntPtr.Zero) return;
        if (Native.DwmRegisterThumbnail(_hwnd, src, out _thumb) != 0) { _thumb = IntPtr.Zero; return; }
        Native.DwmQueryThumbnailSourceSize(_thumb, out var size);
        if (size.cx <= 0 || size.cy <= 0) return;

        // Kutunun pencere içindeki konumu (animasyondan bağımsız, son yerleşime göre).
        double left = (Layer.ActualWidth - Wheel.Width) / 2 + C - ThumbW / 2;
        double top = (Layer.ActualHeight - Wheel.Height) / 2 + ThumbTop;
        const double pad = 6;
        double bw = ThumbW - 2 * pad, bh = ThumbH - 2 * pad;
        double scale = Math.Min(bw / size.cx, bh / size.cy);
        double w = size.cx * scale, h = size.cy * scale;
        double x = left + pad + (bw - w) / 2, y = top + pad + (bh - h) / 2;

        var dpi = VisualTreeHelper.GetDpi(this);
        var props = new Native.DWM_THUMBNAIL_PROPERTIES
        {
            dwFlags = Native.DWM_TNP_RECTDESTINATION | Native.DWM_TNP_VISIBLE | Native.DWM_TNP_OPACITY | Native.DWM_TNP_SOURCECLIENTAREAONLY,
            rcDestination = new Native.RECT(
                (int)Math.Round(x * dpi.DpiScaleX), (int)Math.Round(y * dpi.DpiScaleY),
                (int)Math.Round((x + w) * dpi.DpiScaleX), (int)Math.Round((y + h) * dpi.DpiScaleY)),
            opacity = 255,
            fVisible = 1,
            fSourceClientAreaOnly = 0
        };
        Native.DwmUpdateThumbnailProperties(_thumb, ref props);
    }

    private void ClearThumb()
    {
        if (_thumb == IntPtr.Zero) return;
        Native.DwmUnregisterThumbnail(_thumb);
        _thumb = IntPtr.Zero;
    }

    // ───────────────────────── Yardımcılar ─────────────────────────

    private void AddCircle(double r, Brush? fill, Brush? stroke, double thickness)
    {
        var e = new Ellipse { Width = 2 * r, Height = 2 * r, Fill = fill, Stroke = stroke, StrokeThickness = thickness, IsHitTestVisible = false };
        Place(e, C - r, C - r);
    }

    private void Place(UIElement el, double x, double y)
    {
        Canvas.SetLeft(el, x);
        Canvas.SetTop(el, y);
        Wheel.Children.Add(el);
    }

    private static TextBlock MakeText(double size, Color color, FontWeight weight, double width) => new()
    {
        FontSize = size, Foreground = new SolidColorBrush(color), FontWeight = weight, Width = width,
        TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, IsHitTestVisible = false
    };

    /// <summary>Arka plan bulanık gösterildiği için ekran görüntüsü bu oranda küçültülerek alınır.</summary>
    private const int BackdropScale = 4;

    /// <summary>
    /// Arka plan: ekranın ¼ çözünürlükte görüntüsü, bulanıklık bir kez uygulanmış hâlde.
    /// Tam çözünürlük (8 MB) yerine ~0,5 MB; bulanıklık her karede yeniden hesaplanmaz.
    /// </summary>
    private static BitmapSource Capture(Native.RECT r)
    {
        int w = Math.Max(1, r.Width / BackdropScale), h = Math.Max(1, r.Height / BackdropScale);
        IntPtr screen = Native.GetDC(IntPtr.Zero);
        IntPtr mem = Native.CreateCompatibleDC(screen);
        IntPtr bmp = Native.CreateCompatibleBitmap(screen, w, h);
        IntPtr old = Native.SelectObject(mem, bmp);
        try
        {
            Native.SetStretchBltMode(mem, Native.STRETCH_HALFTONE);
            Native.SetBrushOrgEx(mem, 0, 0, IntPtr.Zero);
            Native.StretchBlt(mem, 0, 0, w, h, screen, r.Left, r.Top, r.Width, r.Height, Native.SRCCOPY);
            Native.SelectObject(mem, old);
            var src = Imaging.CreateBitmapSourceFromHBitmap(bmp, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            // Ekran bitmap'inin saydamlık kanalı 0 gelir; opak biçime çevrilmezse görüntü simsiyah görünür.
            var opaque = new FormatConvertedBitmap(src, PixelFormats.Bgr32, null, 0);
            return Blur(opaque, w, h);
        }
        finally
        {
            Native.DeleteObject(bmp);
            Native.DeleteDC(mem);
            Native.ReleaseDC(IntPtr.Zero, screen);
        }
    }

    private static BitmapSource Blur(BitmapSource src, int w, int h)
    {
        // Görüntü kenarlardan biraz taşırılarak çizilir; böylece bulanıklık kenarları karartmaz.
        const double radius = 12, pad = 14;
        var dv = new DrawingVisual { Effect = new BlurEffect { Radius = radius, KernelType = KernelType.Gaussian } };
        using (var dc = dv.RenderOpen())
            dc.DrawImage(src, new Rect(-pad, -pad, w + 2 * pad, h + 2 * pad));
        var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        rtb.Freeze();
        return rtb;
    }
}
