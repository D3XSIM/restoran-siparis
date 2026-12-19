# Restoran Sipariş

Restoran, kafe ve lokantalar için ücretsiz sipariş programı. Kasadaki Windows bilgisayara kurulur. Garsonlar telefondan sipariş alır, sipariş mutfak ekranına anında düşer. İnternet gerekmez, aynı Wi-Fi ağı yeterlidir.

![Kasadaki masa listesi: dolu, boş ve rezerve masalar](docs/masalar.jpg)

| Hesap | Mutfak | Rapor |
| --- | --- | --- |
| ![Masanın hesabı ve menü](docs/hesap.jpg) | ![Mutfak ekranındaki siparişler](docs/mutfak.jpg) | ![Günlük satış raporu](docs/rapor.jpg) |

| Garsonun telefonu | Sipariş | Müşterinin gördüğü QR menü |
| --- | --- | --- |
| <img src="docs/telefon-masalar.jpg" width="240" alt="Telefonda masa listesi"> | <img src="docs/telefon-siparis.jpg" width="240" alt="Telefonda ürün seçimi"> | <img src="docs/telefon-qr-menu.jpg" width="240" alt="Telefonda fiyatlı menü"> |

Görüntülerdeki işletme, isimler ve satışlar örnektir.

- **Masalar:** boş ve dolu masalar, hesap tutarı, hazır olan siparişler
- **Sipariş:** ürüne dokun, gönder. "Soğansız" gibi notlar, iptal
- **Masa taşıma ve birleştirme:** hesap boş masaya taşınır, dolu masa seçilirse iki hesap birleşir
- **Rezervasyon:** isim, masa, gün ve saat yazılır. O gün masanın üstünde "Rezerve 20:30" görünür
- **Ürün seçenekleri:** porsiyon, ekstra malzeme gibi seçimler ve fiyat farkları. Admin > Menü'de ürünün içinden eklenir
- **Paket ve gel-al:** müşteri adı, telefon ve adresle masasız sipariş. Hem ödenip hem teslim edilince kapanır
- **Mutfak ekranı:** gelen siparişler, tek dokunuşla "Hazır", sesli uyarı
- **Fiş yazdırma:** sipariş gönderilince mutfak fişi kendiliğinden çıkar, hesap düğmeyle yazdırılır
- **Ödeme:** nakit, kart, hesabı bölme, para üstü, indirim
- **Rapor:** gün, hafta veya ay için ciro, nakit ve kart toplamı, en çok satanlar, garsonlara göre satış, indirimler ve iptaller. Excel dosyası olarak indirilebilir. Gün saat 05.00'te başlar, gece yarısından sonraki satışlar önceki güne yazılır
- **Garson adı:** siparişi kimin aldığı hesapta, mutfakta ve raporda görünür
- **QR menü:** müşteri masadaki kodu okutup menüye telefonundan bakar, sipariş veremez
- **Stok:** satıldıkça düşer, azalınca uyarır, bitince satışa kapanır
- **Görünüm:** logo, işletme adı, hazır renk takımları, açık veya koyu tema, dolu masa rengi, arka plan resmi, köşe biçimi, yazı boyutu
- **İşletmeye özel fiş:** hesapta logo, adres, telefon ve teşekkür yazısı

## Kurulum

Gereken: 64 bit Windows 10 (1809 veya üstü) ya da Windows 11.

1. **Releases** sayfasından `RestoranSiparis-Kurulum-….exe` dosyasını indirip çalıştırın.
2. Program dijital olarak imzalı olmadığı için Windows "Bilgisayarınız korundu" uyarısı gösterebilir. Dosyayı bu deponun Releases sayfasından indirdiyseniz **Ek bilgi > Yine de çalıştır** ile devam edin. İsterseniz yanındaki `.sha256` dosyasıyla karşılaştırın.
3. İlk açılışta işletme adını, masa sayısını ve admin şifrenizi girin.
4. Ekrana gelen **kurtarma kodunu bir kâğıda yazın.** Şifrenizi unutursanız yalnızca bu kodla yenileyebilirsiniz.

## Telefon veya mutfak ekranı bağlama

1. Kasada **Admin > Cihazlar > Cihaz ekle**'ye basın, garson veya mutfak seçin.
2. Çıkan QR kodu telefonun kamerasıyla okutun. Telefon, kasayla aynı Wi-Fi ağında olmalı.

Kod tek kullanımlıktır ve 10 dakika geçerlidir. Cihaz bir kez bağlanır, sonra şifre sorulmaz. Bağlandıktan sonra sayfayı telefonun ana ekranına ekleyebilirsiniz. Kaybolan telefonu aynı sayfadan silin, erişimi hemen kesilir.

**Telefon bağlanmıyorsa**

- Kasadaki program açık olmalı. Program kapanınca telefonlar da çalışmaz.
- Windows'ta bağlı olduğunuz ağ **Özel ağ** olarak ayarlı olmalı (Ayarlar > Ağ ve İnternet > ağınızın özellikleri).
- Misafir Wi-Fi ağları genellikle cihazların birbirini görmesini engeller, personel ağını kullanın.

**Ağ için iki öneri**

- Modemden kasa bilgisayarına **sabit IP adresi** verin. Adres değişirse telefonları yeniden bağlamanız gerekir.
- Müşterilere ayrı bir Wi-Fi ağı verin. Telefonla kasa arasındaki bağlantı şifrelenmez (HTTP).

**Garson adı:** Telefon bağlanırken yazılan ad siparişlere yazılır. Telefonu başkası devralınca sağ üstteki ada dokunup kendi adını yazar. Şifre sorulmadığı için bu ad güvene dayanır, kanıt sayılmaz.

## QR menü

1. **Admin > Menü > QR menü** penceresinde menüyü müşterilere açın. İlk kurulumda kapalıdır.
2. **Yazdırmak için indir**'e basın, çıkan kartı yazdırıp masalara koyun.

Menü internette değil, kasa bilgisayarında durur. Bu yüzden müşterinin telefonu kasaya ulaşabilen bir ağda olmalıdır. Mobil internetten veya kasayı görmeyen bir misafir ağından açılmaz. Müşterileri personel ağına almak istemiyorsanız modeminizde misafir ağından yalnızca kasa bilgisayarının 5080 numaralı bağlantı noktasına izin verin ya da QR menüyü kapalı tutun.

Eşleşmemiş telefon yalnızca menüyü görür. Masaları, hesapları ve stok adetlerini göremez. Kasanın IP adresi değişirse basılı kodlar çalışmaz, sabit IP verin.

## Yazıcı

58 veya 80 mm fiş yazıcıları ve Windows'ta kurulu diğer yazıcılar kullanılabilir. Yazıcı kasa bilgisayarına bağlı veya ondan erişilebilir olmalı.

1. Yazıcıyı kendi sürücüsüyle Windows'a kurun, sürücü ayarından kâğıt genişliğini seçin.
2. **Admin > Cihazlar > Yazıcı** bölümünde mutfak fişi ve hesap için yazıcı seçin. İkisi aynı yazıcı olabilir.
3. **Dene**'ye basıp yazıların kâğıda sığdığına bakın.

**Mutfak fişi** sipariş gönderilince kendiliğinden çıkar. Hazır olmamış bir ürün iptal edilirse mutfağa "İPTAL" fişi gider. "Mutfağa gönder" seçeneği kapalı kategoriler (şişe içecek gibi) fişe yazılmaz. Masa taşıma ve birleştirmede yeni fiş çıkmaz.

**Hesap**, masanın hesabındaki yazdır düğmesiyle çıkar. Üstündeki logo ile üst ve alt yazılar **Admin > Görünüm** sayfasından değişir. Garson telefonundan da basılabilir. Fişte "mali değeri yoktur" yazar.

Yazıcı bozulursa sipariş alınmaya devam eder ve masa listesinde uyarı çıkar. Bekleyen mutfak fişleri yazıcı düzelince basılır, programda bir saatten uzun bekleyenler atlanır. Bazı yazıcılar kâğıdın bittiğini Windows'a bildirmez, o zaman uyarı çıkmaz.

## Rezervasyon

Masa listesindeki **Rezervasyon** düğmesinden yazılır, garson telefonlarından da yazılabilir. Aynı masaya bir saatten yakın iki rezervasyon yazılamaz.

"Rezerve" yazısı yalnızca bilgi verir, masaya sipariş girilmesini engellemez. Rezervasyona yarım saatten az kala veya sonrasında masaya hesap açılınca misafir gelmiş sayılır ve yazı kalkar. Gelmeyen misafirin yazısı bir saat sonra kaybolur.

## Güncelleme

Yeni sürüm çıkınca admin panelinde haber verilir. Oradaki bağlantıdan kurulum dosyasını indirip açın, veriler yerinde kalır. Kurulu sürüm **Admin > Yedek ve şifre** sayfasının altında yazar.

Program bunun için günde bir kez GitHub'a "son sürüm hangisi?" diye sorar. İnternete çıktığı tek yer burasıdır. İşletmenize ait bilgi gönderilmez, GitHub her web sitesi gibi yalnızca internet adresinizi (IP) görür. İnternet yoksa program aynen çalışır.

## Yedekleme

Program her gün kendiliğinden yedek alır ve son 14 günü saklar. Bilgisayar bozulursa bu yedekler de kaybolur. Bunun için bir USB bellek takın ve **Admin > Yedek ve şifre** sayfasında seçin. Program yedeği yaklaşık saatte bir belleğe de kopyalar. Bellek bir günden uzun süre takılı kalmazsa rapor sayfasında uyarı çıkar.

Bellek kullanmıyorsanız aynı sayfadaki **Yedeği indir** ile dosyayı ara sıra başka bir yere alın. Yedek şifrelenmez ve müşteri bilgisi içerebilir, belleği güvenli bir yerde tutun.

Veriler `C:\ProgramData\RestoranSiparis` klasöründedir. Programı güncellemek veya kaldırmak bu klasörü silmez.

## Bilmeniz gerekenler

- Bu program **yazarkasa/ÖKC, e-Adisyon, e-Fatura veya POS cihazı yerine geçmez** ve mali belge üretmez. "Kart" seçeneği yalnızca ödemeyi kaydeder, karttan para çekmez. Yasal yükümlülükleriniz ayrıca devam eder.
- Paket siparişindeki ad, telefon ve adres yalnızca kasa bilgisayarında ve yedeklerinde saklanır, kendiliğinden silinmez. Rezervasyonlar saatinden bir gün sonra silinir, eski yedeklerde bir süre daha kalır. Bu bilgilerin korunması (KVKK) işletmenin sorumluluğundadır.
- Yazdırılan fişler **mali fiş değildir**, yalnızca bilgi verir. Rapor bilgi amaçlıdır, Z raporu yerine geçmez.
- Tek kasa bilgisayarı ve tek şube için tasarlandı.

## Gerçek kullanımdan önce deneyin

- [ ] Temiz bir bilgisayarda kurulum tamamlanıyor ve program açılıyor
- [ ] Telefon QR kodla bağlanıyor, gönderilen sipariş mutfakta görünüyor
- [ ] Wi-Fi kapatılıp açılınca telefon kendiliğinden yeniden bağlanıyor
- [ ] Ödeme alınınca masa boşalıyor, stok düşüyor
- [ ] Bilgisayar yeniden başlatılınca açık hesaplar yerinde duruyor
- [ ] Yedek indiriliyor ve geri yüklenebiliyor
- [ ] İki masanın hesabı birleşiyor, toplam doğru çıkıyor
- [ ] Mutfak fişi ve hesap kendi yazıcınızdan okunaklı çıkıyor, kâğıt doğru yerden kesiliyor
- [ ] USB bellek takılınca yedek kopyalanıyor
- [ ] QR menü müşterilerin kullanacağı Wi-Fi ağından açılıyor

## Sorun giderme

| Sorun | Çözüm |
| --- | --- |
| "5080 numaralı bağlantı noktası kullanılıyor" | `C:\ProgramData\RestoranSiparis\ayar.json` dosyasına `{ "port": 5081 }` yazın. Sonra telefonları yeniden bağlayın. Güvenlik duvarı ayarı değişmez. |
| Pencere yerine tarayıcı açılıyor | Microsoft'un sitesinden "WebView2 Runtime" kurun. |
| Beklenmeyen hata | Aynı klasördeki `hata.log` dosyasını yeni bir Issue'ya ekleyin. Göndermeden önce içine göz atın. |

Tam ekran için **F11**'e basın.

## Geliştirme

Gerekenler: .NET 10 SDK, Node.js 24.

```powershell
cd web; npm ci; npm run build; cd ..
dotnet test tests/RestoranSiparis.Tests
dotnet run --project src/RestoranSiparis.Desktop -- --data dev-data --local
```

`--data` ayrı bir veri klasörü kullanır, `--local` programı ağa kapatır, `--headless` pencere açmadan yalnızca sunucuyu çalıştırır.

| Klasör | İçerik |
| --- | --- |
| `src/RestoranSiparis.Server` | İş kuralları, API, canlı güncelleme (ASP.NET Core, SignalR, EF Core, SQLite) |
| `src/RestoranSiparis.Desktop` | Windows penceresi (WPF, WebView2) |
| `web` | Kasa, telefon ve mutfak arayüzü (React, TypeScript) |
| `tests` | Testler (xUnit) |

Kurulum dosyasını elle hazırlamak için [Inno Setup 6](https://jrsoftware.org/isinfo.php) gerekir:

```powershell
dotnet publish src/RestoranSiparis.Desktop -c Release -r win-x64 --self-contained true -p:DebugType=none -o artifacts/program
$iscc = "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe" | Where-Object { Test-Path $_ } | Select-Object -First 1
& $iscc installer\setup.iss
```

GitHub'a `v1.0.0` biçiminde bir etiket gönderilince kurulum dosyası otomatik hazırlanır ve taslak sürüm olarak eklenir.

## Lisans

[MIT](LICENSE)
