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
        public static bool Listede(string kimlik, TeshisSatiri satir) =>
            kimlik != "port" || (satir != null && !satir.KartBekliyor && satir.Sonuc.Durum != Durum.Tamam);

        public static string Baglanti(TeshisSatiri port)
        {
            if (port == null) return "Kart denetleniyor…";
            if (port.KartBekliyor) return "Kart bağlı değil";
            if (port.Sonuc.SurucuEksik) return "Sürücü gerekli";
            if (port.Sonuc.Durum != Durum.Tamam) return "Bağlantı hatası";
            var adlar = port.Sonuc.PortAdlari;
            if (adlar == null || adlar.Length == 0) return "Kart bağlı";
            return adlar[0] + (adlar.Length > 1 ? $" +{adlar.Length - 1}" : "") + " · Bağlı";
        }

        private static int Sira(TeshisSatiri s) =>
            s.Sonuc.Durum == Durum.Uyari ? 1 : s.Sonuc.Durum == Durum.Hata ? 0 : 2;

        public TeshisGorunumu(IEnumerable<TeshisSatiri> satirlar)
        {
            Satirlar = satirlar.Where(s => s.Sonuc.Durum != Durum.Bilgi && Listede(s.Kimlik, s)).OrderBy(Sira).ToArray();
            int hata = Satirlar.Count(s => Sira(s) == 0);
            int onar = Satirlar.Count(s => s.TopluUygun);
            int uyari = Satirlar.Count(s => s.Sonuc.Durum == Durum.Uyari);
            int hazir = Satirlar.Count(s => s.Sonuc.Durum == Durum.Tamam);
            Ozet = $"{hazir} kontrol tamamlandı" + (hata > 0 ? $" · {hata} hata" : "") +
                (uyari > 0 ? $" · {uyari} uyarı" : "");
            if (onar > 0)
            {
                Baslik = $"{hata} sorun bulundu";
                Ozet += $" · {onar} bileşen onarılacak";
                Islem = AnaIslem.Onar;
            }
            else if (hata + uyari > 0 || Satirlar.Length == 0) Baslik = "Kontrol gerekiyor";
            else
            {
                Baslik = "Sistem hazır";
                Islem = AnaIslem.IdeAc;
            }
        }
    }
}
