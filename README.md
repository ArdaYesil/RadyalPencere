# RadyalPencere

Windows'un klasik Alt+Tab ekranının yerine, açık pencereleri ekranın ortasında **radyal bir çark** olarak gösteren küçük bir masaüstü uygulaması.

Alt+Tab'e bastığında arka plan bulanıklaşır, açık pencereler simgeleriyle bir halka üzerinde dizilir. Fareyi istediğin pencerenin yönüne çevirip Alt'ı bırakınca o pencereye geçersin. Ortadaki göbekte seçili pencerenin **canlı önizlemesi** görünür.

![RadyalPencere ekran görüntüsü](docs/ekran-goruntusu.png)

> Uygulama yalnızca **açıkken** çalışır. Sistem tepsisinden kapattığın anda Windows'un normal Alt+Tab'i geri gelir.

## Özellikler

- **Alt+Tab ile açılır.** Windows'un kendi geçiş ekranı yerine çark gelir.
- **Hızlı Alt+Tab** normalde olduğu gibi bir önceki pencereye geçer.
- **Fareyle seçim:** İmleç çarkın ortasına alınır, fareyi bir dilime doğru çevirmen yeterlidir.
- **Klavyeyle seçim:** Tab / Shift+Tab, ok tuşları ve 1–9 ile hızlı seçim.
- **Canlı önizleme:** Seçili pencere, Windows'un DWM küçük resim özelliğiyle ortada canlı gösterilir.
- **Pencere kapatma:** Delete, orta tık ya da seçili dilimin kenarındaki ✕ düğmesiyle seçili pencere kapatılır ve çark açık kalır.
- **Sayfalama:** 12'den fazla pencere varsa fare tekerleğiyle sayfa değiştirilir.
- **Çoklu monitör ve yüksek DPI desteği:** Çark, imlecin bulunduğu monitörde açılır.
- **Sistem tepsisi simgesi:** Çarkı açmak ya da uygulamadan çıkmak için.

## Kullanım

![RadyalPencere kullanımda: Alt+Tab ile açılır, fareyle seçilir, Alt bırakılınca geçilir](docs/demo.gif)

| İşlem | Nasıl |
|---|---|
| Çarkı aç | `Alt` basılıyken `Tab` |
| Pencere seç | Fareyi dilime doğru çevir, ya da `Tab` / `Shift+Tab` / ok tuşları / `1`–`9` |
| Seçili pencereye geç | `Alt`'ı bırak |
| Seçili pencereyi kapat | `Delete`, orta tık ya da ✕ düğmesi |
| Sayfa değiştir | Fare tekerleği ya da `Page Up` / `Page Down` |
| İptal | `Esc` ya da sağ tık |
| Uygulamadan çık | Tepsi simgesine sağ tık → **Çıkış** |

Tepsi simgesine çift tıklarsan çark **tıklama modunda** açılır. Bu modda Alt'ı basılı tutman gerekmez, istediğin dilime tıklarsın.

Kapatılmak istenen pencere "Değişiklikler kaydedilsin mi?" gibi bir soru sorarsa çark kapanır ve o pencere öne getirilir. Pencereler zorla kapatılmaz, yani kaydedilmemiş iş kaybolmaz.

## Kurulum

> ⚠️ Uygulamayı kurmak ve çalıştırmak için önce izin alman gerekir, bkz. [Lisans](#lisans).

**[⬇ PencereCarki-Kurulum.exe dosyasını indir](https://github.com/ArdaYesil/RadyalPencere/releases/latest/download/PencereCarki-Kurulum.exe)** (yaklaşık 65 MB, 64 bit Windows 10/11)

1. İndirdiğin dosyaya çift tıkla, lisansı onaylayıp **Kur**'a bas.
2. Masaüstüne gelen **Pencere Çarkı** simgesine çift tıklayarak uygulamayı aç.

Ayrıca .NET kurman ya da yönetici izni vermen gerekmez. Dosya dijital olarak imzalı olmadığı için Windows "bilinmeyen yayımcı" uyarısı gösterebilir. Kaldırmak için Windows Ayarlar → Uygulamalar → **Pencere Çarkı** → Kaldır yolunu kullan.

## Kaynak koddan derleme

Gerekenler: Windows 10/11 ve [.NET 10 SDK](https://dotnet.microsoft.com/download).

```powershell
git clone https://github.com/ArdaYesil/RadyalPencere.git
cd RadyalPencere
dotnet run -c Release
```

Sadece derlemek için:

```powershell
dotnet build -c Release
```

Çalıştırılabilir dosya `bin\Release\net10.0-windows\PencereCarki.exe` konumunda oluşur.

Kurulum dosyasını üretmek için (`Kurulum\cikti` klasörüne yazılır):

```powershell
powershell -ExecutionPolicy Bypass -File Kurulum\derle.ps1
```

## Nasıl çalışır?

| Dosya | Görevi |
|---|---|
| `KeyboardHook.cs` | Düşük seviyeli klavye kancası (`WH_KEYBOARD_LL`). Windows Alt+Tab'in `RegisterHotKey` ile kaydedilmesine izin vermediği için Alt basılıyken gelen Tab burada yakalanıp yutulur. |
| `WindowLister.cs` | `EnumWindows` ile görev çubuğunda görünen pencereleri en son kullanılandan başlayarak listeler. Araç pencerelerini, sahipli pencereleri ve başka sanal masaüstündeki (cloaked) pencereleri ayıklar. Uygulama adını ve 64 px simgeyi exe dosyasından alır. |
| `WheelWindow.xaml(.cs)` | Tam ekran çark. Açılış anında ekranın görüntüsünü alıp bulanıklaştırır, dilimleri `PathGeometry` ile çizer, seçimi farenin açısından hesaplar. Önizleme `DwmRegisterThumbnail` ile yapılır. |
| `Native.cs` | Windows API çağrıları. Ayrıca Windows'un "öne getirme kilidi"ni aşarak seçilen pencereyi güvenilir biçimde öne getiren `ForceForeground` yardımcısı. |
| `App.xaml.cs` | Tek kopya kontrolü, kancanın kurulması ve sistem tepsisi simgesi. |
| `Kurulum/` | Kurulum ve kaldırma programının kaynağı (`Kurulum.cs`) ile kurulum dosyasını üreten betik (`derle.ps1`). |

## Tam ekran uygulamalar ve oyunlar

| Durum | Ne olur |
|---|---|
| **Kenarlıksız / pencereli tam ekran** | Çark doğrudan oyunun üstünde açılır. Oyunun fareyi pencereye kilitlemesi çark açıkken kaldırılır. |
| **Özel tam ekran (DirectX exclusive)** | Bu modda hiçbir pencere oyunun üstüne çizilemez. Çark, normal Alt+Tab'in yaptığı gibi önce oyunu küçültür, masaüstü gelince açılır. Esc ile iptal edersen oyuna geri dönülür. Hızlı Alt+Tab doğrudan önceki pencereye geçer. |
| **Yönetici olarak çalışan oyun/program** | Windows, normal yetkili bir uygulamanın bu pencerelerdeki tuşları görmesine izin vermez (UIPI), o yüzden normal Alt+Tab açılır. Çözüm: Tepsi simgesine sağ tıkla → **Yönetici olarak yeniden başlat**. |

Not: Hile koruması (anti-cheat) olan bazı oyunlar klavye kancalarını engelleyebilir. Bu oyunlarda çark yönetici olarak çalışsa bile açılmayabilir.

## Teknolojiler

C# · .NET 10 · WPF · Windows API (user32, dwmapi, shell32)

## Lisans

**Telif Hakkı © 2026 ArdaYesil. Tüm hakları saklıdır.**

Bu proje açık kaynak **değildir**. Kodu GitHub'da görüntüleyebilir ve öğrenmek için inceleyebilirsin. Ama projeyi ya da herhangi bir parçasını **kullanmak, çalıştırmak, kopyalamak, değiştirmek, başka bir projeye eklemek veya dağıtmak için önceden yazılı izin almalısın.**

İzin için:
- GitHub: [@ArdaYesil](https://github.com/ArdaYesil)
- E-posta: yesilarda83@gmail.com

Ayrıntılar için [LICENSE](LICENSE) dosyasına bak.

> **English:** Copyright © 2026 ArdaYesil. All rights reserved. This project is **not** open source. You may view the code on GitHub for learning, but any use, copying, modification or distribution requires prior written permission. Contact via GitHub ([@ArdaYesil](https://github.com/ArdaYesil)) or email (yesilarda83@gmail.com). See [LICENSE](LICENSE).
