# Veresiye defteri — tasarım

Tarih: 2026-12-02 · Durum: onay bekliyor · SaaS dönüşümünün 2. parçası (6 parçadan)

## Neden

Hedef müşteri mahalle bakkalı, küçük market ve şarküteri. Bu dükkanların ürünü satın alma sebeplerinin başında
**veresiye defteri** geliyor: kâğıt defter kaybolur, okunmaz, "ne kadar borcum var?" sorusuna hemen cevap vermez,
hatırlatmak utandırır. Bugünkü uygulamada veresiye var ama bakkalın çalışma şekline uymuyor:

- Müşteri adı serbest metin: "Ayşe Hanım" ile "Ayşe hanım" iki ayrı kişi.
- Her veresiye satış ayrı bir alacak (30 gün vadeli); tahsilat o tek satışa karşı alınıyor. Bakkalda ise müşteri
  "500 ₺ bırakayım" der ve bu toplam hesaptan düşer.
- Müşterinin toplam borcu, dökümü, borç sınırı yok; alacaklar yalnız sahibe açık bir ekranda.

## Hedefler

- Müşteri kartı (ad, telefon, not, borç sınırı) ve kartın üzerinde **yürüyen bakiye**.
- Veresiye satış kayıtlı müşteriye yazılır; tahsilat müşterinin toplam borcundan düşer ve kasaya gelir olarak girer.
- Hesap dökümü (ekstre): tarih sırasıyla alışverişler (fiş no ile), ödemeler, düzeltmeler ve yürüyen bakiye;
  yazdırılabilir.
- WhatsApp hatırlatma: "Hatırlat" düğmesi telefonda WhatsApp'ı hazır mesajla açar; gönderen dükkan sahibidir.
- Borç sınırı: satış sınırı aşacaksa uyarı; yetkisi olmayan çalışan için satış durur.
- Çalışan başına yetkiler (aşağıda).
- Defter ekranı: toplam alacak, arama, en çok borcu olanlar, uzun süredir ödeme yapmayanlar.

## Hedef dışı

- Otomatik WhatsApp/SMS gönderimi (WhatsApp Business API, ücretli, Meta onayı, izin yönetimi) — sonraya.
- Faiz, taksit, vade planı.
- Müşterinin kendi borcunu görebileceği bağlantı/portal.
- Barkod, son kullanma tarihi (3. parça), yeni tasarım (4. parça).

## Anti-hedefler

- Bakiyenin hareketlerden farklı olabilmesi (elle düzenlenebilen "bakiye" alanı). Bakiye her zaman hareketlerin toplamı.
- Bir dükkanın müşterisinin başka dükkanda görünmesi (müşteri ve hareketler `IShopOwned`, sızıntı testleri genişler).
- Yetkisi olmayan çalışanın API'yi doğrudan çağırarak yetkisini aşabilmesi (kurallar sunucuda).
- Tahsilatın kasaya yazılmaması ya da iki kez yazılması.

## Yaklaşımlar

1. **Ayrı müşteri defteri (SEÇİLDİ).** `Customer` + `CustomerEntry` (hareket). Bakiye = hareketlerin toplamı; stoktaki
   "stok = hareketlerin toplamı" kuralının aynısı. Döküm doğrudan hareket listesi. Satış iptali ters kayıt düşer.
   Veresiye satışlar artık `Debt` (alacak) oluşturmaz; Borç & Alacak ekranı tedarikçi borçları ve elle girilen
   borç/alacaklar için kalır.
2. *Mevcut alacakları müşteriye bağlamak, tahsilatı eskiden yeniye dağıtmak.* Daha az tablo ama kısmen ödenmiş
   satışın iptali dağıtımı geri çözmeyi gerektirir; döküm dağıtılmış ödemelerden yeniden kurulur. Reddedildi.

WhatsApp için **tıkla-gönder bağlantısı** (`https://wa.me/90…?text=…`) seçildi; otomatik gönderim hedef dışı.
Yetki için **çalışan başına** kutucuklar seçildi (dükkan geneli tek ayar reddedildi: çalışanlar arasında ayrım yapılamıyor).

## Tasarım

### Veri modeli

- **`Customer`** (`IShopOwned`): `Id`, `Name` (≤60, dükkan içinde Türkçe kurallarla büyük/küçük harf duyarsız benzersiz —
  mevcut `Input.SameText` ile servis kontrol eder), `Phone` (boş olabilir; WhatsApp için), `Note`, `CreditLimit?`
  (boşsa sınırsız), `IsArchived`, `CreatedAt`.
- **`CustomerEntry`** (`IShopOwned`): `Id`, `CustomerId`, `Type` (`Sale` / `Payment` / `SaleCancel` / `Adjustment` /
  `Opening`; JSON: `Satis`, `Tahsilat`, `SatisIptal`, `Duzeltme`, `Acilis`), `Amount` (işaretli: borç +, ödeme −),
  `Date`, `Note`, `SaleId?`, `CreatedAt`, `CreatedBy`. Tahsilatın kasa kaydına bağı `CashEntry.CustomerEntryId?` ile.
- Bakiye her istekte hareketlerin toplamından hesaplanır (SQL `SUM`, müşteri başına `GROUP BY`); ayrı bakiye sütunu yok.
  *Claude'un kararı:* bir bakkalın yüzlerce müşterisi, binlerce hareketi için yeterince hızlı; gerekirse sonra
  önbellek sütunu eklenir.
- `Sale.CustomerId?`: veresiye satışın müşterisi. `Sale.Customer` (serbest metin) fişte gösterilmek için kalır ve
  veresiyede müşterinin adıyla doldurulur. Nakit/kart satışta müşteri seçmek isteğe bağlıdır ama bakiyeye yazılmaz.
- **Yetkiler**: `User.Permissions` (bayrak enum, metin olarak saklanır): `CreditSale` (veresiye yazabilir),
  `CollectPayment` (tahsilat alabilir), `ViewCustomerBalances` (müşteri bakiyesini ve dökümünü görebilir),
  `ExceedCreditLimit` (sınırı aşan veresiyeyi onaylayabilir). Sahip her zaman hepsine sahiptir. Yeni çalışanda
  varsayılan: `CreditSale` + `CollectPayment`. Yetki değişince `SecurityStamp` yenilenir (açık oturum kapanır).
  JSON'da Türkçe dizi: `["VeresiyeYazar", "TahsilatAlir", "BakiyeGorur", "SinirAsar"]`.

### Kurallar

- **Veresiye satış**: `PaymentType.OnCredit` için `CustomerId` zorunlu (arşivlenmemiş, bu dükkanın müşterisi).
  Satış + `CustomerEntry(Sale, +Total, SaleId)` aynı `SaveAuditedAsync` içinde. Vade alanı kalkar.
  - Çalışanda `CreditSale` yoksa 403 "Veresiye satış yetkiniz yok."
  - Yeni bakiye `CreditLimit`'i aşıyorsa: sahip ya da `ExceedCreditLimit` yetkili çalışan isteği `allowOverLimit: true`
    ile tekrar gönderirse geçer; aksi hâlde 409 + "Bu satışla Ayşe Hanım'ın borcu 3.200 ₺ olur; sınır 3.000 ₺."
    Yetkisiz çalışana mesajın sonuna "Dükkan sahibine danışın." eklenir. Arayüz 409'da onay penceresi gösterir
    (yetkisi varsa "Yine de sat").
- **Tahsilat**: `POST /api/customers/{id}/payments {amount, date?, note?}` → `CustomerEntry(Payment, −amount)` +
  `CashEntry(Income, "Tahsilat", CustomerEntryId)`. Tutar > 0. Bakiyeden fazla tahsilata izin verilir (müşteri peşin
  bırakabilir; bakiye eksiye düşer, "alacaklı" gösterilir). *Claude'un kararı:* bakkalda "üstü kalsın, hesabıma yaz" olur.
  - `CollectPayment` yoksa 403.
- **Tahsilat iptali**: `DELETE /api/customers/{id}/payments/{entryId}` (yalnız sahip) — hareket ve bağlı kasa kaydı silinir.
  Bağlı kasa kaydı elle silinemez/düzenlenemez (mevcut `CashService.LockReason` genişler).
- **Satış iptali**: veresiye satış iptal edilince `CustomerEntry(SaleCancel, −Total, SaleId)` eklenir (silme değil;
  döküm geçmişi korunur). Bugünkü "tahsilatı varsa iptal edilemez" kuralı kalkar: ödeme satışa değil hesaba yapıldı.
- **Düzeltme / açılış**: yalnız sahip; `POST /api/customers/{id}/adjustments {amount (işaretli), note}`. Açılış borcu
  müşteri oluşturulurken isteğe bağlı `openingBalance` ile `Opening` hareketi olarak yazılır (kâğıt defterden devir).
- **Müşteri silme**: hareketi yoksa silinir; varsa yalnız arşivlenir (bakiye ≠ 0 ise arşivleme de reddedilir:
  "Önce hesabı kapatın").
- Geri alma: hepsi `SaveAuditedAsync` üzerinden; mevcut çakışma kontrolü geçerli.

### Uç noktalar

| Yöntem | Yol | Kim |
|---|---|---|
| GET | `/api/customers?q=` — liste: ad, telefon, bakiye*, sınır, son alışveriş, son ödeme* | herkes (*`BakiyeGorur` yoksa bakiye/son ödeme boş) |
| POST/PUT | `/api/customers`, `/api/customers/{id}` | sahip; çalışan yalnız **yeni müşteri ekleyebilir** (ad + telefon, sınırsız) — satış ekranında "listede yok" için |
| DELETE | `/api/customers/{id}` | sahip |
| GET | `/api/customers/{id}/statement?from=&to=` — döküm | sahip, `BakiyeGorur` |
| POST | `/api/customers/{id}/payments` | sahip, `TahsilatAlir` |
| DELETE | `/api/customers/{id}/payments/{entryId}` | sahip |
| POST | `/api/customers/{id}/adjustments` | sahip |
| PUT | `/api/users/{id}` — mevcut, `permissions` alanı eklenir | sahip |

Satış isteğine `customerId` ve `allowOverLimit` eklenir. Yanıtlar ve hata metinleri Türkçe, JSON enum değerleri Türkçe.

### WhatsApp hatırlatma

Bağlantı istemcide kurulur: `https://wa.me/<numara>?text=<mesaj>`. Numara: rakamlar alınır, `0` ile başlıyorsa
`90` + kalan, `90` ile başlıyorsa olduğu gibi; 10 haneliyse başına `90`. Geçersizse düğme pasif ("Telefon yok").
Mesaj (Türkçe, düzenlenebilir değil — *Claude'un kararı*, şablon ayarı sonraya):

> Merhaba {ad}, {dükkan adı} veresiye hesabınızda {tarih} itibarıyla {bakiye} borç görünüyor. Son ödemeniz: {tarih ya da "yok"}. İyi günler dileriz.

"Döküm" penceresinde ayrıca "Dökümü WhatsApp'la gönder": son 10 hareketin kısa listesi + bakiye. Gönderim kaydı
tutulmaz (*Claude'un kararı*: kullanıcının gerçekten Gönder'e basıp basmadığı bilinemez).

### Arayüz

- Sol menüde **Veresiye** (Satış'ın altında). Çalışan, `BakiyeGorur` yoksa listeyi bakiyesiz görür.
- Liste: üstte "Toplam alacak", "Borçlu müşteri", "30+ gündür ödeme yok" kartları; arama; sıralanabilir tablo
  (ad, telefon, bakiye, sınır doluluğu, son alışveriş, son ödeme); satır düğmeleri Tahsilat / Hatırlat / Döküm.
  Sınırı aşan ve 30+ gün ödeme yapmayan satırlar uyarı rengiyle.
- Müşteri kartı penceresi: bilgiler, sınır, bakiye, döküm tablosu, Yazdır, Düzeltme (sahip).
- Satış ekranı: "Veresiye" seçilince müşteri arama kutusu (yazdıkça liste) + "Yeni müşteri"; seçilen müşterinin
  bakiyesi ve bu satıştan sonraki bakiye (`BakiyeGorur` yoksa yalnız sınır uyarısı). Vade alanı kalkar.
- Çalışanlar sayfası: kullanıcı düzenleme formunda 4 yetki kutucuğu (yalnız çalışan rolünde).
- Pano: "Tahsil edilecek alacaklar" kartı veresiye bakiyelerini de içerir (müşteri bakiyeleri + elle girilen alacaklar).
- Bildirimler: "Mehmet Bey 45 gündür ödeme yapmadı" (sahip ve `BakiyeGorur`; 30, 60, 90 günde bir kez).
- Takvim: veresiye satışların vade satırları kalkar (vade yok).

### Mevcut veri

Yayında gerçek veri yok; yalnız deneme/örnek veri var. *Claude'un kararı:* veri taşıma yapılmaz. Mevcut veresiye
alacakları (`Debt`, `SaleId` dolu) Borç & Alacak ekranında olduğu gibi kalır ve oradan tahsil edilir; yeni veresiye
satışlar deftere yazılır. Örnek veri yükleyici yeni deftere göre yeniden yazılır (5-6 müşteri, satışlar, tahsilatlar,
bir sınır aşımı, bir 45 gündür ödemeyen). (Önceki mesajda "taşınır" demiştim; gerçek veri olmadığı için taşıma kodu
yazmak yerine bu yolu seçtim.)

### Testler

- Bakiye = hareketlerin toplamı (satış, tahsilat, iptal, düzeltme, açılış sonrası).
- Veresiye satış müşterisiz reddedilir; arşivli/başka dükkanın müşterisi reddedilir.
- Sınır: aşımda 409; sahip `allowOverLimit` ile geçer; yetkisiz çalışan `allowOverLimit` gönderse de geçemez.
- Yetkiler: her yetki kapalıyken ilgili uç nokta 403; yetki değişince açık oturum kapanır; çalışan bakiyesiz liste alır.
- Tahsilat kasaya tek gelir yazar; iptali kasa kaydını da siler; bağlı kasa kaydı elle silinemez.
- Veresiye satış iptali ters kayıt düşer, bakiye düşer; tahsilatı olan veresiye satış da iptal edilebilir.
- Geri alma: satış ve tahsilat geri alınır/yeniden uygulanır.
- Döküm: tarih sırası, yürüyen bakiye, tarih aralığı (aralık öncesi devir bakiyesi ilk satırda).
- Sızıntı testlerine müşteri, hareket, tahsilat, döküm uç noktaları eklenir.
- WhatsApp numara biçimlendirmesi (JS saf fonksiyon) — arayüz testi altyapısı yok; *Claude'un kararı:* aynı kural
  sunucuda da `CustomerDto.WhatsAppNumber` olarak hesaplanıp birim testlenir, arayüz onu kullanır.

## Kurucuya bırakılanlar

Dosya/sınıf adları, sorgu biçimi, arayüz yerleşiminin ayrıntıları, örnek verinin içeriği, bildirim anahtarları.
Commit'ler mantıklı parçalara bölünür; commit ve push kullanıcıya sorulur.
