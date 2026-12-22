using System.Collections.Generic;
using System.Linq;

namespace KartOnar
{
    /// <summary>Taramadaki tek kontrolün başladığını (Satir null) veya sonucunu bildirir.</summary>
    public readonly struct TaramaAdimi
    {
        public string Kimlik { get; }
        public string Ad { get; }
        public TeshisSatiri Satir { get; }
        public bool Basladi => Satir == null;

        public TaramaAdimi(string kimlik, string ad)
        {
            Kimlik = kimlik;
            Ad = ad;
            Satir = null;
        }

        public TaramaAdimi(TeshisSatiri satir)
        {
            Kimlik = satir.Kimlik;
            Ad = satir.Ad;
            Satir = satir;
        }
    }

    internal enum SatirHali { Bekliyor, KontrolEdiliyor, Sonuclu }

    /// <summary>Listedeki bir satır. Yeniden taramada Sonuc, yenisi gelene kadar eski sonucu taşır.</summary>
    internal sealed class CanliSatir
    {
        public string Kimlik { get; }
        public string Ad { get; }
        public KontrolBolumu Bolum { get; }
        public SatirHali Hal { get; }
        public TeshisSatiri Satir { get; }
        public bool KartBekliyor => Satir?.KartBekliyor == true;
        public string Mesaj => KartBekliyor ? "Kartını USB kablosuyla bağla." : Satir?.Sonuc.Mesaj ?? "";
        public bool OnarGorunur => !KartBekliyor && Satir?.Kontrol?.Onarilabilir == true;

        public string Rozet
        {
            get
            {
                if (Hal == SatirHali.Bekliyor) return "○ Bekliyor";
                if (Hal == SatirHali.KontrolEdiliyor) return "↻ Kontrol ediliyor";
                if (KartBekliyor) return "◷ Kart bekleniyor";
                switch (Satir.Sonuc.Durum)
                {
                    case Durum.Tamam: return "✓ Tamam";
                    case Durum.Hata: return "× Hata";
                    case Durum.Bilgi: return "• Bilgi";
                    default: return "! Uyarı";
                }
            }
        }

        public CanliSatir(TeshisSatiri satir) : this(satir.Kimlik, satir.Ad, satir.Bolum, SatirHali.Sonuclu, satir) { }

        public CanliSatir(string kimlik, string ad, KontrolBolumu bolum, SatirHali hal, TeshisSatiri satir = null)
        {
            Kimlik = kimlik;
            Ad = ad;
            Bolum = bolum;
            Hal = hal;
            Satir = satir;
        }
    }

    /// <summary>
    /// Süren taramanın satırları ve sayacı. Satır sırası tarama boyunca değişmez;
    /// önem sırasını tarama bitince TeshisGorunumu verir.
    /// </summary>
    internal sealed class CanliTeshis
    {
        private readonly List<CanliSatir> satirlar;
        private readonly HashSet<string> planlanan = new HashSet<string>(Kontroller.TaramaSatirlari.Select(t => t.Kimlik));
        private readonly HashSet<string> biten = new HashSet<string>();

        public IReadOnlyList<CanliSatir> Satirlar => satirlar;
        public string Sayac => $"{biten.Count}/{planlanan.Count} kontrol edildi";

        public CanliTeshis(IEnumerable<TeshisSatiri> onceki = null)
        {
            var eski = (onceki ?? Enumerable.Empty<TeshisSatiri>()).ToArray();
            satirlar = new TeshisGorunumu(eski).Satirlar.Select(s => new CanliSatir(s)).ToList();
            // "Sistem" yalnız bilgi verir ve sonuç listesinde yer almaz; sayaca girer, satır açmaz.
            satirlar.AddRange(Kontroller.TaramaSatirlari
                .Where(t => t.Kimlik != "sistem" && eski.All(s => s.Kimlik != t.Kimlik))
                .Select(t => new CanliSatir(t.Kimlik, t.Ad, t.Bolum, SatirHali.Bekliyor)));
        }

        /// <summary>Değişen satırı döndürür. Listede yeri olmayan kontrol yalnız sayacı etkiler ve null döner.</summary>
        public CanliSatir Uygula(TaramaAdimi adim)
        {
            planlanan.Add(adim.Kimlik);
            if (!adim.Basladi) biten.Add(adim.Kimlik);
            int i = satirlar.FindIndex(s => s.Kimlik == adim.Kimlik);
            if (i < 0)
            {
                // Önceki taramada gizlenen portta yeni bir hata varsa hemen göster.
                if (adim.Kimlik != "port" || !TeshisGorunumu.Listede(adim.Kimlik, adim.Satir)) return null;
                var port = new CanliSatir(adim.Satir);
                satirlar.Add(port);
                return port;
            }
            var eski = satirlar[i];
            return satirlar[i] = adim.Basladi
                ? new CanliSatir(eski.Kimlik, eski.Ad, eski.Bolum, SatirHali.KontrolEdiliyor, eski.Satir)
                : new CanliSatir(adim.Satir);
        }
    }
}
