# Pencere Çarkı

Windows'un klasik Alt+Tab ekranının yerine, açık pencereleri ekranın ortasında **radyal bir çark** olarak gösteren küçük bir masaüstü uygulaması.

Alt+Tab'e bastığında arka plan bulanıklaşır, açık pencereler simgeleriyle bir halka üzerinde dizilir. Fareyi istediğin pencerenin yönüne çevirip Alt'ı bırakınca o pencereye geçersin. Ortadaki göbekte seçili pencerenin **canlı önizlemesi** görünür.

> Uygulama yalnızca **açıkken** çalışır. Sistem tepsisinden kapattığın anda Windows'un normal Alt+Tab'i geri gelir.

## Özellikler

- **Alt+Tab ile açılır.** Windows'un kendi geçiş ekranı yerine çark gelir.
- **Hızlı Alt+Tab** normalde olduğu gibi bir önceki pencereye geçer.
- **Fareyle seçim:** İmleç çarkın ortasına alınır, fareyi bir dilime doğru çevirmen yeterlidir.
- **Klavyeyle seçim:** Tab / Shift+Tab, ok tuşları ve 1–9 ile hızlı seçim.
- **Canlı önizleme:** Seçili pencere, Windows'un DWM küçük resim özelliğiyle ortada canlı gösterilir.
- **Pencere kapatma:** Delete, orta tık ya da dilimin dışındaki ✕ düğmesiyle seçili pencere kapatılır ve çark açık kalır.
- **Sayfalama:** 12'den fazla pencere varsa fare tekerleğiyle sayfa değiştirilir.
- **Çoklu monitör ve yüksek DPI desteği:** Çark, imlecin bulunduğu monitörde açılır.
- **Sistem tepsisi simgesi:** Çarkı açmak ya da uygulamadan çıkmak için.

## Kullanım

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

## Kurulum ve çalıştırma

Gerekenler: Windows 10/11 ve [.NET 10 SDK](https://dotnet.microsoft.com/download).

```powershell
git clone https://github.com/ArdaYesil/PencereCarki.git
cd PencereCarki
dotnet run -c Release
```

Sadece derlemek için:

```powershell
dotnet build -c Release
```

Çalıştırılabilir dosya `bin\Release\net10.0-windows\PencereCarki.exe` konumunda oluşur.

## Nasıl çalışır?

| Dosya | Görevi |
|---|---|
| `KeyboardHook.cs` | Düşük seviyeli klavye kancası (`WH_KEYBOARD_LL`). Windows Alt+Tab'in `RegisterHotKey` ile kaydedilmesine izin vermediği için Alt basılıyken gelen Tab burada yakalanıp yutulur. |
| `WindowLister.cs` | `EnumWindows` ile görev çubuğunda görünen pencereleri en son kullanılandan başlayarak listeler. Araç pencerelerini, sahipli pencereleri ve başka sanal masaüstündeki (cloaked) pencereleri ayıklar. Uygulama adını ve 64 px simgeyi exe dosyasından alır. |
| `WheelWindow.xaml(.cs)` | Tam ekran çark. Açılış anında ekranın görüntüsünü alıp bulanıklaştırır, dilimleri `PathGeometry` ile çizer, seçimi farenin açısından hesaplar. Önizleme `DwmRegisterThumbnail` ile yapılır. |
| `Native.cs` | Windows API çağrıları. Ayrıca Windows'un "öne getirme kilidi"ni aşarak seçilen pencereyi güvenilir biçimde öne getiren `ForceForeground` yardımcısı. |
| `App.xaml.cs` | Tek kopya kontrolü, kancanın kurulması ve sistem tepsisi simgesi. |

## Bilinen sınırlamalar

- Yönetici olarak çalışan bir pencere öndeyken (örneğin Görev Yöneticisi) Windows bu uygulamanın tuşları yakalamasına izin vermez. O durumda normal Alt+Tab açılır. Bunu aşmak için uygulamayı yönetici olarak başlatabilirsin.
- Tam ekran çalışan bazı oyunlar Alt+Tab'i kendileri yakaladığı için çark açılmayabilir.

## Teknolojiler

C# · .NET 10 · WPF · Windows API (user32, dwmapi, shell32)
