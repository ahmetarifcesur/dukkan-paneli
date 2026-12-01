# Yedekleme ve geri yükleme (PostgreSQL)

Bütün dükkanlar tek bir PostgreSQL veritabanında durur. Bu yüzden yedek **uygulamanın değil sunucunun** işidir:
uygulama içinde yedek düğmesi yok. Dükkan sahibi kendi verisini Ayarlar > "Tüm veriyi Excel'e aktar" ile indirebilir;
bu, sahibin kendi kopyasıdır, sunucu yedeğinin yerini tutmaz.

## Ne yedeklenir?

| Ne | Nerede | Nasıl |
|---|---|---|
| Veritabanı (bütün dükkanlar) | PostgreSQL, `dukkan` veritabanı | `pg_dump` (aşağıda) |
| Oturum anahtarları | `src/DukkanPaneli.Api/App_Data/keys/` | Klasörü kopyalayın. Kaybolursa herkesin oturumu düşer, veri kaybolmaz |

## Günlük yedek

`pg_dump` veritabanı çalışırken tutarlı bir anlık görüntü alır; uygulamayı durdurmak gerekmez.
`-Fc` (özel biçim) sıkıştırılmıştır ve `pg_restore` ile seçerek geri yüklenebilir.

Şifreyi komut satırına yazmayın. PostgreSQL'in parola dosyasını kullanın:
- **Windows:** `%APPDATA%\postgresql\pgpass.conf`
- **Linux:** `~/.pgpass` (`chmod 600`)

Satır biçimi: `localhost:5432:dukkan:dukkan:<şifre>`

### Windows (Görev Zamanlayıcı)

`C:\DukkanYedek\yedek.ps1`:

```powershell
$hedef = "C:\DukkanYedek"
$dosya = Join-Path $hedef ("dukkan-" + (Get-Date -Format "yyyy-MM-dd") + ".dump")
& "C:\Program Files\PostgreSQL\17\bin\pg_dump.exe" -h localhost -U dukkan -Fc -f $dosya dukkan
# 30 günden eski yedekleri sil
Get-ChildItem $hedef -Filter "dukkan-*.dump" | Where-Object LastWriteTime -lt (Get-Date).AddDays(-30) | Remove-Item
```

Görevi oluşturun (her gece 03:00):

```powershell
schtasks /Create /TN "Dukkan yedek" /SC DAILY /ST 03:00 /TR "powershell -NoProfile -ExecutionPolicy Bypass -File C:\DukkanYedek\yedek.ps1"
```

### Linux (cron)

```bash
# crontab -e
0 3 * * * pg_dump -h localhost -U dukkan -Fc -f /var/backups/dukkan/dukkan-$(date +\%F).dump dukkan && find /var/backups/dukkan -name 'dukkan-*.dump' -mtime +30 -delete
```

### Yedeği başka yere kopyalayın

Aynı diskteki yedek disk bozulmasına karşı korumaz. Günlük dosyayı ayrıca bir bulut depolamaya ya da başka
bir makineye kopyalayın (ör. `rclone copy`). Yayına almadan önce bunu kurun.

## Geri yükleme

1. Uygulamayı durdurun.
2. Mevcut veritabanının da bir yedeğini alın (geri dönüş yolu kalsın).
3. Geri yükleyin:

```powershell
& "C:\Program Files\PostgreSQL\17\bin\pg_restore.exe" -h localhost -U dukkan -d dukkan --clean --if-exists "C:\DukkanYedek\dukkan-2026-12-01.dump"
```

4. Uygulamayı başlatın. Yedek daha eski bir şemadaysa, açılışta migration'lar otomatik uygulanır.

### Tek bir dükkanı geri getirmek

Yedek bütün dükkanları içerir; tek dükkanın verisini geri yüklemek için yedeği **ayrı bir veritabanına** açıp
(`createdb dukkan_geri` + `pg_restore -d dukkan_geri …`) o dükkanın satırlarını (`"ShopId" = …`) elle taşımak gerekir.
Bu nadir bir işlem; tüm veritabanını geri yüklemek diğer dükkanların son değişikliklerini siler.

## Ayda bir deneyin

Hiç geri yüklenmemiş bir yedek, çalıştığı bilinmeyen bir yedektir. Ayda bir, son yedeği ayrı bir veritabanına
geri yükleyip uygulamayı ona bağlayarak açın.
