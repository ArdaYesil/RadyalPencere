using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("Pencere Çarkı Kurulumu")]
[assembly: AssemblyProduct("Pencere Çarkı")]
[assembly: AssemblyCompany("ArdaYesil")]
[assembly: AssemblyCopyright("Telif Hakkı © 2026 ArdaYesil. Tüm hakları saklıdır.")]
[assembly: AssemblyVersion(PencereCarkiKurulum.Kurucu.Surum + ".0")]
[assembly: AssemblyFileVersion(PencereCarkiKurulum.Kurucu.Surum + ".0")]

// Windows ile gelen .NET Framework derleyicisiyle derlenir (C# 5), bkz. derle.ps1.
// Aynı kaynaktan iki exe çıkar: içinde uygulama paketi olan kurar, olmayan (Kaldir.exe) kaldırır.
namespace PencereCarkiKurulum
{
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            bool sessiz = args.Contains("/sessiz");
            var kurucu = new Kurucu
            {
                Hedef = Deger(args, "/hedef:") ?? Kurucu.VarsayilanHedef,
                Masaustu = Deger(args, "/masaustu:") ?? Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                BaslatMenusu = Deger(args, "/baslat:") ?? Environment.GetFolderPath(Environment.SpecialFolder.Programs)
            };

            try
            {
                if (!Kurucu.PaketVar) return Kaldir(sessiz);
                if (sessiz) { kurucu.Kur(true); return 0; }
                Application.Run(new KurulumPenceresi(kurucu));
                return 0;
            }
            catch (Exception ex)
            {
                if (sessiz) Console.Error.WriteLine(ex);
                else MessageBox.Show(ex.Message, Kurucu.Ad, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }

        static int Kaldir(bool sessiz)
        {
            string klasor = Path.GetDirectoryName(Application.ExecutablePath);
            if (!sessiz && MessageBox.Show("Pencere Çarkı bilgisayarından kaldırılsın mı?", Kurucu.Ad,
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return 2;
            Kurucu.Kaldir(klasor);
            if (!sessiz) MessageBox.Show("Pencere Çarkı kaldırıldı.", Kurucu.Ad);
            Kurucu.KendiniSil(klasor);
            return 0;
        }

        static string Deger(string[] args, string on)
        {
            string a = args.FirstOrDefault(x => x.StartsWith(on, StringComparison.OrdinalIgnoreCase));
            return a == null ? null : Path.GetFullPath(a.Substring(on.Length));
        }
    }

    class Kurucu
    {
        public const string Ad = "Pencere Çarkı";
        public const string Surum = "1.0.0";
        const string ExeAdi = "PencereCarki.exe";
        const string KaldirAdi = "Kaldir.exe";
        const string ListeAdi = "kurulan-dosyalar.txt";
        const string KayitYolu = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\PencereCarki";

        public string Hedef, Masaustu, BaslatMenusu;

        public string Exe { get { return Path.Combine(Hedef, ExeAdi); } }

        // Yalnızca bu kullanıcı için kurulur; yönetici izni gerekmez.
        public static string VarsayilanHedef
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Programs", "PencereCarki");
            }
        }

        static Stream Paket() { return Assembly.GetExecutingAssembly().GetManifestResourceStream("paket.zip"); }

        public static bool PaketVar { get { using (var s = Paket()) return s != null; } }

        public static string LisansMetni()
        {
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("LICENSE"))
            using (var r = new StreamReader(s, Encoding.UTF8))
                return r.ReadToEnd().Replace("\r\n", "\n").Replace("\n", "\r\n");
        }

        public void Kur(bool masaustuSimgesi)
        {
            if (!Environment.Is64BitOperatingSystem)
                throw new InvalidOperationException("Pencere Çarkı yalnızca 64 bit Windows'ta çalışır.");

            CalisaniKapat(Hedef);
            Directory.CreateDirectory(Hedef);
            string kok = Path.GetFullPath(Hedef).TrimEnd('\\') + "\\";
            var liste = new List<string>();
            long boyut = 0;

            using (var s = Paket())
            using (var zip = new ZipArchive(s, ZipArchiveMode.Read))
            {
                foreach (var girdi in zip.Entries)
                {
                    if (girdi.Name.Length == 0) continue;
                    string yol = Path.GetFullPath(Path.Combine(kok, girdi.FullName));
                    if (!yol.StartsWith(kok, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Paket bozuk.");
                    Directory.CreateDirectory(Path.GetDirectoryName(yol));
                    girdi.ExtractToFile(yol, true);
                    liste.Add(yol.Substring(kok.Length));
                    boyut += girdi.Length;
                }
            }

            var kisayollar = new List<string> { Path.Combine(BaslatMenusu, Ad + ".lnk") };
            if (masaustuSimgesi) kisayollar.Add(Path.Combine(Masaustu, Ad + ".lnk"));
            foreach (string k in kisayollar) Kisayol.Olustur(k, Exe, Hedef);

            // Kaldırırken yalnızca burada yazanlar silinir.
            File.WriteAllLines(Path.Combine(Hedef, ListeAdi),
                liste.Select(d => "D " + d).Concat(kisayollar.Select(k => "K " + k)), Encoding.UTF8);

            using (var a = Registry.CurrentUser.CreateSubKey(KayitYolu))
            {
                a.SetValue("DisplayName", Ad);
                a.SetValue("DisplayVersion", Surum);
                a.SetValue("Publisher", "ArdaYesil");
                a.SetValue("DisplayIcon", Exe);
                a.SetValue("InstallLocation", Hedef);
                a.SetValue("UninstallString", "\"" + Path.Combine(Hedef, KaldirAdi) + "\"");
                a.SetValue("QuietUninstallString", "\"" + Path.Combine(Hedef, KaldirAdi) + "\" /sessiz");
                a.SetValue("URLInfoAbout", "https://github.com/ArdaYesil/RadyalPencere");
                a.SetValue("EstimatedSize", (int)(boyut / 1024), RegistryValueKind.DWord);
                a.SetValue("NoModify", 1, RegistryValueKind.DWord);
                a.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            }
        }

        public static void Kaldir(string klasor)
        {
            string listeYolu = Path.Combine(klasor, ListeAdi);
            if (!File.Exists(listeYolu))
                throw new FileNotFoundException("Kurulum bilgisi bulunamadı, hiçbir şey silinmedi.");

            CalisaniKapat(klasor);
            string exe = Path.Combine(klasor, ExeAdi);
            var klasorler = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (string satir in File.ReadAllLines(listeYolu, Encoding.UTF8))
            {
                if (satir.Length < 3) continue;
                string deger = satir.Substring(2);
                if (satir[0] == 'K')
                {
                    // Aynı adlı ama başka bir kopyayı açan kısayola dokunma.
                    if (File.Exists(deger) &&
                        string.Equals(Kisayol.HedefiOku(deger), exe, StringComparison.OrdinalIgnoreCase))
                        File.Delete(deger);
                }
                else if (!deger.Equals(KaldirAdi, StringComparison.OrdinalIgnoreCase))
                {
                    string yol = Path.Combine(klasor, deger);
                    File.Delete(yol);
                    klasorler.Add(Path.GetDirectoryName(yol));
                }
            }
            File.Delete(listeYolu);
            foreach (string k in klasorler.OrderByDescending(x => x.Length))
                if (Directory.Exists(k) && !Directory.EnumerateFileSystemEntries(k).Any()) Directory.Delete(k);

            Registry.CurrentUser.DeleteSubKey(KayitYolu, false);
        }

        /// <summary>Çalışan exe kendini silemez; kapandıktan sonra silinmesi için cmd'ye bırakılır.</summary>
        public static void KendiniSil(string klasor)
        {
            Process.Start(new ProcessStartInfo("cmd.exe",
                "/d /c \"ping -n 3 127.0.0.1 >nul & del \"" + Path.Combine(klasor, KaldirAdi) + "\" & rmdir \"" + klasor + "\"\"")
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                WorkingDirectory = Environment.SystemDirectory
            });
        }

        static void CalisaniKapat(string klasor)
        {
            string exe = Path.GetFullPath(Path.Combine(klasor, ExeAdi));
            foreach (var p in Process.GetProcessesByName("PencereCarki"))
            {
                string yol;
                try { yol = p.MainModule.FileName; }
                catch (Exception) { continue; } // yönetici olarak çalışıyor ya da kapanmakta
                if (!yol.Equals(exe, StringComparison.OrdinalIgnoreCase)) continue;
                p.Kill();
                p.WaitForExit(5000);
            }
        }

        public static bool BaskaKopyaAcik { get { return Process.GetProcessesByName("PencereCarki").Length > 0; } }
    }

    class KurulumPenceresi : Form
    {
        readonly Kurucu _kurucu;
        readonly CheckBox _izin, _masaustu, _baslat;
        readonly Button _kur, _iptal;
        readonly Label _durum;
        readonly ProgressBar _cubuk;
        bool _suruyor;

        public KurulumPenceresi(Kurucu kurucu)
        {
            _kurucu = kurucu;
            SuspendLayout();
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            Text = "Pencere Çarkı Kurulumu";
            Font = new Font("Segoe UI", 9f);
            ClientSize = new Size(520, 470);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);

            var logo = new PictureBox { Bounds = new Rectangle(20, 16, 56, 56), SizeMode = PictureBoxSizeMode.Zoom };
            logo.Image = LogoYukle();
            var baslik = new Label { Text = "Pencere Çarkı " + Kurucu.Surum, Font = new Font("Segoe UI Semibold", 16f), AutoSize = true, Location = new Point(88, 16) };
            var alt = new Label { Text = "Alt+Tab için radyal pencere çarkı · ArdaYesil", AutoSize = true, Location = new Point(91, 50) };
            var lisans = new TextBox
            {
                Multiline = true, Dock = DockStyle.Fill, ReadOnly = true, TabStop = false,
                ScrollBars = ScrollBars.Vertical, BackColor = SystemColors.Window, Text = Kurucu.LisansMetni()
            };
            var lisansKutusu = new Panel { Bounds = new Rectangle(20, 88, 480, 200) };
            lisansKutusu.Controls.Add(lisans);
            _izin = new CheckBox { Text = "Lisansı okudum ve kullanmak için ArdaYesil'den yazılı izin aldım", Bounds = new Rectangle(20, 298, 480, 24) };
            _masaustu = new CheckBox { Text = "Masaüstüne simge koy", Checked = true, Bounds = new Rectangle(20, 324, 480, 24) };
            _baslat = new CheckBox { Text = "Kurulum bitince çalıştır", Checked = true, Bounds = new Rectangle(20, 350, 480, 24) };
            _durum = new Label { Bounds = new Rectangle(20, 382, 480, 20) };
            _cubuk = new ProgressBar { Bounds = new Rectangle(20, 404, 480, 8), Style = ProgressBarStyle.Marquee, Visible = false };
            _kur = new Button { Text = "Kur", Enabled = false, Bounds = new Rectangle(314, 424, 90, 30) };
            _iptal = new Button { Text = "İptal", Bounds = new Rectangle(410, 424, 90, 30) };

            _izin.CheckedChanged += (s, e) => _kur.Enabled = _izin.Checked;
            _kur.Click += Kur;
            _iptal.Click += (s, e) => Close();
            FormClosing += (s, e) => e.Cancel = _suruyor;
            AcceptButton = _kur;
            CancelButton = _iptal;
            Controls.AddRange(new Control[] { logo, baslik, alt, _izin, _masaustu, _baslat, lisansKutusu, _durum, _cubuk, _kur, _iptal });
            ResumeLayout(false);
            PerformLayout();
        }

        /// <summary>.NET Framework, ico içindeki PNG kareleri açarken hata verdiği için en büyük kare elle okunur.</summary>
        static Image LogoYukle()
        {
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("simge.ico"))
            using (var r = new BinaryReader(s))
            {
                s.Position = 4;
                int adet = r.ReadUInt16(), boy = 0, yer = 0;
                for (int i = 0; i < adet; i++)
                {
                    s.Position = 6 + i * 16 + 8;
                    int b = r.ReadInt32(), y = r.ReadInt32();
                    if (b > boy) { boy = b; yer = y; }
                }
                s.Position = yer;
                using (var png = Image.FromStream(new MemoryStream(r.ReadBytes(boy))))
                    return new Bitmap(png);
            }
        }

        async void Kur(object sender, EventArgs e)
        {
            Kilitle(true);
            _durum.Text = "Kuruluyor…";
            bool simge = _masaustu.Checked;
            Exception hata = null;
            try { await Task.Run(() => _kurucu.Kur(simge)); }
            catch (Exception ex) { hata = ex; }
            Kilitle(false);

            if (hata != null)
            {
                _durum.Text = "Kurulum tamamlanamadı.";
                MessageBox.Show(this, hata.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            string not = "Pencere Çarkı kuruldu.";
            if (_baslat.Checked)
            {
                if (Kurucu.BaskaKopyaAcik)
                    not += "\n\nŞu an başka bir kopyası açık. Yenisini kullanmak için onu sistem tepsisinden kapatıp simgeye çift tıkla.";
                else
                    Process.Start(new ProcessStartInfo(_kurucu.Exe) { WorkingDirectory = _kurucu.Hedef });
            }
            _durum.Text = "Kuruldu.";
            MessageBox.Show(this, not, Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            Close();
        }

        void Kilitle(bool k)
        {
            _suruyor = k;
            _cubuk.Visible = k;
            _izin.Enabled = _masaustu.Enabled = _baslat.Enabled = _iptal.Enabled = !k;
            _kur.Enabled = !k && _izin.Checked;
        }
    }

    // WScript.Shell, Türkçe olmayan Windows'ta "ı" içeren dosya adını kaydedemediği için IShellLinkW kullanılır.
    static class Kisayol
    {
        public static void Olustur(string yol, string hedef, string klasor)
        {
            var link = (IShellLinkW)new ShellLink();
            link.SetPath(hedef);
            link.SetWorkingDirectory(klasor);
            link.SetIconLocation(hedef, 0);
            link.SetDescription("Alt+Tab için radyal pencere çarkı");
            Directory.CreateDirectory(Path.GetDirectoryName(yol));
            ((IPersistFile)link).Save(yol, true);
        }

        public static string HedefiOku(string yol)
        {
            var link = (IShellLinkW)new ShellLink();
            ((IPersistFile)link).Load(yol, 0);
            var sb = new StringBuilder(1024);
            link.GetPath(sb, sb.Capacity, IntPtr.Zero, 0);
            return sb.ToString();
        }

        [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
        class ShellLink { }

        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
        interface IShellLinkW
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder f, int n, IntPtr fd, uint flags);
            void GetIDList(out IntPtr pidl);
            void SetIDList(IntPtr pidl);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int n);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string s);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int n);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string s);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int n);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string s);
            void GetHotkey(out short k);
            void SetHotkey(short k);
            void GetShowCmd(out int c);
            void SetShowCmd(int c);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int n, out int i);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string s, int i);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string s, uint r);
            void Resolve(IntPtr h, uint f);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string s);
        }
    }
}
