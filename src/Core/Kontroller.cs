using System;
using System.Collections.Generic;
using System.Linq;

namespace DeneyapOnar
{
    public interface ISistem
    {
        bool SurucuVar(string ad);
        IEnumerable<Port> Portlar();
        IEnumerable<string> IdeSurumleri();
        bool PaketVar(Paket paket);
    }

    public sealed class Port
    {
        public string Ad, Kimlik;
    }

    public enum Durum { Tamam, Hata, Uyari }

    public sealed class Sonuc
    {
        public Durum Durum { get; }
        public string Mesaj { get; }
        public Sonuc(Durum durum, string mesaj) { Durum = durum; Mesaj = mesaj; }
    }

    public interface IKontrol
    {
        string Ad { get; }
        Sonuc Calistir();
    }

    public sealed class SurucuKontrol : IKontrol
    {
        private readonly ISistem sistem;
        public string Ad { get; }
        public SurucuKontrol(ISistem sistem, string ad) { this.sistem = sistem; Ad = ad; }
        public Sonuc Calistir() => sistem.SurucuVar(Ad)
            ? new Sonuc(Durum.Tamam, "Sürücü kurulu.")
            : new Sonuc(Durum.Hata, "Sürücü bulunamadı.");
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
            foreach (var port in sistem.Portlar())
            {
                var kartlar = manifest.Eslesmeler(port.Kimlik);
                if (kartlar.Length > 0)
                    liste.Add(port.Ad + " • " + string.Join(" / ", kartlar.Select(k => k.name)));
            }
            return liste.Count == 0
                ? new Sonuc(Durum.Hata, "Desteklenen bir kartın COM portu görünmüyor.")
                : new Sonuc(Durum.Tamam, "Olası eşleşmeler: " + string.Join(", ", liste));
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

        public Sonuc Calistir()
        {
            var bulunan = sistem.IdeSurumleri().ToArray();
            if (bulunan.Length == 0) return new Sonuc(Durum.Hata, "Kurulum bulunamadı.");
            return new Sonuc(bulunan.Any(v => Uyumlu(v, hedef)) ? Durum.Tamam : Durum.Uyari,
                "Kurulu: " + string.Join(", ", bulunan) + " • Hedef: " + hedef);
        }
    }

    public sealed class PaketKontrol : IKontrol
    {
        private readonly ISistem sistem;
        private readonly Paket paket;
        public string Ad => paket.id;
        public PaketKontrol(ISistem sistem, Paket paket) { this.sistem = sistem; this.paket = paket; }
        public Sonuc Calistir() => sistem.PaketVar(paket)
            ? new Sonuc(Durum.Tamam, paket.version + " kurulu.")
            : new Sonuc(Durum.Hata, paket.version + " eksik veya tamamlanmamış.");
    }
}
