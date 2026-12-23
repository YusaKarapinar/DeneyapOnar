using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace KartOnar
{
    public enum GunlukEtiketi
    {
        Adim,
        Komut,
        Cikti,
        Indirme,
        Destek,
        Teshis,
        Uyari,
        Hata
    }

    public enum AdimDurumu
    {
        Tamam,
        Uyari,
        Hata,
        Bilgi
    }

    public sealed class TeknikSatir
    {
        public GunlukEtiketi Etiket { get; }
        public string Metin { get; }
        public bool Monospace { get; }

        public TeknikSatir(GunlukEtiketi etiket, string metin, bool monospace = false)
        {
            Etiket = etiket;
            Metin = metin ?? "";
            Monospace = monospace;
        }

        public string EtiketMetni => EtiketMetniVer(Etiket);

        public static string EtiketMetniVer(GunlukEtiketi etiket)
        {
            switch (etiket)
            {
                case GunlukEtiketi.Adim: return "ADIM";
                case GunlukEtiketi.Komut: return "KOMUT";
                case GunlukEtiketi.Cikti: return "ÇIKTI";
                case GunlukEtiketi.Indirme: return "İNDİRME";
                case GunlukEtiketi.Destek: return "DESTEK";
                case GunlukEtiketi.Teshis: return "TEŞHİS";
                case GunlukEtiketi.Uyari: return "UYARI";
                case GunlukEtiketi.Hata: return "HATA";
                default: return "ADIM";
            }
        }
    }

    public sealed class TeknikAdim
    {
        public string Kimlik { get; }
        public string Baslik { get; }
        public AdimDurumu Durum { get; }
        public DateTime? Baslangic { get; }
        public DateTime? Bitis { get; }
        public long? SureMs { get; }
        public IReadOnlyList<TeknikSatir> Detaylar { get; }
        public string HamMetin { get; }

        public bool VarsayilanAcik => Durum == AdimDurumu.Hata;

        public string SureMetni
        {
            get
            {
                if (SureMs.HasValue) return SureBicimle(TimeSpan.FromMilliseconds(SureMs.Value));
                if (Baslangic.HasValue && Bitis.HasValue && Bitis.Value > Baslangic.Value)
                    return SureBicimle(Bitis.Value - Baslangic.Value);
                return Baslangic.HasValue ? Baslangic.Value.ToString("HH:mm", CultureInfo.InvariantCulture) : "";
            }
        }

        public TeknikAdim(string kimlik, string baslik, AdimDurumu durum,
            DateTime? baslangic, DateTime? bitis, long? sureMs,
            IReadOnlyList<TeknikSatir> detaylar, string hamMetin)
        {
            Kimlik = kimlik ?? "";
            Baslik = baslik ?? "";
            Durum = durum;
            Baslangic = baslangic;
            Bitis = bitis;
            SureMs = sureMs;
            Detaylar = detaylar ?? Array.Empty<TeknikSatir>();
            HamMetin = hamMetin ?? "";
        }

        internal static string SureBicimle(TimeSpan sure)
        {
            if (sure.TotalMilliseconds < 1000) return Math.Max(0, (int)Math.Round(sure.TotalMilliseconds)) + " ms";
            if (sure.TotalSeconds < 60) return Math.Max(1, (int)Math.Round(sure.TotalSeconds)) + " sn";
            return Math.Max(1, (int)Math.Round(sure.TotalMinutes)) + " dk";
        }
    }

    public static class TeknikGunluk
    {
        private sealed class Taslak
        {
            public string Baslik;
            public AdimDurumu Durum = AdimDurumu.Tamam;
            public DateTime? Baslangic;
            public DateTime? Bitis;
            public long? SureMs;
            public int TeshisSayisi;
            public bool TeshisGrubu;
            public bool KonsolGrubu;
            public bool KomutGrubu;
            public readonly List<TeknikSatir> Detaylar = new List<TeknikSatir>();
            public readonly StringBuilder Ham = new StringBuilder();

            public void HamEkle(string satir)
            {
                if (Ham.Length > 0) Ham.AppendLine();
                Ham.Append(satir);
            }

            public void DurumYukselt(AdimDurumu yeni)
            {
                if (yeni == AdimDurumu.Hata || Durum == AdimDurumu.Hata) Durum = AdimDurumu.Hata;
                else if (yeni == AdimDurumu.Uyari || Durum == AdimDurumu.Uyari) Durum = AdimDurumu.Uyari;
                else if (yeni == AdimDurumu.Tamam) Durum = AdimDurumu.Tamam;
            }
        }

        public static IReadOnlyList<TeknikAdim> Ayristir(string hamMetin)
        {
            if (string.IsNullOrWhiteSpace(hamMetin)) return Array.Empty<TeknikAdim>();
            var taslaklar = new List<Taslak>();
            Taslak aktif = null;

            foreach (var k in GunlukKaydi.Oku(hamMetin))
            {
                if (k.Tur == KayitTuru.Teshis || k.Tur == KayitTuru.KonsolTeshisi)
                {
                    // CLI'nin yinelediği sonuç ayrı durur ve sorunları ikinci kez saymaz.
                    bool konsol = k.Tur == KayitTuru.KonsolTeshisi;
                    if (aktif == null || !aktif.TeshisGrubu || aktif.KonsolGrubu != konsol)
                    {
                        aktif = YeniTaslak(taslaklar, "", konsol ? AdimDurumu.Bilgi : AdimDurumu.Tamam, k.Zaman);
                        aktif.TeshisGrubu = true;
                        aktif.KonsolGrubu = konsol;
                    }
                    aktif.Bitis = k.Zaman;
                    aktif.TeshisSayisi++;
                    aktif.Baslik = $"{(konsol ? "Konsol sonucu" : "Teşhis")} · {aktif.TeshisSayisi} kontrol";
                    aktif.HamEkle(k.Ham);
                    if (!konsol) aktif.DurumYukselt(AdimDurumuVer(k.Onem));
                    EkleSatir(aktif, konsol ? GunlukEtiketi.Cikti : EtiketVer(k.Onem, GunlukEtiketi.Teshis),
                        k.Konu + " — " + k.TeshisMesaji);
                    continue;
                }

                // Zaman damgasız devam satırları (ör. uzun PowerShell betik gövdesi veya CLIXML çıktısı)
                if (!k.Damgali)
                {
                    if (aktif == null)
                        aktif = YeniTaslak(taslaklar, "Günlük kaydı", AdimDurumu.Bilgi, null);
                    aktif.HamEkle(k.Ham);
                    if (aktif.KomutGrubu && k.Tur == KayitTuru.BetikGovdesi) continue;
                    CiktiEkle(aktif, k);
                    continue;
                }

                if (k.Tur == KayitTuru.KomutSonu)
                {
                    if (aktif == null || !aktif.KomutGrubu)
                    {
                        aktif = YeniTaslak(taslaklar, k.Konu, AdimDurumu.Tamam, k.Zaman);
                        aktif.KomutGrubu = true;
                    }
                    aktif.Bitis = k.Zaman;
                    aktif.SureMs = k.SureMs;
                    aktif.HamEkle(k.Ham);
                    if (k.KomutBasarisiz) aktif.DurumYukselt(AdimDurumu.Hata);
                    var zamanAraligi = aktif.Baslangic.HasValue
                        ? $" · {aktif.Baslangic.Value:HH:mm:ss} – {k.Zaman.Value:HH:mm:ss}" : "";
                    EkleSatir(aktif, k.KomutBasarisiz ? GunlukEtiketi.Hata : GunlukEtiketi.Cikti,
                        $"çıkış {k.CikisKodu} · {TeknikAdim.SureBicimle(TimeSpan.FromMilliseconds(k.SureMs))}{zamanAraligi}");
                    aktif = null;
                    continue;
                }

                if (k.Tur == KayitTuru.Komut)
                {
                    var kisaKomut = KomutuSadelestir(k.Metin);
                    aktif = YeniTaslak(taslaklar, kisaKomut, AdimDurumu.Tamam, k.Zaman);
                    aktif.KomutGrubu = true;
                    aktif.HamEkle(k.Ham);
                    EkleSatir(aktif, GunlukEtiketi.Komut, kisaKomut, monospace: true);
                    continue;
                }

                if (k.Tur == KayitTuru.KomutCiktisi && aktif != null && aktif.KomutGrubu)
                {
                    aktif.Bitis = k.Zaman;
                    aktif.HamEkle(k.Ham);
                    CiktiEkle(aktif, k);
                    continue;
                }

                var gorunum = Gorunum(k);
                var adim = YeniTaslak(taslaklar, gorunum.Baslik, AdimDurumuVer(k.Onem), k.Zaman);
                adim.HamEkle(k.Ham);
                EkleSatir(adim, EtiketVer(k.Onem, gorunum.Etiket), k.Temiz);
                // Çok satırlı onarım hatasının ayrıntısı hatanın yanında kalır.
                aktif = k.Tur == KayitTuru.OnarimHatasi ? adim : null;
            }

            var sonuc = new List<TeknikAdim>(taslaklar.Count);
            for (int i = 0; i < taslaklar.Count; i++)
            {
                var t = taslaklar[i];
                var kimlik = $"{i}:{(t.Baslangic.HasValue ? t.Baslangic.Value.ToString("s", CultureInfo.InvariantCulture) : "")}:{t.Baslik}";
                sonuc.Add(new TeknikAdim(kimlik, t.Baslik, t.Durum, t.Baslangic, t.Bitis, t.SureMs, t.Detaylar, t.Ham.ToString()));
            }
            return sonuc;
        }

        /// <summary>İki listenin başında birebir aynı kalan adımların sayısı.</summary>
        public static int AyniAdimSayisi(IReadOnlyList<TeknikAdim> eski, IReadOnlyList<TeknikAdim> yeni)
        {
            int i = 0;
            while (i < eski.Count && i < yeni.Count && eski[i].Kimlik == yeni[i].Kimlik &&
                eski[i].Durum == yeni[i].Durum && eski[i].HamMetin == yeni[i].HamMetin) i++;
            return i;
        }

        private static (string Baslik, GunlukEtiketi Etiket) Gorunum(GunlukKaydi k)
        {
            switch (k.Tur)
            {
                case KayitTuru.Indiriliyor:
                case KayitTuru.SiniftanIndiriliyor:
                    return (k.Dosya + " indiriliyor", GunlukEtiketi.Indirme);
                case KayitTuru.Dogrulandi:
                    return (k.Dosya + " doğrulandı", GunlukEtiketi.Indirme);
                case KayitTuru.SiniftanAlinamadi:
                    return (k.Dosya + " sınıftan alınamadı", GunlukEtiketi.Indirme);
                case KayitTuru.DestekSuruyor:
                case KayitTuru.DestekAcildi:
                case KayitTuru.DestekKapatildi:
                case KayitTuru.UzakDestek:
                case KayitTuru.Tunel:
                case KayitTuru.TunelAcilamadi:
                case KayitTuru.DestekKodu:
                case KayitTuru.DestekKoduYok:
                case KayitTuru.EgitmenBaglandi:
                case KayitTuru.EgitmenAyrildi:
                    return (KisaBaslik(k.Temiz), GunlukEtiketi.Destek);
                default:
                    return (KisaBaslik(k.Temiz), GunlukEtiketi.Adim);
            }
        }

        private static AdimDurumu AdimDurumuVer(KayitOnemi onem) =>
            onem == KayitOnemi.Hata ? AdimDurumu.Hata : onem == KayitOnemi.Uyari ? AdimDurumu.Uyari : AdimDurumu.Tamam;

        private static GunlukEtiketi EtiketVer(KayitOnemi onem, GunlukEtiketi normal) =>
            onem == KayitOnemi.Hata ? GunlukEtiketi.Hata : onem == KayitOnemi.Uyari ? GunlukEtiketi.Uyari : normal;

        private static void CiktiEkle(Taslak taslak, GunlukKaydi k)
        {
            if (string.IsNullOrWhiteSpace(k.Temiz)) return;
            if (k.Onem != KayitOnemi.Normal) taslak.DurumYukselt(AdimDurumuVer(k.Onem));
            EkleSatir(taslak, EtiketVer(k.Onem, GunlukEtiketi.Cikti), KisaltCikti(k));
        }

        public static string KomutuSadelestir(string satir)
        {
            if (string.IsNullOrWhiteSpace(satir)) return "";
            var temiz = satir.Trim();
            var betik = GunlukKaydi.BetikAdi(temiz);
            if (betik != null) return betik;

            if (temiz.IndexOf("powershell", StringComparison.OrdinalIgnoreCase) >= 0 ||
                temiz.IndexOf("pwsh", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                if (temiz.Length > 100 ||
                    temiz.IndexOf("-EncodedCommand", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    temiz.IndexOf("-Command", StringComparison.OrdinalIgnoreCase) >= 0)
                    return "powershell.exe (betik)";
            }

            return temiz.Length <= 120 ? temiz : temiz.Substring(0, 117) + "…";
        }

        private static Taslak YeniTaslak(List<Taslak> liste, string baslik, AdimDurumu durum, DateTime? zaman)
        {
            var t = new Taslak { Baslik = baslik, Durum = durum, Baslangic = zaman, Bitis = zaman };
            liste.Add(t);
            return t;
        }

        private static void EkleSatir(Taslak taslak, GunlukEtiketi etiket, string metin, bool monospace = false)
        {
            if (string.IsNullOrWhiteSpace(metin)) return;
            taslak.Detaylar.Add(new TeknikSatir(etiket, metin.Trim(), monospace));
        }

        private static string KisaBaslik(string metin)
        {
            var ilkSatir = (metin ?? "").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
            return ilkSatir.Length <= 80 ? ilkSatir : ilkSatir.Substring(0, 77) + "…";
        }

        private static string KisaltCikti(GunlukKaydi k)
        {
            var temiz = k.Temiz;
            if (k.Onem == KayitOnemi.Hata || k.Tur == KayitTuru.Sure || temiz.Length <= 240) return temiz;
            return temiz.Substring(0, 237) + "…";
        }
    }
}
