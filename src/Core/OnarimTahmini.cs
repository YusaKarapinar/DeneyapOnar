using System;
using System.Collections.Generic;
using System.Linq;

namespace KartOnar
{
    /// <summary>
    /// Onarımın bütününün ne zaman biteceğini kestirir. Kalan indirmeyi ölçülen hızla, kalan kurulumu
    /// ölçülmüş sürelerle hesaplar. Biten adımlar bu bilgisayarın ne kadar yavaş olduğunu gösterir.
    /// </summary>
    internal sealed class OnarimTahmini
    {
        private readonly struct AdimYuku
        {
            internal readonly long Bayt;
            internal readonly double KurulumSn;
            internal readonly bool KartPaketi;

            internal AdimYuku(long bayt, double kurulumSn, bool kartPaketi = false)
            {
                Bayt = bayt;
                KurulumSn = kurulumSn;
                KartPaketi = kartPaketi;
            }
        }

        // Boş bir bilgisayardaki tam onarımın günlüğünden, 2026-12-23. Paket sürümü değişince yaklaşık kalır.
        // deneyap:esp32 kurulumu, atlanan araçlar çıkınca kalan boyutla orantılanmıştır.
        private static readonly Dictionary<string, AdimYuku> yukler = new Dictionary<string, AdimYuku>
        {
            ["CP210x"] = new AdimYuku(0, 1),
            ["CH340"] = new AdimYuku(0, 1),
            ["arduino-ide"] = new AdimYuku(169000000, 30),
            ["deneyap:esp32"] = new AdimYuku(706000000, 105, kartPaketi: true),
            ["arduino:avr"] = new AdimYuku(64000000, 35, kartPaketi: true),
            ["kutuphaneler"] = new AdimYuku(0, 16)
        };

        // Bu kadar süre yeni bayt gelmezse adımın indirmesi bitmiş veya önbellekten karşılanmıştır.
        private static readonly TimeSpan IndirmeSessizligi = TimeSpan.FromSeconds(20);
        // Sürücü gibi küçük dosyaların hızı büyük paketler için ölçü değildir.
        private const long OlculenDosya = 5000000;

        private readonly object kilit = new object();
        private AdimYuku yuk;
        private IReadOnlyList<string> kalanlar = Array.Empty<string>();
        private DateTime baslangic, sonIndirme;
        private long biten, suren;
        private TimeSpan bitenSure, surenSure;
        private bool boyutBilinmiyor;
        private double? hiz;
        private double olculenKurulum, beklenenKurulum;

        private static AdimYuku Yuk(string kimlik) =>
            kimlik != null && yukler.TryGetValue(kimlik, out var y) ? y : default;

        internal void Basla(OnarimAdimi adim, DateTime simdi)
        {
            lock (kilit)
            {
                // Kısa adımların süresi bilgisayarın hızını göstermez.
                if (yuk.KurulumSn >= 15)
                {
                    olculenKurulum += KurulumdaGecen(simdi);
                    beklenenKurulum += yuk.KurulumSn;
                }
                yuk = Yuk(adim.Kimlik);
                kalanlar = adim.Kalanlar;
                baslangic = sonIndirme = simdi;
                biten = suren = 0;
                bitenSure = surenSure = TimeSpan.Zero;
                boyutBilinmiyor = false;
            }
        }

        internal void Indirme(IndirmeDurumu durum, DateTime simdi)
        {
            lock (kilit)
            {
                // Yarım kalan aktarım başka kaynaktan baştan başlar; baytı sayılmaz, süresi sayılır.
                if (durum.Gecen < surenSure) bitenSure += surenSure;
                sonIndirme = simdi;
                boyutBilinmiyor = !durum.Toplam.HasValue;
                if (durum.Hiz.HasValue && durum.Toplam >= OlculenDosya && durum.Gecen.TotalSeconds >= 2)
                    hiz = hiz.HasValue ? hiz * 0.95 + durum.Hiz * 0.05 : durum.Hiz;
                if (durum.Son)
                {
                    biten += durum.Alinan;
                    bitenSure += durum.Gecen;
                    suren = 0;
                    surenSure = TimeSpan.Zero;
                }
                else
                {
                    suren = durum.Alinan;
                    surenSure = durum.Gecen;
                }
            }
        }

        private double KurulumdaGecen(DateTime simdi) =>
            Math.Max(0, (simdi - baslangic - bitenSure - surenSure).TotalSeconds);

        private bool IndirmeBitti(DateTime simdi) =>
            (suren == 0 || boyutBilinmiyor) && simdi - sonIndirme >= IndirmeSessizligi;

        /// <summary>Büyük indirme kaldıysa ve hız henüz ölçülmediyse null döner.</summary>
        internal TimeSpan? Kalan(DateTime simdi)
        {
            lock (kilit)
            {
                long bayt = IndirmeBitti(simdi) ? 0 : Math.Max(0, yuk.Bayt - biten - suren);
                bayt += kalanlar.Sum(k => Yuk(k).Bayt);
                if (bayt > 0 && !hiz.HasValue) return null;

                // Onay penceresinde beklenen süre de ölçüme girebilir; bu yüzden katsayı sınırlıdır.
                double katsayi = beklenenKurulum > 0
                    ? Math.Max(0.5, Math.Min(3, olculenKurulum / beklenenKurulum)) : 1;
                double buAdim = yuk.KurulumSn * katsayi;
                double sn = Math.Max(buAdim * 0.1, buAdim - KurulumdaGecen(simdi)) +
                    kalanlar.Sum(k => Yuk(k).KurulumSn) * katsayi;
                if (bayt > 0) sn += bayt / Math.Max(50000, hiz.Value);
                return TimeSpan.FromSeconds(sn);
            }
        }

        internal string Metin(DateTime simdi)
        {
            var kalan = Kalan(simdi);
            return kalan == null ? "Kalan süre hesaplanıyor…"
                : kalan.Value.TotalMinutes <= 1 ? "Tümünün bitmesine 1 dakikadan az"
                : $"Tümünün bitmesine yaklaşık {(int)Math.Ceiling(kalan.Value.TotalMinutes)} dk";
        }

        /// <summary>Kart paketinin indirmesi bitince uzun süren açma aşamasını adım başlığına ekler.</summary>
        internal string AsamaEki(DateTime simdi)
        {
            lock (kilit) return yuk.KartPaketi && biten > 0 && IndirmeBitti(simdi) ? " · dosyalar açılıyor" : "";
        }
    }
}
