using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace KartOnar
{
    public sealed class IdeKurulum
    {
        public string Dizin { get; }
        public string Surum { get; }
        public Guid? MsiKodu { get; }
        public bool KullaniciKapsami { get; }

        public IdeKurulum(string dizin, string surum, Guid? msiKodu = null, bool kullaniciKapsami = false)
        {
            Dizin = dizin;
            Surum = surum;
            MsiKodu = msiKodu;
            KullaniciKapsami = kullaniciKapsami;
        }
    }

    public interface ISistem
    {
        Profil Hedef { get; }
        SistemBilgisi SistemBilgisiOku();
        CakisimBilgisi CakisimlariOku();
        /// <summary>Kimliği kapsayan oem*.inf dosyalarının DriverVer sürümleri; boşsa sürücü yok.</summary>
        IEnumerable<string> SurucuSurumleri(string ad);
        IEnumerable<Port> Portlar();
        IEnumerable<IdeKurulum> IdeKurulumlari();
        IEnumerable<string> PaketSurumleri(Paket paket);
    }

    public sealed class Port
    {
        public string Ad, Kimlik, Kapsayici, Sahip, SorguHatasi;
        public uint? Kod;
    }

    public enum Durum { Tamam, Hata, Uyari, Bilgi }

    public sealed class Sonuc
    {
        internal string[] PortAdlari { get; set; }
        internal bool SurucuEksik { get; set; }
        public Durum Durum { get; }
        public string Mesaj { get; }
        public string TopluAtlamaNedeni { get; }
        public bool TopluOnarimIcinUygun => Durum == Durum.Hata && TopluAtlamaNedeni == null;

        public Sonuc(Durum durum, string mesaj, string topluAtlamaNedeni = null)
        {
            Durum = durum;
            Mesaj = mesaj;
            TopluAtlamaNedeni = topluAtlamaNedeni;
        }
    }

    public interface IKontrol
    {
        KontrolBolumu Bolum { get; }
        bool Onarilabilir { get; }
        string Kimlik { get; }
        string Ad { get; }
        Sonuc Calistir();
        void Onar(OnarimMotoru motor, CancellationToken iptal, Action<string> adim);
    }

    public sealed class SurucuKontrol : IKontrol
    {
        private readonly ISistem sistem;
        private Paket Paket { get; }
        public KontrolBolumu Bolum => KontrolBolumu.Kurulum;
        public bool Onarilabilir => true;
        public string Kimlik => Paket.id;
        public string Ad => Paket.id;
        public void Onar(OnarimMotoru motor, CancellationToken iptal, Action<string> adim) =>
            motor.SurucuKur(Paket, iptal, adim);

        public SurucuKontrol(ISistem sistem, Paket paket) { this.sistem = sistem; Paket = paket; }
        public Sonuc Calistir() => Degerlendir(sistem.SurucuSurumleri(Ad), Paket.version);

        internal static Sonuc Degerlendir(IEnumerable<string> surumler, string hedef)
        {
            var paketler = surumler.ToArray();
            var bulunan = paketler.Distinct().ToArray();
            if (bulunan.Length == 0) return new Sonuc(Durum.Hata, "Sürücü bulunamadı.");
            var metin = "Kurulu: " + string.Join(", ", bulunan) + " • Hedef: " + hedef;
            if (paketler.Length > 1) metin += " • Birden çok sürücü paketi (oem*.inf) var.";
            // Okunamayan sürüm eski sayılmaz; yalnız kesin eski sürüm uyarı verir.
            if (!Version.TryParse(hedef, out var h) ||
                bulunan.Any(v => !Version.TryParse(v, out var k) || k >= h))
                return new Sonuc(Durum.Tamam, metin);
            return new Sonuc(Durum.Uyari, metin + " • Kurulu sürücü eski.");
        }
    }

    public sealed class PortKontrol : IKontrol
    {
        private readonly ISistem sistem;
        internal const string KartYok = "Kart takılı değil. Port onarımı atlandı.";
        private readonly Manifest manifest;
        public KontrolBolumu Bolum => KontrolBolumu.Kurulum;
        public bool Onarilabilir => true;
        public string Kimlik => "port";
        public string Ad => "COM portu";
        public void Onar(OnarimMotoru motor, CancellationToken iptal, Action<string> adim) =>
            motor.PortlariBosalt(iptal, adim);

        public PortKontrol(ISistem sistem, Manifest manifest)
        {
            this.sistem = sistem;
            this.manifest = manifest;
        }

        public Sonuc Calistir()
        {
            var liste = new List<string>();
            bool hata = false;
            var bilinmeyen = new List<string>();
            var portlar = new List<string>();
            bool surucuEksik = false;
            var aygitlar = sistem.Portlar().ToArray();
            foreach (var port in aygitlar)
            {
                var kartlar = manifest.Eslesmeler(port.Kimlik);
                var kimlik = port.Kimlik?.Split('\\').ElementAtOrDefault(1);
                if (kartlar.Length == 0)
                {
                    if (port.Kod > 0 && bilinmeyen.Count < 3 &&
                        port.Kimlik?.StartsWith(@"USB\", StringComparison.OrdinalIgnoreCase) == true)
                        bilinmeyen.Add($"Bilinmeyen USB aygıtı ({kimlik}, kod {port.Kod})");
                    continue;
                }
                var adaylar = string.Join(" / ", kartlar.Select(k => k.name));
                if (port.SorguHatasi != null)
                {
                    hata = true;
                    liste.Add((port.Ad ?? adaylar) + " • Sorgulanamadı: " + port.SorguHatasi);
                    continue;
                }
                if (port.Kod == 0 && !string.IsNullOrEmpty(port.Ad))
                {
                    portlar.Add(port.Ad);
                    if (!string.IsNullOrEmpty(port.Sahip)) hata = true;
                    liste.Add(port.Ad + " • " + adaylar +
                        (string.IsNullOrEmpty(port.Sahip) ? "" : " • Meşgul: " + port.Sahip));
                }
                else
                {
                    // Bileşik USB aygıtının üst düğümü ve JTAG arayüzü COM açmaz.
                    if (port.Kod == 0 && !string.IsNullOrEmpty(port.Kapsayici) &&
                        aygitlar.Any(a => a.Kod == 0 && !string.IsNullOrEmpty(a.Ad) &&
                            string.Equals(a.Kapsayici, port.Kapsayici, StringComparison.OrdinalIgnoreCase))) continue;
                    hata = true;
                    if (!port.Kod.HasValue)
                    {
                        liste.Add($"Takılı, hata kodu bilinmiyor • {adaylar}");
                        continue;
                    }
                    if (port.Kod == 28) surucuEksik = true;
                    var cip = string.Join("/", kartlar.Select(k => k.chip).Distinct());
                    liste.Add(port.Kod == 28
                        ? $"Takılı ({kimlik}), {cip} sürücüsü eksik (kod 28) • {adaylar}"
                        : port.Kod == 0
                        ? $"Takılı, COM portu bulunamadı (kod 0) • {adaylar}"
                        : $"Takılı ({kimlik}), {cip} sürücüsü veya aygıt hatalı (kod {port.Kod}) • {adaylar}");
                }
            }
            var ek = bilinmeyen.Count == 0 ? "" : " " + string.Join(", ", bilinmeyen) + ". USB kablosunu kontrol edin.";
            var sonuc = liste.Count == 0
                ? new Sonuc(Durum.Hata, "Desteklenen kart takılı değil." + ek, topluAtlamaNedeni: KartYok)
                : new Sonuc(hata ? Durum.Hata : Durum.Tamam, "Olası eşleşmeler: " + string.Join(", ", liste) + (hata ? ek : ""));
            sonuc.PortAdlari = portlar.Distinct().ToArray();
            sonuc.SurucuEksik = surucuEksik;
            return sonuc;
        }
    }

    public sealed class IdeKontrol : IKontrol
    {
        private readonly ISistem sistem;
        private readonly string hedef;
        public KontrolBolumu Bolum => KontrolBolumu.Kurulum;
        public bool Onarilabilir => true;
        public string Kimlik => "arduino-ide";
        public string Ad => "Arduino IDE";
        public void Onar(OnarimMotoru motor, CancellationToken iptal, Action<string> adim) =>
            motor.IdeOnar(iptal, adim);

        public IdeKontrol(ISistem sistem, string hedef) { this.sistem = sistem; this.hedef = hedef; }

        public static bool Uyumlu(string mevcut, string hedef)
        {
            return Version.TryParse(mevcut, out var a) && Version.TryParse(hedef, out var b)
                && a.Major == b.Major && a.Minor == b.Minor && a.Build == b.Build
                && Math.Max(0, a.Revision) == Math.Max(0, b.Revision);
        }

        public Sonuc Calistir() => Degerlendir(sistem.IdeKurulumlari()
            .Select(k => k.Surum).Where(s => !string.IsNullOrWhiteSpace(s)), hedef);

        internal static Sonuc Degerlendir(IEnumerable<string> surumler, string hedef)
        {
            var bulunan = surumler
                .Select(v => Version.TryParse(v, out var surum) && surum.Revision == 0 ? surum.ToString(3) : v)
                .Distinct().OrderBy(v => v, StringComparer.Ordinal).ToArray();
            if (bulunan.Length == 0) return new Sonuc(Durum.Hata, "Kurulum bulunamadı.");
            return new Sonuc(bulunan.Any(v => Uyumlu(v, hedef)) ? Durum.Tamam : Durum.Uyari,
                "Kurulu: " + string.Join(", ", bulunan) + " • Hedef: " + hedef);
        }
    }

    public sealed class PaketKontrol : IKontrol
    {
        private readonly ISistem sistem;
        private readonly Paket paket;
        public KontrolBolumu Bolum => KontrolBolumu.Kurulum;
        public bool Onarilabilir => true;
        public string Kimlik => paket.id;
        public string Ad => paket.id;
        public void Onar(OnarimMotoru motor, CancellationToken iptal, Action<string> adim) =>
            motor.KartKur(paket, iptal, adim);

        public PaketKontrol(ISistem sistem, Paket paket) { this.sistem = sistem; this.paket = paket; }
        public Sonuc Calistir() => IdeKontrol.Degerlendir(sistem.PaketSurumleri(paket), paket.version);
    }

    public static class Kontroller
    {
        public static readonly IReadOnlyList<string> HedefKimlikleri = Array.AsReadOnly(new[]
        {
            "port", "arduino-ide", "deneyap:esp32", "arduino:avr", "CP210x", "CH340", "kutuphaneler"
        });

        /// <summary>Taramanın ürettiği satırlar, çalışma sırasıyla. Manifest okunmadan da gösterilebilir.</summary>
        internal static readonly IReadOnlyList<(string Kimlik, string Ad, KontrolBolumu Bolum)> TaramaSatirlari = Array.AsReadOnly(new[]
        {
            ("CP210x", "CP210x", KontrolBolumu.Kurulum),
            ("CH340", "CH340", KontrolBolumu.Kurulum),
            ("port", "COM portu", KontrolBolumu.Kurulum),
            ("arduino-ide", "Arduino IDE", KontrolBolumu.Kurulum),
            ("deneyap:esp32", "deneyap:esp32", KontrolBolumu.Kurulum),
            ("arduino:avr", "arduino:avr", KontrolBolumu.Kurulum),
            ("kutuphaneler", "Atölye kütüphaneleri", KontrolBolumu.Kurulum),
            ("sistem", "Sistem", KontrolBolumu.Sistem),
            ("disk", "Disk alanı", KontrolBolumu.Sistem),
            ("cakisim", "Çakışan kurulumlar", KontrolBolumu.Sistem)
        });

        public static bool GecerliOnarimHedefi(string hedef) =>
            hedef == "hepsi" || HedefKimlikleri.Contains(hedef, StringComparer.Ordinal);

        public static string HedefListesiMetni => string.Join("|", HedefKimlikleri) + "|hepsi";

        public static IKontrol[] Olustur(ISistem sistem, Manifest manifest, KutuphaneKontrol kutuphaneler) => new IKontrol[]
        {
            new SurucuKontrol(sistem, manifest.Bul("CP210x")),
            new SurucuKontrol(sistem, manifest.Bul("CH340")),
            new PortKontrol(sistem, manifest),
            new IdeKontrol(sistem, manifest.Bul("arduino-ide").version),
            new PaketKontrol(sistem, manifest.Bul("deneyap:esp32")),
            new PaketKontrol(sistem, manifest.Bul("arduino:avr")),
            kutuphaneler
        };
    }
}
