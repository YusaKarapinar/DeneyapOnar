using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace KartOnar
{
    public sealed class GecmisOturumu
    {
        private static readonly string[] Aylar =
        {
            "", "Ocak", "Şubat", "Mart", "Nisan", "Mayıs", "Haziran",
            "Temmuz", "Ağustos", "Eylül", "Ekim", "Kasım", "Aralık"
        };

        public string Yol { get; }
        public DateTime Baslangic { get; }
        public DateTime Bitis { get; }
        public int SorunSayisi { get; }
        public int UyariSayisi { get; }
        public bool Onarildi { get; }
        public AdimDurumu Durum { get; }
        public string AltBaslik { get; }

        public TimeSpan Sure => Bitis > Baslangic ? Bitis - Baslangic : TimeSpan.Zero;
        public string SureMetni => Sure.TotalSeconds < 1 ? "" : TeknikAdim.SureBicimle(Sure);

        public GecmisOturumu(string yol, DateTime baslangic, DateTime bitis,
            int sorunSayisi, int uyariSayisi, bool onarildi, AdimDurumu durum, string altBaslik)
        {
            Yol = yol ?? "";
            Baslangic = baslangic;
            Bitis = bitis;
            SorunSayisi = sorunSayisi;
            UyariSayisi = uyariSayisi;
            Onarildi = onarildi;
            Durum = durum;
            AltBaslik = altBaslik ?? "";
        }

        public string TarihEtiketi(DateTime simdi)
        {
            var saat = Baslangic.ToString("HH:mm", CultureInfo.InvariantCulture);
            if (Baslangic.Date == simdi.Date) return "Bugün " + saat;
            if (Baslangic.Date == simdi.Date.AddDays(-1)) return "Dün " + saat;
            return $"{Baslangic.Day} {Aylar[Baslangic.Month]} {saat}";
        }
    }

    public static class OturumGecmisi
    {
        public static IReadOnlyList<GecmisOturumu> Listele(string logDizini, string haricYol = null, int enCok = 200)
        {
            if (string.IsNullOrEmpty(logDizini) || !Directory.Exists(logDizini))
                return Array.Empty<GecmisOturumu>();
            Yollar.BaglantiEngelle(logDizini);
            var haric = string.IsNullOrEmpty(haricYol) ? null : Path.GetFullPath(haricYol);
            var dosyalar = new DirectoryInfo(logDizini).GetFiles("*.log")
                .Where(f => Oturum.OturumLogu(f.Name))
                .OrderByDescending(f => f.Name, StringComparer.OrdinalIgnoreCase);

            var sonuc = new List<GecmisOturumu>();
            foreach (var f in dosyalar)
            {
                if (sonuc.Count >= enCok) break;
                if (haric != null && string.Equals(f.FullName, haric, StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    Yollar.BaglantiEngelle(f.FullName);
                    var icerik = File.ReadAllText(f.FullName, Encoding.UTF8);
                    sonuc.Add(Ozetle(f.FullName, icerik, f.LastWriteTime));
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            return sonuc;
        }

        public static string Oku(string yol)
        {
            Yollar.BaglantiEngelle(yol);
            return File.ReadAllText(yol, Encoding.UTF8);
        }

        public static GecmisOturumu Ozetle(string yol, string icerik, DateTime dosyaZamani)
        {
            DateTime? ilk = null, son = null;
            int ilkSorun = 0, sonSorun = 0, sonUyari = 0, tarama = 0;
            bool taramaIci = false, destekAcildi = false, onarimYapildi = false;

            foreach (var k in GunlukKaydi.Oku(icerik))
            {
                if (!ilk.HasValue) ilk = k.Zaman;
                son = k.Zaman ?? son;
                if (k.Tur == KayitTuru.Teshis)
                {
                    if (!taramaIci)
                    {
                        taramaIci = true;
                        tarama++;
                        sonSorun = sonUyari = 0;
                    }
                    if (k.Onem == KayitOnemi.Hata) sonSorun++;
                    else if (k.Onem == KayitOnemi.Uyari) sonUyari++;
                    if (tarama == 1) ilkSorun = sonSorun;
                    continue;
                }
                // Tarama tek kayıttır; onu ancak damgalı bir satır bitirir.
                if (k.Damgali) taramaIci = false;

                switch (k.Tur)
                {
                    case KayitTuru.DestekAcildi:
                    case KayitTuru.TunelAcilamadi:
                        destekAcildi = true;
                        break;
                    case KayitTuru.Indiriliyor:
                    case KayitTuru.SiniftanIndiriliyor:
                    case KayitTuru.SurucuKuruldu:
                        onarimYapildi = true;
                        break;
                }
            }

            var baslangic = ilk ?? dosyaZamani;
            var bitis = son ?? baslangic;
            bool onarildi = ilkSorun > 0 && sonSorun == 0;
            int gosterilenSorun = ilkSorun > 0 ? ilkSorun : sonSorun;

            AdimDurumu durum;
            string alt;
            if (onarildi)
            {
                durum = AdimDurumu.Tamam;
                alt = $"{ilkSorun} sorun onarıldı · her şey hazır";
            }
            else if (sonSorun > 0)
            {
                durum = AdimDurumu.Hata;
                var ek = destekAcildi ? "uzak destek açıldı" : onarimYapildi ? "sorun sürüyor" : "onarım yapılmadı";
                alt = $"{sonSorun} sorun · {ek}";
            }
            else if (sonUyari > 0)
            {
                durum = AdimDurumu.Uyari;
                alt = $"{sonUyari} uyarı" + (destekAcildi ? " · uzak destek açıldı" : "");
            }
            else
            {
                durum = AdimDurumu.Tamam;
                alt = destekAcildi ? "Sorun yok · uzak destek açıldı" : "Sorun yok";
            }

            return new GecmisOturumu(yol, baslangic, bitis, gosterilenSorun, sonUyari, onarildi, durum, alt);
        }

        public static string OzetMetni(string icerik, Manifest manifest = null)
        {
            var canli = new CanliGunluk(manifest, ogrenci: true);
            canli.OzeteEkle(GunlukKaydi.Oku(icerik));
            return canli.YeniOzet() ?? "";
        }
    }
}
