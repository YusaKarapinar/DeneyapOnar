using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.Serialization;
using System.Text;

namespace KartOnar
{
    internal enum OtomatikSonuc { Yok, Ertelendi, Bekliyor, Gonderildi }

    /// <summary>
    /// Pencerenin açılışından kapanışına kadar tutulan günlükleri tek kayıtta log kutusuna gönderir.
    /// Kuyruk dizinindeki işaret dosyası hangi günlüklerin beklediğini tutar; ham metin yalnız logs altındadır.
    /// İşaret, pencere açıkken kilitli kalır. Uygulama yarıda kesilirse kilit düşer ve sonraki açılış gönderir.
    /// </summary>
    internal sealed class OtomatikGonderim : IDisposable
    {
        internal const string Uzanti = ".otomatik";
        /// <summary>42 bilgisayarın kutunun günlük 500 kaydını doldurmaması için bilgisayar başına sınır.</summary>
        internal const int GunlukSinir = 5;
        /// <summary>Kutu IP başına sınırı on dakikalık pencerede sayar.</summary>
        internal static readonly TimeSpan RedArasi = TimeSpan.FromMinutes(10);
        private const int DefterSiniri = 50;

        private readonly string logs, kuyruk, defter;
        private readonly Func<ILogAktarici> aktarici;
        private readonly Func<AtolyeBilgisi> atolye;
        private readonly Func<GizlenecekAdlar> adlar;
        private readonly Func<string> windows;
        private readonly Func<DateTime> simdiUtc;
        private readonly string surum;
        private readonly object kilit = new object();
        private FileStream isaret;
        private string sonEklenen;
        private bool birakildi;

        public bool Etkin { get; }
        public string Bilgi => Etkin
            ? "Günlükler eğitmenine otomatik gönderilir. Windows kullanıcı adı ve bilgisayar adı gizlenir."
            : "Bu sürümde günlükler otomatik gönderilmez.";

        public OtomatikGonderim(string kok, string surum, string logUrl, Func<ILogAktarici> aktarici,
            Func<AtolyeBilgisi> atolye, Func<GizlenecekAdlar> adlar, Func<string> windows, Func<DateTime> simdiUtc = null)
        {
            logs = Path.Combine(kok, "logs");
            kuyruk = Path.Combine(kok, "kuyruk");
            defter = Path.Combine(logs, "otomatik-gonderilenler.json");
            this.surum = surum;
            this.aktarici = aktarici;
            this.atolye = atolye;
            this.adlar = adlar;
            this.windows = windows;
            this.simdiUtc = simdiUtc ?? (() => DateTime.UtcNow);
            Etkin = SurumEtkin(surum) && LogGonderimi.Adres(logUrl);
        }

        /// <summary>Yerel ve CI derlemeleri 0.0.0 sürümünü taşır; gerçek kutuya kayıt bırakmaz.</summary>
        internal static bool SurumEtkin(string surum) =>
            !string.IsNullOrWhiteSpace(surum) && surum.TrimStart('v').Split('-', '+')[0] != "0.0.0";

        /// <summary>Pencerenin açtığı günlüğü gönderilecekler arasına yazar. Aynı yol yinelenebilir.</summary>
        public void OturumEkle(string logYolu)
        {
            if (!Etkin || logYolu == null) return;
            var ad = Path.GetFileName(logYolu);
            lock (kilit)
            {
                if (birakildi || ad == sonEklenen) return;
                if (isaret == null)
                {
                    var yol = Path.Combine(kuyruk, ad + Uzanti);
                    Yollar.BaglantiEngelle(yol);
                    isaret = new FileStream(yol, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                }
                var veri = Encoding.ASCII.GetBytes(ad + "\n");
                isaret.Write(veri, 0, veri.Length);
                isaret.Flush(true);
                sonEklenen = ad;
            }
        }

        /// <summary>Oturum bitti; günlükler artık gönderilebilir.</summary>
        public void Dispose()
        {
            lock (kilit)
            {
                birakildi = true;
                isaret?.Dispose();
                isaret = null;
            }
        }

        /// <summary>Bitmiş oturumları tek istekle gönderir. Aynı çağrıda ikinci deneme yapılmaz.</summary>
        public OtomatikSonuc Gonder()
        {
            if (!Etkin || !Directory.Exists(kuyruk)) return OtomatikSonuc.Yok;
            // Elle paylaşımın kilidi kullanılmaz; arka plandaki istek paylaş düğmesini engellemesin.
            var kilitYolu = Path.Combine(kuyruk, "kilit-otomatik");
            Yollar.BaglantiEngelle(kilitYolu);
            FileStream tek;
            try { tek = File.Open(kilitYolu, FileMode.OpenOrCreate, FileAccess.Write, FileShare.None); }
            catch (IOException) { return OtomatikSonuc.Ertelendi; }
            using (tek) return KilitliGonder();
        }

        private OtomatikSonuc KilitliGonder()
        {
            var simdi = simdiUtc();
            var kayitlar = Oku<OtomatikKayit>(defter);
            var isaretler = Isaretler();
            if (isaretler.Count == 0) return OtomatikSonuc.Yok;

            var gonderilen = new HashSet<string>(kayitlar.Where(k => k.oturumlar != null).SelectMany(k => k.oturumlar)
                .Concat(Oku<LogSonucu>(Path.Combine(logs, "gonderilenler.json")).Where(k => k.kod != null).Select(k => k.dosya)));
            var bekleyen = new List<KeyValuePair<string, string>>();
            foreach (var ad in isaretler.Values.SelectMany(x => x).Distinct().OrderBy(x => x, StringComparer.Ordinal))
            {
                if (gonderilen.Contains(ad)) continue;
                var metin = GunlukOku(Path.Combine(logs, ad));
                if (metin != null && Degerli(metin)) bekleyen.Add(new KeyValuePair<string, string>(ad, metin));
            }

            var kalan = new HashSet<string>(bekleyen.Select(b => b.Key));
            if (bekleyen.Count > 0)
            {
                bool Yakin(OtomatikKayit k) => k.kod == null && Zaman(k) is DateTime z && z <= simdi && simdi - z < RedArasi;
                if (kayitlar.Any(Yakin) ||
                    kayitlar.Count(k => k.kod != null && Zaman(k)?.Date == simdi.Date) >= GunlukSinir)
                {
                    Temizle(isaretler, kalan);
                    return OtomatikSonuc.Ertelendi;
                }
                var json = Hazirla(bekleyen, out var alinan);
                var kayit = new OtomatikKayit { zaman = simdi.ToString("o", CultureInfo.InvariantCulture) };
                try
                {
                    var hedef = aktarici();
                    kayit.kod = LogGonderimi.SonucOku(hedef.Gonder(json), hedef.KokAdres).kod;
                    kayit.sonuc = "Gönderildi";
                    kayit.oturumlar = alinan;
                }
                catch (WebException hata) when (hata.Response == null)
                {
                    Temizle(isaretler, kalan);
                    return OtomatikSonuc.Bekliyor; // İnternet yok; sonraki açılışa kalır.
                }
                catch (Exception hata) when (hata is WebException || hata is InvalidDataException || hata is SerializationException)
                {
                    kayit.sonuc = Tunel.Neden(hata);
                }
                kayitlar.Add(kayit);
                // İşaretler defterden sonra silinir; arada kesilirse defter ikinci gönderimi önler.
                LogKuyrugu.Sakla(defter, LogGonderimi.Yaz(kayitlar.Skip(Math.Max(0, kayitlar.Count - DefterSiniri)).ToList()));
                if (kayit.kod != null) kalan.ExceptWith(alinan);
                Temizle(isaretler, kalan);
                return kayit.kod == null ? OtomatikSonuc.Bekliyor : OtomatikSonuc.Gonderildi;
            }
            Temizle(isaretler, kalan);
            return OtomatikSonuc.Yok;
        }

        private static DateTime? Zaman(OtomatikKayit k) => DateTime.TryParse(k.zaman, CultureInfo.InvariantCulture,
            DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var z) ? z : (DateTime?)null;

        private static List<T> Oku<T>(string yol)
        {
            Yollar.BaglantiEngelle(yol);
            if (!File.Exists(yol)) return new List<T>();
            try { return LogGonderimi.Oku<List<T>>(File.ReadAllBytes(yol))?.Where(k => k != null).ToList() ?? new List<T>(); }
            catch (SerializationException) { return new List<T>(); }
        }

        /// <summary>Açık bir pencerenin işareti kilitlidir ve atlanır.</summary>
        private Dictionary<string, string[]> Isaretler()
        {
            var sonuc = new Dictionary<string, string[]>();
            foreach (var yol in Directory.GetFiles(kuyruk, "*" + Uzanti))
            {
                Yollar.BaglantiEngelle(yol);
                try
                {
                    using (var akim = new FileStream(yol, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                    using (var okuyucu = new StreamReader(akim, Encoding.ASCII))
                        sonuc[yol] = okuyucu.ReadToEnd().Split('\n').Where(Oturum.OturumLogu).ToArray();
                }
                catch (IOException) { }
            }
            return sonuc;
        }

        private static void Temizle(Dictionary<string, string[]> isaretler, HashSet<string> kalan)
        {
            foreach (var i in isaretler)
                if (!i.Value.Any(kalan.Contains)) File.Delete(i.Key);
        }

        private static string GunlukOku(string yol)
        {
            Yollar.BaglantiEngelle(yol);
            try { return OturumGecmisi.Oku(yol); }
            catch (FileNotFoundException) { return null; } // Saklama süresi dolmuş.
        }

        /// <summary>Sorunsuz ve işlemsiz tarama gönderilmez; kutunun kotası sorunlu bilgisayarlara kalır.</summary>
        internal static bool Degerli(string metin)
        {
            foreach (var satir in Satirlar(metin))
            {
                var teshis = Teshis(satir);
                if (teshis != null ? teshis.durum == Durum.Hata.ToString() || teshis.durum == Durum.Uyari.ToString()
                    : satir.StartsWith("KartOnar ", StringComparison.Ordinal) || // Onarımın ilk satırı
                      satir.StartsWith("Uzak destek ", StringComparison.Ordinal) ||
                      satir == GunlukSatiri.EgitmenBaglandi ||
                      satir.IndexOf(" başarısız", StringComparison.Ordinal) >= 0)
                    return true;
            }
            return false;
        }

        private static IEnumerable<string> Satirlar(string metin)
        {
            foreach (var ham in metin.Split('\r', '\n'))
            {
                if (ham.Length == 0) continue;
                TeknikGunluk.ZamanAyir(ham, out _, out var satir);
                yield return satir;
            }
        }

        private static LogPaketi.Satir Teshis(string satir)
        {
            var p = satir.Split(new[] { " | " }, 3, StringSplitOptions.None);
            return p.Length == 3 && Enum.GetNames(typeof(Durum)).Contains(p[1])
                ? new LogPaketi.Satir { ad = p[0], durum = p[1], mesaj = p[2] } : null;
        }

        private byte[] Hazirla(List<KeyValuePair<string, string>> bekleyen, out string[] alinan)
        {
            var bilgi = atolye() ?? AtolyeBilgisi.Bos;
            var gizli = adlar();
            // Eski bilgisayar adı veya silinmiş hesap yalnız günlük başlığında kalmış olabilir.
            foreach (var b in bekleyen) OtomatikGizleme.Ogren(b.Value, gizli);
            var paket = new LogPaketi
            {
                // Windows adı gönderilmez. Numara bu alanda da durur; eski kutu ayrı alanı listede göstermez.
                bilgisayar = (bilgi.Numara == null ? "Numarasiz" : "PC-" + bilgi.Numara.Value.ToString(CultureInfo.InvariantCulture)) + "-otomatik",
                surum = typeof(OtomatikGonderim).Assembly.GetName().Version.ToString(),
                commit = surum,
                windows = windows(),
                numara = bilgi.Numara,
                kimlik = bilgi.Kimlik,
                otomatik = true,
                log = "",
                teshis = new LogPaketi.Satir[0]
            };
            byte[] json = null;
            int adet = 0;
            foreach (var b in bekleyen)
            {
                var eskiLog = paket.log;
                var eskiTeshis = paket.teshis;
                // baglan.py --gecmis oturumları bu başlıktan ayırır.
                var metin = OtomatikGizleme.Gizle(b.Value, gizli).TrimEnd();
                paket.log += "--- Oturum " + b.Key + " ---\n" + metin + "\n";
                // Teşhis de gizlenmiş metinden okunur; ham metinden pakete hiçbir şey girmez.
                paket.teshis = Satirlar(metin).Select(Teshis).Where(s => s != null).GroupBy(s => s.ad).Select(g => g.Last()).ToArray();
                var aday = LogGonderimi.Yaz(paket);
                if (aday.Length > LogGonderimi.Sinir)
                {
                    if (json != null)
                    {
                        paket.log = eskiLog;
                        paket.teshis = eskiTeshis;
                        break; // Sığmayan oturum sonraki gönderime kalır.
                    }
                    json = LogGonderimi.HazirlaJson(paket);
                    adet = 1;
                    break;
                }
                json = aday;
                adet++;
            }
            alinan = bekleyen.Take(adet).Select(b => b.Key).ToArray();
            return json;
        }
    }

    public sealed class OtomatikKayit
    {
        public string zaman, kod, sonuc;
        public string[] oturumlar;
    }
}
