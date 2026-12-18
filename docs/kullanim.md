# Astral Kullanım Rehberi

Astral ZIP içinden çalışan portable bir Windows uygulamasıdır. Seçili uygulama veya web hedefleri için dar kapsamlı bağlantı planı oluşturur; tüm bilgisayarı veya tüm tarayıcıyı tünellemez.

Desteklenen dağıtım ortamı Windows 10/11 x64'tür. ZIP self-contained .NET 8 çalışma zamanını içerir; kullanıcıların ayrıca .NET kurması gerekmez. ARM64, x86 ve Windows 8.1 veya daha eski sürümler desteklenmez.

## İlk Çalıştırma

1. `Astral-win-x64.zip` arşivini release sayfasından indirin.
2. ZIP içeriğini sabit bir klasöre çıkarın.
3. `Astral.exe` dosyasını yönetici yetkisiyle çalıştırın.
4. İlk kurulum ekranında WireSock ve Cloudflare WARP koşullarını okuyup onaylayın.
5. Ana ekrandaki hedef kartlarından kapsamı belirleyin.
6. **Bağlan** düğmesine basın.

## Hedef Kartları

Hedef seçimi ana ekranın sağ panelindedir. Kartlar ayrı bir pencere açmadan seçilir ve seçim bağlantı başlamadan önce kaydedilir.

Hazır hedefler:

- Discord
- Bigo Live
- Azar
- LiVU
- Radio Garden
- Pastebin

Kart seçimi yalnız kapsam türünü belirler. Erişim durumunu, çalışma garantisini veya servislerin güncel durumunu iddia etmez.

Kart üzerindeki küçük dış bağlantı ikonu hedefin kendi web giriş sayfasını açar. Bu ikon görsel asset dosyasına gitmez ve kartın seçili/pasif durumunu değiştirmez.

Bağlantı açıkken hedef seçimi kilitlenir. Kapsamı değiştirmek için önce **Bağlantıyı Kes** düğmesine basın, sonra hedef kartlarını güncelleyin.

## Bağlanma Davranışı

Bağlantı kapalıyken:

- Ana durum **Astral Bağlı Değil** görünür.
- Seçili hedefler düz bağlantıya çıkmaz.
- Diğer trafik normal bağlantıda kalır.

Bağlantı açıkken:

- Ana durum **Astral Bağlı** görünür.
- Sadece seçili hedefler tünelden çıkar.
- Hedef seçimi bu oturumda kilitlenir.

## Web Hedefleri

Web hedeflerinde genel tarayıcı süreçleri WireSock profiline eklenmez. Astral bunun yerine:

1. Seçili domainler için PAC kuralı üretir.
2. `Astral.WebProxy.exe` sürecini allowlist ile başlatır.
3. WireSock `AllowedApps` satırına tarayıcıyı değil yalnız `Astral.WebProxy.exe` sürecini ekler.
4. PAC içinde seçili domainlere PROXY, diğer tüm domainlere DIRECT döndürür.

HTTPS içeriği çözülmez. Astral sertifika kurmaz, TLS MITM yapmaz ve sayfa içeriğini okumaz.

## Profil Temizle

**Profil Temizle** portable ZIP klasörünü veya seçtiğiniz uygulamaları silmez. Astral'ın ürettiği profil, WireSock/WARP çalışma state'i, bağlantı kilidi ve yönetilen proxy/PAC state'i temizlenir. WireSock Astral tarafından kurulmuşsa kaldırma akışı Windows onayı isteyebilir.

## Tanılama

**Tanılama** düğmesi redakte edilmiş bir paket üretir. Paket paylaşılırken özel anahtar, token, cookie, tam WireGuard profili veya kişisel veri eklemeyin.
