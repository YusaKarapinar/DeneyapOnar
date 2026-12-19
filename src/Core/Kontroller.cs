using System;
using System.Collections.Generic;
using System.Linq;

namespace DeneyapOnar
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

    public enum Durum { Tamam, Hata, Uyari }

    public sealed class Sonuc
    {
        public Durum Durum { get; }
        public string Mesaj { get; }
        public bool KartTakiliDegil { get; }
        public Sonuc(Durum durum, string mesaj, bool kartTakiliDegil = false)
        {
            Durum = durum;
            Mesaj = mesaj;
            KartTakiliDegil = kartTakiliDegil;
        }
    }

    public interface IKontrol
    {
        string Ad { get; }
        Sonuc Calistir();
    }

    public sealed class SurucuKontrol : IKontrol
    {
        private readonly ISistem sistem;
        public Paket Paket { get; }
        public string Ad => Paket.id;
        public SurucuKontrol(ISistem sistem, Paket paket) { this.sistem = sistem; Paket = paket; }
        public Sonuc Calistir() => Degerlendir(sistem.SurucuSurumleri(Ad), Paket.version);

        internal static Sonuc Degerlendir(IEnumerable<string> surumler, string hedef)
        {
            var bulunan = surumler.Distinct().ToArray();
            if (bulunan.Length == 0) return new Sonuc(Durum.Hata, "Sürücü bulunamadı.");
            var metin = "Kurulu: " + string.Join(", ", bulunan) + " • Hedef: " + hedef;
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
        private readonly Manifest manifest;
        public string Ad => "COM portu";
        public PortKontrol(ISistem sistem, Manifest manifest)
        {
            this.sistem = sistem;
            this.manifest = manifest;
        }

        public Sonuc Calistir()
        {
            var liste = new List<string>();
            bool hata = false;
            var aygitlar = sistem.Portlar().ToArray();
            foreach (var port in aygitlar)
            {
                var kartlar = manifest.Eslesmeler(port.Kimlik);
                if (kartlar.Length == 0) continue;
                var adaylar = string.Join(" / ", kartlar.Select(k => k.name));
                if (port.SorguHatasi != null)
                {
                    hata = true;
                    liste.Add((port.Ad ?? adaylar) + " • Sorgulanamadı: " + port.SorguHatasi);
                    continue;
                }
                if (port.Kod == 0 && !string.IsNullOrEmpty(port.Ad))
                {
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
                    liste.Add(port.Kod == 0
                        ? $"Takılı, COM portu bulunamadı (kod 0) • {adaylar}"
                        : $"Takılı, sürücü eksik veya aygıt hatalı (kod {port.Kod}) • {adaylar}");
                }
            }
            return liste.Count == 0
                ? new Sonuc(Durum.Hata, "Desteklenen kart takılı değil.", kartTakiliDegil: true)
                : new Sonuc(hata ? Durum.Hata : Durum.Tamam, "Olası eşleşmeler: " + string.Join(", ", liste));
        }
    }

    public sealed class IdeKontrol : IKontrol
    {
        private readonly ISistem sistem;
        private readonly string hedef;
        public string Ad => "Arduino IDE";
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
            var bulunan = surumler.Distinct().OrderBy(v => v, StringComparer.Ordinal).ToArray();
            if (bulunan.Length == 0) return new Sonuc(Durum.Hata, "Kurulum bulunamadı.");
            return new Sonuc(bulunan.Any(v => Uyumlu(v, hedef)) ? Durum.Tamam : Durum.Uyari,
                "Kurulu: " + string.Join(", ", bulunan) + " • Hedef: " + hedef);
        }
    }

    public sealed class PaketKontrol : IKontrol
    {
        private readonly ISistem sistem;
        private readonly Paket paket;
        public Paket Paket => paket;
        public string Ad => paket.id;
        public PaketKontrol(ISistem sistem, Paket paket) { this.sistem = sistem; this.paket = paket; }
        public Sonuc Calistir() => IdeKontrol.Degerlendir(sistem.PaketSurumleri(paket), paket.version);
    }
    public static class TopluOnarim
    {
        public static bool Onarilabilir(IKontrol kontrol) =>
            kontrol is IdeKontrol || kontrol is PaketKontrol || kontrol is PortKontrol || kontrol is SurucuKontrol;

        /// <summary>"Hepsini onar" bu satırı onarır mı? Kart takılı değilken port onarımı atlanır (CLI ile aynı kural).</summary>
        public static bool Uygun(IKontrol kontrol, Sonuc sonuc) =>
            Onarilabilir(kontrol) && sonuc != null && sonuc.Durum == Durum.Hata && !sonuc.KartTakiliDegil;
    }
}
