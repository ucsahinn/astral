# Astral Güvenlik Sınırları

Astral'ın güvenlik hedefi, seçili hedefler dışında kalan trafiği kapsam dışında bırakmaktır. Bu nedenle sistem geneli VPN, tüm tarayıcı tüneli veya kalıcı proxy aracı gibi davranmaz.

## Trafik Kapsamı

- Uygulama hedefleri WireSock `AllowedApps` satırına dar kapsamla yazılır.
- Web hedefleri için `chrome.exe`, `msedge.exe`, `firefox.exe`, `brave.exe`, `opera.exe`, `vivaldi.exe` gibi genel tarayıcı süreçleri `AllowedApps` içine eklenmez.
- Web hedeflerinde yalnız `Astral.WebProxy.exe` WireSock kapsamına girer.
- WebProxy tek-file executable olarak yayımlanır. İmzalı pakette kullanım öncesinde yönetici ACL'li, reparse-point korumalı oturum staging alanına kopyalanır, imzası yeniden doğrulanır ve portable kaynak yerine bu kopyadan çalıştırılır. İmzasız pakette portable klasördeki dosya doğrudan çalıştırılır; bu yüzden klasör yalnız güvenilir hesapların yazabildiği bir yerde tutulmalıdır. .NET bundle native extraction kökü miras alınmış `%TEMP%` yerine aynı korumalı oturum alanına zorlanır.
- WebProxy `CONNECT` isteklerini yalnız 443, 2053, 2083, 2087, 2096 ve 8443 portlarına kabul eder.
- `ProgramData\Astral` yönetici olmayan bir hesap tarafından önceden açılmışsa içeriğine güvenilmez; `ProgramData\Astral.untrusted-*` adıyla kenara alınır ve yeni klasör açılır. Kenara alınan klasör otomatik silinmez.
- Windows açılışında başlatma açıksa zamanlanmış görev `Astral.exe` dosyasını izin penceresi olmadan yönetici yetkisiyle açar. Bu dosyayı değiştirebilen bir program aynı yetkiyi kazanabilir; bu, aynı kullanıcıyla çalışan yükseltilmemiş programları da kapsar. Seçenek kapalı gelir; açılacaksa klasör `Program Files` gibi yalnız yöneticilerin yazabildiği bir yerde tutulmalı ve klasör silinmeden önce kapatılmalıdır.
- PAC kuralı seçili domainlerde PROXY, diğer tüm domainlerde DIRECT döndürür.
- `Astral.WebProxy`, PAC ile kendisine gelen seçili hedefleri önce Cloudflare DNS-over-HTTPS ile çözer; sistem DNS'i yalnızca yedektir. Türkiye'de ISP DNS'i engelli alan adlarına herkese açık bir engel sunucusu IP'si döndürdüğü için sistem DNS'i önce kullanılırsa trafik engel sunucusuna gider. Proxy WireSock `AllowedApps` içinde olduğundan DoH sorgusu da tünelden çıkar; seçili olmayan alan adları proxy'ye hiç gelmez. (v2.2.45, kullanıcı onayıyla; önceki davranış v2.2.32'de sistem DNS'iydi.)
- Eski ayarlarda kalan özel hedef alanları yeni sürümde route planına taşınmaz.
- WireSock `-lac` scoped sanal ağ arayüzü modu yalnız uygulama kapsamı gereken hedeflerde açılır. Web-only seçimlerde sanal adaptör açılmaz; yalnız `Astral.WebProxy.exe` `AllowedApps` kapsamına girer ve seçili olmayan domainler PAC tarafında `DIRECT` kalır.

## TLS ve İçerik

- TLS MITM yoktur.
- Sertifika kurulmaz.
- HTTPS içeriği okunmaz veya çözülmez.
- Proxy sadece CONNECT host, HTTP Host ve domain allowlist kararını verir.

## Hedef Seçimi

- Kullanıcı yalnız hazır hedef kartlarını seçer.
- Seçim bağlantı başlamadan önce yapılır ve bağlantı açıkken kilitlenir.
- `TargetRegistry` desteklenmeyen veya eski ID'leri route planına almaz.
- Web hedefleri sadece kendi domain allowlist'iyle proxy edilir.

## İkili Dosyalar

- WireSock resmi kurucu hash, Authenticode imzası, yayıncı ve sürüm bilgisiyle doğrulanır.
- wgcf sabit SHA-256 özetiyle doğrulanır.
- Güncelleme paketi GitHub release yolu, asset digest, `.sha256.txt` ve manifest eşleşmesiyle doğrulanır.
- Yükseltilmiş Astral süreci uzaktan medya yüklemez. Release paketi optimize edilmiş yerel H.264 arka plan videosunu içerir; paketli varlık bulunamaz veya açılamazsa nötr arka plan kullanılır. Windows azaltılmış hareket tercihinde video ve hareketli durum vurguları devre dışı bırakılır.

## Log ve Tanılama

Loglarda şunlar yazılmamalıdır:

- WireGuard private key.
- Token, cookie veya credential.
- Tam hassas WireGuard profili.
- Kullanıcının gereksiz kişisel verisi.

Debug tanılama isteğe bağlıdır. Normal tanılama paketi hafif tutulur ve redaksiyon uygular.
`wgcf` gibi yardımcı araçların hata çıktıları exception ve log yoluna girmeden önce kısaltılır ve anahtar/token/cookie/Authorization benzeri değerler redakte edilir.

## Rollback

PAC/proxy state'i uygulanmadan önce Astral sahiplik marker'ı ile state dosyasına alınır. Bağlantı kesilince, hata alınca, WireSock beklenmedik kapanınca veya uygulama kapanınca restore akışı çalışır. Kullanıcı veya policy bu sırada proxy ayarını değiştirmişse Astral yalnız kendi uyguladığı PAC değerini geri alır.

## Sınırlar

- Presetler erişim durumunu garanti etmez.
- PAC tarayıcı isteklerine özel bearer kimliği ekleyemediği için loopback WebProxy ayrı bir istemci token'ı doğrulamaz. Aynı makinedeki başka bir süreç aktif proxy portunu bulursa yalnız mevcut domain allowlist'i ve HTTP/80-CONNECT/443 sınırı içinde proxyyi kullanabilir veya kapasiteyi tüketmeye çalışabilir; public-IP, authority, header deadline, bağlantı sınırı ve ortak idle-timeout kontrolleri etkiyi sınırlar. Process-bound WFP/broker yetkilendirmesi ayrı bir mimari değişiklik olarak değerlendirilmelidir.
- Browser policy, DoH, QUIC, UDP/WebRTC veya manuel proxy ayarları davranışı etkileyebilir.
- Kurumsal proxy/PAC ortamlarında kullanıcı ek doğrulama yapmalıdır.
