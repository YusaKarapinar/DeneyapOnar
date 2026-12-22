using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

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
        private static readonly Regex CikisKalibi = new Regex(
            @"^(?<ad>.+?)(?:\s+•\s+|\s+)çıkış\s+(?<kod>-?\d+|alınamadı)\s+•\s+(?<ms>\d+)\s+ms$",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private static readonly Regex BetikAdiKalibi = new Regex(
            @"(?<ad>[A-Za-z0-9._-]+\.ps1)\b",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex KomutBasiKalibi = new Regex(
            @"^(?:""[^""]+""|\S+)(?:\.exe)?(?:\s|$)",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly string[] KomutAraclari =
        {
            "powershell", "pwsh", "pnputil", "expand", "msiexec", "arduino-cli",
            "netsh", "takeown", "icacls", "sc.exe", "cloudflared", "cmd.exe", "schtasks"
        };

        private sealed class Taslak
        {
            public string Baslik;
            public AdimDurumu Durum = AdimDurumu.Tamam;
            public DateTime? Baslangic;
            public DateTime? Bitis;
            public long? SureMs;
            public int TeshisSayisi;
            public bool TeshisGrubu;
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
            var satirlar = hamMetin.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            var taslaklar = new List<Taslak>();
            Taslak aktif = null;

            foreach (var hamSatir in satirlar)
            {
                if (string.IsNullOrWhiteSpace(hamSatir)) continue;
                var zamanli = ZamanAyir(hamSatir, out var zaman, out var icerik);

                // Zaman damgasız devam satırları (ör. uzun PowerShell betik gövdesi veya CLIXML çıktısı)
                if (!zamanli)
                {
                    if (aktif == null)
                        aktif = YeniTaslak(taslaklar, "Günlük kaydı", AdimDurumu.Bilgi, null);
                    aktif.HamEkle(hamSatir);
                    var temiz = ClixmlAyikla(hamSatir);
                    if (aktif.KomutGrubu && BetikGovdesiMi(hamSatir)) continue;
                    if (!string.IsNullOrWhiteSpace(temiz))
                    {
                        var etiket = HataSatiriMi(temiz) ? GunlukEtiketi.Hata
                            : UyariSatiriMi(temiz) ? GunlukEtiketi.Uyari : GunlukEtiketi.Cikti;
                        if (etiket == GunlukEtiketi.Hata) aktif.DurumYukselt(AdimDurumu.Hata);
                        else if (etiket == GunlukEtiketi.Uyari) aktif.DurumYukselt(AdimDurumu.Uyari);
                        EkleSatir(aktif, etiket, KisaltCikti(temiz, etiket == GunlukEtiketi.Hata));
                    }
                    continue;
                }

                // 1. Teşhis satırları: "Ad | Durum | Mesaj"
                var teshis = icerik.Split(new[] { " | " }, 3, StringSplitOptions.None);
                if (teshis.Length == 3 && (teshis[1] == "Tamam" || teshis[1] == "Uyari" || teshis[1] == "Hata"))
                {
                    if (aktif == null || !aktif.TeshisGrubu)
                    {
                        aktif = YeniTaslak(taslaklar, "Teşhis", AdimDurumu.Tamam, zaman);
                        aktif.TeshisGrubu = true;
                    }
                    aktif.Bitis = zaman;
                    aktif.TeshisSayisi++;
                    aktif.Baslik = $"Teşhis · {aktif.TeshisSayisi} kontrol";
                    aktif.HamEkle(hamSatir);
                    var satirDurum = teshis[1] == "Hata" ? AdimDurumu.Hata
                        : teshis[1] == "Uyari" ? AdimDurumu.Uyari : AdimDurumu.Tamam;
                    aktif.DurumYukselt(satirDurum);
                    var etiket = satirDurum == AdimDurumu.Hata ? GunlukEtiketi.Hata
                        : satirDurum == AdimDurumu.Uyari ? GunlukEtiketi.Uyari : GunlukEtiketi.Teshis;
                    EkleSatir(aktif, etiket, teshis[0] + " — " + teshis[2]);
                    continue;
                }

                // 2. Komut bitiş satırı: "ad çıkış 0 • 123 ms"
                var cikis = CikisKalibi.Match(icerik);
                if (cikis.Success)
                {
                    var ad = cikis.Groups["ad"].Value.Trim();
                    var kodMetin = cikis.Groups["kod"].Value;
                    int.TryParse(kodMetin, NumberStyles.Integer, CultureInfo.InvariantCulture, out int kod);
                    long.TryParse(cikis.Groups["ms"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out long ms);
                    bool basarisiz = kodMetin == "alınamadı" || (kod != 0 && kod != 259 && kod != 3010 && kod != 1641);

                    if (aktif == null || !aktif.KomutGrubu)
                    {
                        aktif = YeniTaslak(taslaklar, ad, AdimDurumu.Tamam, zaman);
                        aktif.KomutGrubu = true;
                    }
                    aktif.Bitis = zaman;
                    aktif.SureMs = ms;
                    aktif.HamEkle(hamSatir);
                    if (basarisiz) aktif.DurumYukselt(AdimDurumu.Hata);
                    var zamanAraligi = aktif.Baslangic.HasValue && zaman.HasValue
                        ? $" · {aktif.Baslangic.Value:HH:mm:ss} – {zaman.Value:HH:mm:ss}" : "";
                    EkleSatir(aktif, basarisiz ? GunlukEtiketi.Hata : GunlukEtiketi.Cikti,
                        $"çıkış {kodMetin} · {TeknikAdim.SureBicimle(TimeSpan.FromMilliseconds(ms))}{zamanAraligi}");
                    aktif = null;
                    continue;
                }

                // 3. Komut başlangıcı
                if (KomutSatiriMi(icerik))
                {
                    var kisaKomut = KomutuSadelestir(icerik);
                    aktif = YeniTaslak(taslaklar, kisaKomut, AdimDurumu.Tamam, zaman);
                    aktif.KomutGrubu = true;
                    aktif.HamEkle(hamSatir);
                    EkleSatir(aktif, GunlukEtiketi.Komut, kisaKomut, monospace: true);
                    continue;
                }

                // 4. CLIXML veya açık hata satırı aktif komuta bağlıysa ekle
                var temizIcerik = ClixmlAyikla(icerik);
                if (aktif != null && aktif.KomutGrubu &&
                    (icerik.Contains("#< CLIXML") || icerik.StartsWith("Komut çıktı akışı", StringComparison.Ordinal)))
                {
                    aktif.Bitis = zaman;
                    aktif.HamEkle(hamSatir);
                    var etiket = HataSatiriMi(temizIcerik) ? GunlukEtiketi.Hata : GunlukEtiketi.Cikti;
                    if (etiket == GunlukEtiketi.Hata) aktif.DurumYukselt(AdimDurumu.Hata);
                    EkleSatir(aktif, etiket, KisaltCikti(temizIcerik, etiket == GunlukEtiketi.Hata));
                    continue;
                }

                aktif = null;

                // 5. İndirme / SHA256 doğrulama
                if (icerik.StartsWith("İndiriliyor ", StringComparison.Ordinal) ||
                    icerik.StartsWith(GunlukSatiri.SiniftanIndiriliyorBasi, StringComparison.Ordinal) ||
                    icerik.StartsWith("SHA256 doğrulandı ", StringComparison.Ordinal) ||
                    icerik.StartsWith(GunlukSatiri.SiniftanAlinamadiBasi, StringComparison.Ordinal))
                {
                    var uyari = icerik.StartsWith(GunlukSatiri.SiniftanAlinamadiBasi, StringComparison.Ordinal);
                    var baslik = IndirmeBasligi(icerik);
                    var t = YeniTaslak(taslaklar, baslik, uyari ? AdimDurumu.Uyari : AdimDurumu.Tamam, zaman);
                    t.HamEkle(hamSatir);
                    EkleSatir(t, uyari ? GunlukEtiketi.Uyari : GunlukEtiketi.Indirme, icerik);
                    continue;
                }

                // 6. Uzak destek ve eğitmen bağlantısı (teknik detayda her biri ayrı kalır)
                if (DestekSatiriMi(icerik))
                {
                    var durum = icerik.StartsWith(GunlukSatiri.TunelAcilamadi, StringComparison.Ordinal) ||
                                icerik.StartsWith(GunlukSatiri.DestekKoduYokBasi, StringComparison.Ordinal)
                        ? AdimDurumu.Uyari
                        : HataSatiriMi(temizIcerik) ? AdimDurumu.Hata : AdimDurumu.Tamam;
                    var t = YeniTaslak(taslaklar, KisaBaslik(temizIcerik), durum, zaman);
                    t.HamEkle(hamSatir);
                    var etiket = durum == AdimDurumu.Hata ? GunlukEtiketi.Hata
                        : durum == AdimDurumu.Uyari ? GunlukEtiketi.Uyari : GunlukEtiketi.Destek;
                    EkleSatir(t, etiket, temizIcerik);
                    continue;
                }

                // 7. Genel hata / uyarı / adım satırı
                var genelEtiket = HataSatiriMi(temizIcerik) ? GunlukEtiketi.Hata
                    : UyariSatiriMi(temizIcerik) ? GunlukEtiketi.Uyari : GunlukEtiketi.Adim;
                var genelDurum = genelEtiket == GunlukEtiketi.Hata ? AdimDurumu.Hata
                    : genelEtiket == GunlukEtiketi.Uyari ? AdimDurumu.Uyari : AdimDurumu.Tamam;
                var adim = YeniTaslak(taslaklar, KisaBaslik(temizIcerik), genelDurum, zaman);
                adim.HamEkle(hamSatir);
                EkleSatir(adim, genelEtiket, temizIcerik);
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

        public static string ClixmlAyikla(string metin)
        {
            if (string.IsNullOrEmpty(metin)) return "";
            int indeks = metin.IndexOf("#< CLIXML", StringComparison.Ordinal);
            if (indeks < 0) return metin.Trim();
            var onek = metin.Substring(0, indeks).Trim();
            var xml = metin.Substring(indeks);
            var ayiklanan = KomutPolitikasi.PowerShellHatasi(xml);
            if (ayiklanan == xml)
            {
                if (xml.Contains("<PR ") || xml.Contains("S=\"progress\"")) return onek;
                return metin.Trim();
            }
            return string.IsNullOrEmpty(onek) ? ayiklanan.Trim() : onek + " " + ayiklanan.Trim();
        }

        public static string KomutuSadelestir(string satir)
        {
            if (string.IsNullOrWhiteSpace(satir)) return "";
            var temiz = satir.Trim();
            var betik = BetikAdiKalibi.Match(temiz);
            if (betik.Success) return betik.Groups["ad"].Value;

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

        internal static bool ZamanAyir(string satir, out DateTime? zaman, out string icerik)
        {
            if (satir.Length >= 20 && satir[10] == 'T' && satir[19] == ' ' &&
                DateTime.TryParseExact(satir.Substring(0, 19), "s", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out var parsed))
            {
                zaman = parsed;
                icerik = satir.Substring(20);
                return true;
            }
            zaman = null;
            icerik = satir;
            return false;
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

        private static bool KomutSatiriMi(string icerik)
        {
            if (!KomutBasiKalibi.IsMatch(icerik)) return false;
            var ilk = icerik.TrimStart();
            if (ilk.StartsWith("\"", StringComparison.Ordinal))
            {
                int son = ilk.IndexOf('"', 1);
                if (son > 1) ilk = ilk.Substring(1, son - 1);
            }
            else
            {
                int bosluk = ilk.IndexOf(' ');
                if (bosluk > 0) ilk = ilk.Substring(0, bosluk);
            }
            var dosya = ilk.Substring(Math.Max(ilk.LastIndexOf('/'), ilk.LastIndexOf('\\')) + 1);
            foreach (var arac in KomutAraclari)
                if (dosya.IndexOf(arac, StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            return BetikAdiKalibi.IsMatch(icerik) &&
                   !icerik.StartsWith("Hata", StringComparison.Ordinal) &&
                   !icerik.StartsWith("Uyarı", StringComparison.Ordinal);
        }

        private static bool BetikGovdesiMi(string satir)
        {
            var t = satir.TrimStart();
            return t.StartsWith("$", StringComparison.Ordinal) ||
                   t.StartsWith("param(", StringComparison.OrdinalIgnoreCase) ||
                   t.StartsWith("function ", StringComparison.OrdinalIgnoreCase) ||
                   t.StartsWith("try {", StringComparison.OrdinalIgnoreCase) ||
                   t.StartsWith("catch", StringComparison.OrdinalIgnoreCase) ||
                   t == "{" || t == "}";
        }

        private static bool DestekSatiriMi(string icerik) =>
            icerik.StartsWith("Uzak destek", StringComparison.Ordinal) ||
            icerik.StartsWith("Cloudflare tüneli", StringComparison.Ordinal) ||
            icerik.StartsWith(GunlukSatiri.TunelAcilamadi, StringComparison.Ordinal) ||
            icerik.StartsWith(GunlukSatiri.DestekKodu(""), StringComparison.Ordinal) ||
            icerik.StartsWith(GunlukSatiri.DestekKoduYokBasi, StringComparison.Ordinal) ||
            icerik == GunlukSatiri.EgitmenBaglandi ||
            icerik == GunlukSatiri.EgitmenAyrildi ||
            icerik.StartsWith("Tünel ", StringComparison.Ordinal) ||
            icerik.StartsWith("Tunel ", StringComparison.Ordinal);

        private static bool SureSatiriMi(string icerik) =>
            icerik.StartsWith(GunlukSatiri.SureBasi, StringComparison.Ordinal);

        private static bool HataSatiriMi(string icerik) => !SureSatiriMi(icerik) && (
            icerik.StartsWith("Hata", StringComparison.OrdinalIgnoreCase) ||
            icerik.IndexOf("başarısız", StringComparison.OrdinalIgnoreCase) >= 0 ||
            icerik.IndexOf("tamamlanamadı", StringComparison.OrdinalIgnoreCase) >= 0 ||
            icerik.IndexOf("Exception:", StringComparison.OrdinalIgnoreCase) >= 0 ||
            icerik.StartsWith("Acil kapatma başarısız", StringComparison.Ordinal));

        private static bool UyariSatiriMi(string icerik) =>
            icerik.StartsWith("Uyarı", StringComparison.OrdinalIgnoreCase) ||
            icerik.StartsWith("Log yazılamadı", StringComparison.Ordinal) ||
            icerik == GunlukSatiri.Durduruldu ||
            icerik == GunlukSatiri.LogKuyrukta ||
            icerik.StartsWith(GunlukSatiri.TunelAcilamadi, StringComparison.Ordinal);

        private static string IndirmeBasligi(string icerik)
        {
            string yol = icerik;
            if (icerik.StartsWith(GunlukSatiri.SiniftanIndiriliyorBasi, StringComparison.Ordinal))
                yol = icerik.Substring(GunlukSatiri.SiniftanIndiriliyorBasi.Length);
            else if (icerik.StartsWith("İndiriliyor ", StringComparison.Ordinal))
                yol = icerik.Substring("İndiriliyor ".Length);
            else if (icerik.StartsWith("SHA256 doğrulandı ", StringComparison.Ordinal))
                yol = icerik.Substring("SHA256 doğrulandı ".Length);
            else if (icerik.StartsWith(GunlukSatiri.SiniftanAlinamadiBasi, StringComparison.Ordinal))
                yol = icerik.Substring(GunlukSatiri.SiniftanAlinamadiBasi.Length)
                    .Split(new[] { GunlukSatiri.NedenAyraci }, 2, StringSplitOptions.None)[0];
            yol = yol.Split('?', '#')[0].Trim('"');
            var ad = yol.Substring(Math.Max(yol.LastIndexOf('/'), yol.LastIndexOf('\\')) + 1);
            if (icerik.StartsWith("SHA256 doğrulandı ", StringComparison.Ordinal)) return ad + " doğrulandı";
            if (icerik.StartsWith(GunlukSatiri.SiniftanAlinamadiBasi, StringComparison.Ordinal)) return ad + " sınıftan alınamadı";
            return ad + " indiriliyor";
        }

        private static string KisaBaslik(string metin)
        {
            var ilkSatir = (metin ?? "").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
            return ilkSatir.Length <= 80 ? ilkSatir : ilkSatir.Substring(0, 77) + "…";
        }

        private static string KisaltCikti(string metin, bool hata)
        {
            var temiz = (metin ?? "").Trim();
            if (hata || SureSatiriMi(temiz) || temiz.Length <= 240) return temiz;
            return temiz.Substring(0, 237) + "…";
        }
    }
}
