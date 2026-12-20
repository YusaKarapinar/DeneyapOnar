using System.Collections.Generic;
using System.Linq;

namespace KartOnar
{
    internal enum AnaIslem { Tara, Onar, IdeAc }

    internal sealed class TeshisGorunumu
    {
        public TeshisSatiri[] Satirlar { get; }
        public string Baslik { get; }
        public string Ozet { get; }
        public string Dugme => Islem == AnaIslem.Onar ? "⚒  Hepsini onar" : Islem == AnaIslem.IdeAc ? "▶  IDE’yi aç" : "↻  Yeniden tara";
        public AnaIslem Islem { get; }
        public static bool Bekliyor(TeshisSatiri s) =>
            s.Kimlik == "port" && s.Sonuc.TopluAtlamaNedeni == PortKontrol.KartYok;

        private static int Sira(TeshisSatiri s) =>
            Bekliyor(s) || s.Sonuc.Durum == Durum.Uyari ? 1 : s.Sonuc.Durum == Durum.Hata ? 0 : 2;

        public TeshisGorunumu(IEnumerable<TeshisSatiri> satirlar)
        {
            Satirlar = satirlar.Where(s => s.Sonuc.Durum != Durum.Bilgi).OrderBy(Sira).ToArray();
            int hata = Satirlar.Count(s => Sira(s) == 0);
            int onar = Satirlar.Count(s => s.TopluUygun);
            int uyari = Satirlar.Count(s => s.Sonuc.Durum == Durum.Uyari);
            int hazir = Satirlar.Count(s => s.Sonuc.Durum == Durum.Tamam);
            bool kart = Satirlar.Any(Bekliyor);
            Ozet = $"{hazir} kontrol tamamlandı" + (hata > 0 ? $" · {hata} hata" : "") +
                (uyari > 0 ? $" · {uyari} uyarı" : "") + (kart ? " · 1 bağlantı bekleniyor" : "");
            if (onar > 0)
            {
                Baslik = $"{hata} sorun bulundu";
                Ozet += $" · {onar} bileşen onarılacak";
                Islem = AnaIslem.Onar;
            }
            else if (hata + uyari > 0 || Satirlar.Length == 0) Baslik = "Kontrol gerekiyor";
            else if (kart) Baslik = "Kart bekleniyor";
            else
            {
                Baslik = "Her şey hazır";
                Islem = AnaIslem.IdeAc;
            }
        }
    }
}
