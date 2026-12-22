using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace KartOnar
{
    internal enum KayitTuru
    {
        Metin,
        Sure,
        /// <summary>Taramanın bir satırı.</summary>
        Teshis,
        /// <summary>CLI'nin son taramayı kimliklerle yinelediği satır. Yeni bir tarama sonucu değildir.</summary>
        KonsolTeshisi,
        OnarimBasladi,
        OnarimHatasi,
        /// <summary>Onarım, hedef profil veya manifest kaybolduğu için kesildi.</summary>
        OnarimKesildi,
        KartYok,
        Atlandi,
        PortYok,
        Uyari,
        Indiriliyor,
        SiniftanIndiriliyor,
        SiniftanAlinamadi,
        Dogrulandi,
        SurucuKuruluyor,
        SurucuKuruldu,
        Komut,
        KomutCiktisi,
        BetikGovdesi,
        KomutSonu,
        DestekSuruyor,
        DestekAcildi,
        DestekKapatildi,
        UzakDestek,
        Tunel,
        TunelAcilamadi,
        DestekKodu,
        DestekKoduYok,
        EgitmenBaglandi,
        EgitmenAyrildi,
        LogGonderildi,
        LogKuyrukta
    }

    internal enum KayitOnemi { Normal, Uyari, Hata }

    internal enum SurucuKomutu { Yok, Ac, Ekle }

    /// <summary>
    /// Günlüğün bir satırı. Satırın diske nasıl yazıldığını ve metinden nasıl okunduğunu yalnız bu sınıf bilir.
    /// Simge, başlık ve etiket seçimi okuyan görünümde kalır.
    /// </summary>
    internal sealed class GunlukKaydi
    {
        private const string TeshisAyraci = " | ";
        private const string Clixml = "#< CLIXML";
        /// <summary>Damgala'nın yazdığı zamanın düzenli ifadesi; ardından bir boşluk gelir.</summary>
        internal const string ZamanDeseni = @"\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d";

        private static readonly Regex CikisKalibi = new Regex(
            @"^(?<ad>.+?)(?:\s+•\s+|\s+)çıkış\s+(?<kod>-?\d+|alınamadı)\s+•\s+(?<ms>\d+)\s+ms$",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);
        // Geriye bakış, boşluksuz uzun metinde aramanın her harften yeniden başlamasını önler.
        private static readonly Regex BetikAdiKalibi = new Regex(
            @"(?<![A-Za-z0-9._-])(?<ad>[A-Za-z0-9._-]+\.ps1)\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex KomutBasiKalibi = new Regex(
            @"^(?:""[^""]+""|\S+)(?:\.exe)?(?:\s|$)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex ExpandKalibi = new Regex(@"(^|[\\/])expand(\.exe)? ", RegexOptions.IgnoreCase);
        private static readonly Regex PnputilKalibi = new Regex(@"(^|[\\/])pnputil(\.exe)? /add-driver", RegexOptions.IgnoreCase);
        private static readonly Regex YenidenBaslatKalibi = new Regex(
            @"(Windows|bilgisayar).*yeniden başlat|yeniden başlatın", RegexOptions.IgnoreCase);

        private static readonly string[] KomutAraclari =
        {
            "powershell", "pwsh", "pnputil", "expand", "msiexec", "arduino-cli",
            "netsh", "takeown", "icacls", "sc.exe", "cloudflared", "cmd.exe", "schtasks"
        };

        public KayitTuru Tur { get; private set; }
        public KayitOnemi Onem { get; private set; }
        /// <summary>Satırın kendi damgası; damgasız devam satırında ait olduğu kaydın zamanı.</summary>
        public DateTime? Zaman { get; private set; }
        public bool Damgali { get; private set; }
        /// <summary>Önceki satırla aynı kayıtta yazılmış damgasız satır.</summary>
        public bool Devam { get; private set; }
        public string Ham { get; private set; }
        /// <summary>Damga ve onarım hatası ön eki olmadan satır.</summary>
        public string Metin { get; private set; }
        /// <summary>CLIXML gürültüsü ayıklanmış metin.</summary>
        public string Temiz { get; private set; }
        /// <summary>Teşhiste, sürücüde ve komutta ad; atlanan adımda ve hatada konu.</summary>
        public string Konu { get; private set; }
        public Durum TeshisDurumu { get; private set; }
        public string TeshisMesaji { get; private set; }
        /// <summary>İndirme kayıtlarında yolsuz dosya adı.</summary>
        public string Dosya { get; private set; }
        public string CikisKodu { get; private set; }
        public long SureMs { get; private set; }
        public bool KomutBasarisiz { get; private set; }
        public SurucuKomutu Surucu => Tur == KayitTuru.OnarimHatasi ? SurucuKomutu.Yok
            : ExpandKalibi.IsMatch(Metin) ? SurucuKomutu.Ac
            : PnputilKalibi.IsMatch(Metin) ? SurucuKomutu.Ekle : SurucuKomutu.Yok;
        public bool AdimBasarisiz => Metin.IndexOf(" başarısız", StringComparison.Ordinal) >= 0;
        public bool YenidenBaslatma => YenidenBaslatKalibi.IsMatch(Metin);

        private GunlukKaydi() { }

        // --- Yazma ---

        public static string Damgala(DateTime zaman, string mesaj, bool onarimHatasi = false) =>
            zaman.ToString("s", CultureInfo.InvariantCulture) + " " + (onarimHatasi ? GunlukSatiri.OnarimHatasiBasi : "") + mesaj;

        /// <summary>Tarama tek kayıttır: yalnız girişin ilk satırı damgalıdır, teşhis satırları ardından gelir.</summary>
        public static string Tarama(string giris, IEnumerable<TeshisSatiri> teshis)
        {
            var metin = new StringBuilder(giris);
            foreach (var satir in teshis)
                // Boş port teşhisi geçmişte hata sayılmasın. CLI kendi durum kodunu korur.
                metin.AppendLine(GunlukSatiri.Teshis(satir.Ad, satir.KartBekliyor && satir.Sonuc.PortAdlari?.Length == 0
                    ? new Sonuc(Durum.Bilgi, satir.Sonuc.Mesaj) : satir.Sonuc));
            return metin.ToString().TrimEnd('\r', '\n');
        }

        // --- Okuma ---

        /// <summary>Bir kaydı veya bütün günlüğü satır satır okur. Boş satırlar atlanır.</summary>
        /// <param name="onarimHatasi">Metnin ön eki olmasa da onarım hatası olduğu biliniyorsa true.</param>
        public static IEnumerable<GunlukKaydi> Oku(string metin, bool onarimHatasi = false)
        {
            DateTime? zaman = null;
            bool ilk = true, taramaVar = false, hataKaydi = onarimHatasi;
            foreach (var ham in (metin ?? "").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (string.IsNullOrWhiteSpace(ham)) continue;
                bool damgali = ZamanAyir(ham, out var damga, out var icerik);
                if (damgali)
                {
                    zaman = damga;
                    hataKaydi = onarimHatasi;
                }
                if (Basi(icerik, GunlukSatiri.OnarimHatasiBasi))
                {
                    icerik = icerik.Substring(GunlukSatiri.OnarimHatasiBasi.Length);
                    hataKaydi = true;
                }
                var kayit = new GunlukKaydi
                {
                    Ham = ham,
                    Metin = icerik,
                    Temiz = ClixmlAyikla(icerik),
                    Zaman = zaman,
                    Damgali = damgali,
                    Devam = !damgali && !ilk
                };
                kayit.Siniflandir(hataKaydi);
                if (kayit.Tur == KayitTuru.Teshis)
                {
                    // Tarama satırları damgasızdır; ardından gelen damgalı teşhisi yalnız CLI yazar.
                    if (!damgali) taramaVar = true;
                    else if (taramaVar) kayit.Tur = KayitTuru.KonsolTeshisi;
                }
                ilk = false;
                yield return kayit;
            }
        }

        private void Siniflandir(bool onarimHatasi)
        {
            bool hata = HataSozu(Temiz);
            Tur = TurBul(onarimHatasi, hata);
            switch (Tur)
            {
                case KayitTuru.OnarimHatasi:
                case KayitTuru.OnarimKesildi:
                    Onem = KayitOnemi.Hata;
                    break;
                case KayitTuru.TunelAcilamadi:
                case KayitTuru.DestekKoduYok:
                case KayitTuru.SiniftanAlinamadi:
                    Onem = KayitOnemi.Uyari;
                    break;
                case KayitTuru.Uyari:
                case KayitTuru.LogKuyrukta:
                    Onem = hata ? KayitOnemi.Hata : KayitOnemi.Uyari;
                    break;
                case KayitTuru.Teshis:
                    Onem = TeshisDurumu == Durum.Hata ? KayitOnemi.Hata
                        : TeshisDurumu == Durum.Uyari ? KayitOnemi.Uyari : KayitOnemi.Normal;
                    break;
                case KayitTuru.Sure:
                case KayitTuru.KomutSonu:
                case KayitTuru.Indiriliyor:
                case KayitTuru.SiniftanIndiriliyor:
                case KayitTuru.Dogrulandi:
                    Onem = KayitOnemi.Normal;
                    break;
                default:
                    // CLIXML içindeki veya girintili uyarı, çıktı satırı olarak kalır ama uyarı önemini taşır.
                    Onem = hata ? KayitOnemi.Hata : UyariSozu(Temiz) ? KayitOnemi.Uyari : KayitOnemi.Normal;
                    break;
            }
            if (Konu == null && Onem == KayitOnemi.Hata && Temiz.Contains(GunlukSatiri.NedenAyraci))
                Konu = Temiz.Split('•')[0].Trim();
        }

        private KayitTuru TurBul(bool onarimHatasi, bool hata)
        {
            var m = Metin;
            if (m == Oturum.ProfilDegisti || m == Oturum.ManifestOkunamadi) return KayitTuru.OnarimKesildi;
            if (onarimHatasi) return KayitTuru.OnarimHatasi;
            if (Basi(m, GunlukSatiri.SureBasi)) return KayitTuru.Sure;
            if (TeshisOku(m)) return KayitTuru.Teshis;
            if (KomutSonuOku(m)) return KayitTuru.KomutSonu;
            if (Basi(m, GunlukSatiri.OnarimBasi)) return KayitTuru.OnarimBasladi;

            if (m == GunlukSatiri.EgitmenBaglandi) return KayitTuru.EgitmenBaglandi;
            if (m == GunlukSatiri.EgitmenAyrildi) return KayitTuru.EgitmenAyrildi;
            if (Basi(m, GunlukSatiri.DestekKodu(""))) return KayitTuru.DestekKodu;
            if (Basi(m, GunlukSatiri.DestekKoduYokBasi)) return KayitTuru.DestekKoduYok;
            if (Basi(m, GunlukSatiri.LogGonderildi(""))) return KayitTuru.LogGonderildi;
            if (m == GunlukSatiri.LogKuyrukta) return KayitTuru.LogKuyrukta;
            if (Basi(m, GunlukSatiri.TunelAcilamadi)) return KayitTuru.TunelAcilamadi;

            if (m == GunlukSatiri.Bilgi(PortKontrol.KartYok)) return KayitTuru.KartYok;
            if (Basi(m, GunlukSatiri.Bilgi("")) && m.IndexOf("atlandı", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                Konu = m.Substring(GunlukSatiri.Bilgi("").Length);
                return KayitTuru.Atlandi;
            }
            if (m == "Ports=[]") return KayitTuru.PortYok;

            if (DosyaOku(m, GunlukSatiri.SiniftanAlinamadiBasi)) return KayitTuru.SiniftanAlinamadi;
            if (DosyaOku(m, GunlukSatiri.SiniftanIndiriliyorBasi)) return KayitTuru.SiniftanIndiriliyor;
            if (DosyaOku(m, GunlukSatiri.IndiriliyorBasi)) return KayitTuru.Indiriliyor;
            if (DosyaOku(m, GunlukSatiri.DogrulandiBasi)) return KayitTuru.Dogrulandi;

            if (m.EndsWith(GunlukSatiri.KuruluyorSonu, StringComparison.Ordinal))
            {
                Konu = m.Substring(0, m.LastIndexOf(' '));
                return KayitTuru.SurucuKuruluyor;
            }
            if (m.Contains(GunlukSatiri.SurucuIci) && m.EndsWith(GunlukSatiri.KurulduSonu, StringComparison.Ordinal))
            {
                Konu = m.Split(' ')[0];
                return KayitTuru.SurucuKuruldu;
            }

            if (Basi(m, GunlukSatiri.DestekAcildi)) return KayitTuru.DestekAcildi;
            if (Basi(m, GunlukSatiri.DestekKapatildi)) return KayitTuru.DestekKapatildi;
            if (Basi(m, GunlukSatiri.DestekAciliyor) || Basi(m, GunlukSatiri.DestekKapatiliyor)) return KayitTuru.DestekSuruyor;
            if (Basi(m, "Uzak destek ")) return KayitTuru.UzakDestek;
            if (Basi(m, "Cloudflare tüneli") || Basi(m, "Tünel ") || Basi(m, "Tunel ")) return KayitTuru.Tunel;

            if (UyariSozu(m)) return KayitTuru.Uyari;
            if (!Damgali && BetikGovdesi(m)) return KayitTuru.BetikGovdesi;
            if (AracKomutu(m)) return KayitTuru.Komut;
            if (m.Contains(Clixml) || Basi(m, "Komut çıktı akışı")) return KayitTuru.KomutCiktisi;
            // Betik adı bir hata iletisinde de geçebilir.
            return !hata && BetikAdi(m) != null ? KayitTuru.Komut : KayitTuru.Metin;
        }

        private static bool Basi(string metin, string bas) => metin.StartsWith(bas, StringComparison.Ordinal);

        private static bool ZamanAyir(string satir, out DateTime? zaman, out string icerik)
        {
            if (satir.Length >= 20 && satir[10] == 'T' && satir[19] == ' ' &&
                DateTime.TryParseExact(satir.Substring(0, 19), "s", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out var okunan))
            {
                zaman = okunan;
                icerik = satir.Substring(20);
                return true;
            }
            zaman = null;
            icerik = satir;
            return false;
        }

        private bool TeshisOku(string metin)
        {
            var parca = metin.Split(new[] { TeshisAyraci }, 3, StringSplitOptions.None);
            if (parca.Length != 3 || !Enum.GetNames(typeof(Durum)).Contains(parca[1])) return false;
            Konu = parca[0];
            TeshisDurumu = (Durum)Enum.Parse(typeof(Durum), parca[1]);
            TeshisMesaji = parca[2];
            return true;
        }

        private bool KomutSonuOku(string metin)
        {
            // Düzenli ifade bol boşluklu satırda yavaştır; yalnız aday satırda çalışsın.
            if (!metin.EndsWith(" ms", StringComparison.Ordinal) || !metin.Contains("çıkış")) return false;
            var cikis = CikisKalibi.Match(metin);
            if (!cikis.Success) return false;
            Konu = cikis.Groups["ad"].Value.Trim();
            CikisKodu = cikis.Groups["kod"].Value;
            bool okundu = int.TryParse(CikisKodu, NumberStyles.Integer, CultureInfo.InvariantCulture, out int kod);
            long.TryParse(cikis.Groups["ms"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out long ms);
            SureMs = ms;
            KomutBasarisiz = CikisKodu == "alınamadı" ||
                okundu && kod != 0 && kod != 259 && !KomutPolitikasi.MsiYenidenBaslat(kod);
            return true;
        }

        private bool DosyaOku(string metin, string bas)
        {
            if (!Basi(metin, bas)) return false;
            var yol = metin.Substring(bas.Length);
            if (bas == GunlukSatiri.SiniftanAlinamadiBasi)
                yol = yol.Split(new[] { GunlukSatiri.NedenAyraci }, 2, StringSplitOptions.None)[0];
            Dosya = DosyaAdi(yol);
            return true;
        }

        /// <summary>Yolun veya adresin son parçası.</summary>
        internal static string DosyaAdi(string yol)
        {
            yol = yol.Split('?', '#')[0].Trim('"');
            return yol.Substring(Math.Max(yol.LastIndexOf('/'), yol.LastIndexOf('\\')) + 1);
        }

        internal static string BetikAdi(string metin)
        {
            var betik = BetikAdiKalibi.Match(metin);
            return betik.Success ? betik.Groups["ad"].Value : null;
        }

        private static bool AracKomutu(string metin)
        {
            if (!KomutBasiKalibi.IsMatch(metin)) return false;
            var ilk = metin.TrimStart();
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
            return KomutAraclari.Any(arac => dosya.IndexOf(arac, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        private static bool BetikGovdesi(string satir)
        {
            var t = satir.TrimStart();
            return t.StartsWith("$", StringComparison.Ordinal) ||
                   t.StartsWith("param(", StringComparison.OrdinalIgnoreCase) ||
                   t.StartsWith("function ", StringComparison.OrdinalIgnoreCase) ||
                   t.StartsWith("try {", StringComparison.OrdinalIgnoreCase) ||
                   t.StartsWith("catch", StringComparison.OrdinalIgnoreCase) ||
                   t == "{" || t == "}";
        }

        private static bool UyariSozu(string metin) =>
            metin.StartsWith(GunlukSatiri.UyariBasi, StringComparison.OrdinalIgnoreCase) ||
            Basi(metin, GunlukSatiri.LogHatasiBasi) || metin == GunlukSatiri.Durduruldu;

        private static bool HataSozu(string metin) =>
            metin.StartsWith("Hata", StringComparison.OrdinalIgnoreCase) ||
            metin.IndexOf("başarısız", StringComparison.OrdinalIgnoreCase) >= 0 ||
            metin.IndexOf("tamamlanamadı", StringComparison.OrdinalIgnoreCase) >= 0 ||
            metin.IndexOf("Exception:", StringComparison.OrdinalIgnoreCase) >= 0 ||
            metin == UzakDestek.BekleyenKurulum;

        internal static string ClixmlAyikla(string metin)
        {
            if (string.IsNullOrEmpty(metin)) return "";
            int indeks = metin.IndexOf(Clixml, StringComparison.Ordinal);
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
    }
}
