# Eğitmen log kutusu

Node.js 24 ile depo kökünden çalıştırın.

```sh
cd tools/log-kutusu
npm ci
npm test
npx wrangler login
npx wrangler kv namespace create LOGS
# Dönen id değerini wrangler.toml içindeki sıfırların yerine yazın.
npx wrangler secret put EGITMEN_ANAHTARI
npx wrangler deploy
cd ../..
# manifest.json içindeki logUrl alanına dağıtımın HTTPS kök adresini yazın.
python scripts/msi-hazirla.py
dotnet build -c Release
```

Her `wrangler deploy` sonrasında canlı kutuyu deneyin. Betik yedi gün sonra silinen “DUMAN” adlı tek bir kayıt bırakır, öğrenci günlüklerini indirmez.

```sh
python tools/log-kutusu/duman.py https://kartonar-log.HESAP.workers.dev
```

Güçlü, rastgele eğitmen anahtarını yalnız Wrangler istemine girin. Worker ana sayfasında kodla tek log açılır. Eğitmen anahtarı sekmenin sessionStorage alanında tutulur. Liste son 50 kaydı ve ayrı bir bölümde son 50 otomatik günlüğü gösterir. “Hepsini indir (zip)” tüm kayıtları alır. Büyük arşivler için aşağıdaki komut anahtarı sorar ve mevcut dosyaları atlar.

```sh
python tools/log-kutusu/indir.py https://kartonar-log.HESAP.workers.dev
```

Arşiv `~/KartOnarLoglar/<UTC tarihi>/<PC>-<KOD>.log` altındadır. Kayıtta atölye numarası ve kurulum kimliği varsa ad `PC12-<PC>-<kimliğin ilk 8 karakteri>-<KOD>.log` olur. Böylece aynı numarayı veya Windows adını taşıyan bilgisayarların kayıtları karışmaz. Ham loglar kişisel bilgi içerebilir. Arşive erişimi sınırlayın. Kodu bilen herkes kaydı yedi gün okuyabilir. KV çoğaltması nedeniyle yeni kod başka bir bölgede hemen görünmeyebilir.

[Rate Limiting](https://developers.cloudflare.com/workers/runtime-apis/bindings/rate-limit/) yalnız 10 ve 60 saniyeyi destekler. IP başına yükleme ve okuma için ayrı ayrı dakikada 60 istek sınırı uygulanır. Geçerli biçimdeki kodlar, kayıt bulunmasa da sayılır. Geçerli eğitmen anahtarıyla yapılan okumalar bu sınırdan muaftır. [KV aynı anahtara saniyede bir yazımla sınırlıdır](https://developers.cloudflare.com/kv/platform/limits/). Eşzamanlı sınıf yüklemelerinde sayaç kaybını önlemek için tek SQLite Durable Object kodu ayırır, son 10 dakikada IP başına 60 ve UTC gününde toplam 500 kabul sınırı uygular. Paketinde `otomatik: true` bulunan kayıtlar için sınır IP başına 40, günde 350'dir. Böylece destek kodları ve elle paylaşım yer bulur. KV yazımı başarısız olursa ayrılan hak yine sayılır. Log gövdesi ve liste metadatası yalnız KV'de 7 gün saklanır. Wrangler ilk dağıtımda nesneyi otomatik oluşturur.

Paketteki `otomatik` (doğru/yanlış), `numara` (1–999), `kimlik` (32 onaltılık karakter) ve tünel kaydındaki `bitis` (Unix saniyesi) alanları isteğe bağlıdır. Numarasız eski kayıtlar geçerlidir. Bu alanları tanımayan eski worker kaydı yine saklar, ancak `/liste` sonucunda ve sayfada göstermez. `scripts/baglan.py` alanları kaydın kendisinden okur, bu nedenle eski worker ile de çalışır. `scripts/gecmis.py` otomatik kayıtları eski worker'da adlarından (`PC-12-otomatik`) tanır, elle gönderilenleri ise ancak yeni worker'da bulur.
