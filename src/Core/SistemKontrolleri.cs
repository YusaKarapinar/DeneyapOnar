using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace DeneyapOnar
{
    public enum KontrolBolumu { Kurulum, Sistem }
    public enum SacDurumu { Bilinmiyor = -1, Kapali, Acik, Degerlendirme }

    public sealed class SistemBilgisi
    {
        public string WindowsAd = "Windows";
        public int WindowsBuild;
        public string WindowsUbr;
        public SacDurumu Sac = SacDurumu.Bilinmiyor;
        public long? RamToplamMb, RamBosMb;
        public DiskBilgisi[] Diskler = Array.Empty<DiskBilgisi>();

        public string Surum => WindowsAd + (WindowsBuild == 0 ? "" : " build " + WindowsBuild +
            (WindowsUbr == null ? "" : "." + WindowsUbr));
        public string Ozet
        {
            get
            {
                var sac = Sac == SacDurumu.Acik ? "açık" : Sac == SacDurumu.Kapali ? "kapalı" :
                    Sac == SacDurumu.Degerlendirme ? "değerlendirme" : "bilinmiyor";
                var ram = RamToplamMb.HasValue ? $"{RamBosMb} MB boş, toplam {RamToplamMb} MB" : "bilinmiyor";
                return $"{Surum} • Akıllı Uygulama Denetimi: {sac} • RAM: {ram}";
            }
        }
    }

    public sealed class DiskBilgisi
    {
        public string Kok;
        public long? BosBayt, ToplamBayt;
        public bool Profil, Sistem;
    }

    public sealed class CakisimBilgisi
    {
        public bool Ide1x, StoreIde;
        public string[] Ajanlar = Array.Empty<string>();
    }

    public abstract class SistemKontrol : IKontrol
    {
        public KontrolBolumu Bolum => KontrolBolumu.Sistem;
        public bool Onarilabilir => false;
        public abstract string Kimlik { get; }
        public abstract string Ad { get; }
        public abstract Sonuc Calistir();
        public void Onar(OnarimMotoru motor, CancellationToken iptal, Action<string> adim) =>
            throw new NotSupportedException();
    }

    public static class DiskGereksinimi
    {
        // Doğrulanmış araç boyutları bulunmadığında kullanılacak çevrimdışı tahminler.
        public static int Hesapla(DiskBilgisi disk, IEnumerable<string> hedefler)
        {
            int mb = 0;
            foreach (var id in hedefler)
            {
                if (disk.Profil && id == "deneyap:esp32") mb += 3500;
                if (disk.Profil && id == "arduino:avr") mb += 250;
                if (disk.Sistem && id == "arduino-ide") mb += 900;
                if (disk.Sistem && (id == "CP210x" || id == "CH340")) mb += 20;
            }
            return mb == 0 ? 0 : mb + 500;
        }
    }

    public sealed class DiskKontrol : SistemKontrol
    {
        public override string Kimlik => "disk";
        public override string Ad => "Disk alanı";
        private readonly DiskBilgisi[] diskler;
        private readonly string[] hedefler;
        public DiskKontrol(DiskBilgisi[] diskler, IEnumerable<string> hedefler)
        {
            this.diskler = diskler;
            this.hedefler = hedefler.ToArray();
        }

        public override Sonuc Calistir()
        {
            var satirlar = new List<string>();
            bool hata = false, uyari = false;
            foreach (var disk in diskler)
            {
                int gereken = DiskGereksinimi.Hesapla(disk, hedefler);
                var ad = disk.Kok.TrimEnd('\\');
                if (gereken == 0 && hedefler.Length > 0 && !(disk.Sistem && hedefler.Contains("port")))
                {
                    if (disk.BosBayt.HasValue) satirlar.Add($"{ad} {disk.BosBayt.Value >> 20} MB boş.");
                    continue;
                }
                if (!disk.BosBayt.HasValue)
                {
                    uyari = true;
                    satirlar.Add(ad + " boş alan okunamadı.");
                    continue;
                }
                decimal bos = disk.BosBayt.Value / 1048576m;
                int alt = gereken == 0 ? 256 : gereken;
                hata |= bos < alt;
                uyari |= bos < (gereken == 0 ? 1000 : gereken * 1.3m);
                satirlar.Add($"{ad} {decimal.Floor(bos)} MB boş, en az {alt} MB gerekli.");
            }
            var metin = string.Join(" ", satirlar);
            if (hata) return new Sonuc(Durum.Hata, "Yetersiz disk alanı. " + metin + " Gereksiz dosyaları temizleyip yeniden deneyin.");
            return new Sonuc(uyari ? Durum.Uyari : Durum.Tamam, metin);
        }
    }

    public sealed class CakisimKontrol : SistemKontrol
    {
        private readonly ISistem sistem;
        public CakisimKontrol(ISistem sistem) { this.sistem = sistem; }
        public override string Kimlik => "cakisim";
        public override string Ad => "Çakışan kurulumlar";
        public override Sonuc Calistir()
        {
            var bilgi = sistem.CakisimlariOku();
            var liste = new List<string>();
            if (bilgi.Ide1x) liste.Add("Arduino IDE 1.x");
            if (bilgi.StoreIde) liste.Add("Microsoft Store Arduino IDE");
            if (sistem.IdeKurulumlari().Where(k => !string.IsNullOrWhiteSpace(k.Surum) && !string.IsNullOrWhiteSpace(k.Dizin))
                .Select(k => Path.GetFullPath(k.Dizin).TrimEnd('/', '\\')).Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1)
                liste.Add("Birden çok Arduino IDE");
            liste.AddRange(bilgi.Ajanlar);
            return liste.Count == 0 ? new Sonuc(Durum.Tamam, "Çakışma bulunamadı.") :
                new Sonuc(Durum.Uyari, string.Join(", ", liste) + " • Fazla kurulumları kontrol edin, portu tarayan programları kapatın.");
        }
    }
}
