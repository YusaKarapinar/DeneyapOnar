using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;

namespace DeneyapOnar
{
    public sealed class PaketDeposu
    {
        private readonly string payload, cache;
        private readonly Action<Uri, Stream> indir;
        public bool Cevrimdisi => Directory.Exists(payload);

        public PaketDeposu(string payload, string cache, Action<Uri, Stream> indir)
        {
            this.payload = payload;
            this.cache = cache;
            this.indir = indir;
        }

        public static void Dogrula(string dosya, string sha)
        {
            using (var hash = SHA256.Create())
            using (var akim = File.OpenRead(dosya))
                if (!string.Equals(BitConverter.ToString(hash.ComputeHash(akim)).Replace("-", ""),
                    sha, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("SHA256 uyuşmuyor: " + Path.GetFileName(dosya));
        }

        public string Al(Paket p)
        {
            if (string.IsNullOrWhiteSpace(p.sha256))
                throw new InvalidDataException("SHA256 pinlenmedi: " + p.id);
            var url = new Uri(p.url);
            var ad = Path.GetFileName(url.AbsolutePath);
            var kaynak = Path.Combine(payload, ad);
            Yollar.BaglantiEngelle(kaynak);
            var dizin = Path.Combine(cache, p.sha256);
            var hedef = Path.Combine(dizin, ad);
            Yollar.BaglantiEngelle(dizin);
            Directory.CreateDirectory(dizin);
            Yollar.BaglantiEngelle(hedef);
            if (Cevrimdisi) Dogrula(kaynak, p.sha256);
            if (File.Exists(hedef))
            {
                try { Dogrula(hedef, p.sha256); return hedef; }
                catch (InvalidDataException) { File.Delete(hedef); }
            }
            var gecici = hedef + "." + Guid.NewGuid().ToString("N") + ".part";
            try
            {
                using (var dosya = new FileStream(gecici, FileMode.CreateNew, FileAccess.Write))
                {
                    if (Cevrimdisi)
                    {
                        using (var veri = File.OpenRead(kaynak)) veri.CopyTo(dosya);
                    }
                    else indir(url, dosya);
                }
                Dogrula(gecici, p.sha256);
                File.Move(gecici, hedef);
                return hedef;
            }
            finally { File.Delete(gecici); }
        }
    }

    public static class Yollar
    {
        public static string Eskiz(Profil p) => Path.Combine(p.Kok, "Documents", "Arduino");
        public static string Yedek(string kok, DateTime zaman) =>
            Path.Combine(kok, "yedek", zaman.ToString("yyyyMMdd-HHmmss-fff", System.Globalization.CultureInfo.InvariantCulture));

        public static void BaglantiEngelle(string yol)
        {
            for (var ad = Path.GetFullPath(yol); ad != null; ad = Path.GetDirectoryName(ad))
            {
                try
                {
                    if ((File.GetAttributes(ad) & FileAttributes.ReparsePoint) != 0)
                        throw new InvalidDataException("Bağlantılı yol reddedildi: " + ad);
                }
                catch (FileNotFoundException) { }
                catch (DirectoryNotFoundException) { }
            }
        }

        public static string Yazilabilir(Profil p, string yol)
        {
            var tam = Path.GetFullPath(yol).TrimEnd(Path.DirectorySeparatorChar);
            var izinli = new[] { p.IdeAyar, Path.Combine(p.Kok, ".arduinoIDE"),
                Path.Combine(p.Yerel, "arduino"), p.Arduino15 };
            if (!izinli.Any(k => string.Equals(k, tam, StringComparison.OrdinalIgnoreCase) ||
                tam.StartsWith(k + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("Profilde korunan yol: " + tam);
            BaglantiEngelle(tam);
            return tam;
        }

        private static string Deger(string yol) => "'" + yol.Replace("'", "''") + "'";
        public static string Yaml(Profil p, string index, bool offline)
        {
            return "directories:\n  data: " + Deger(p.Arduino15) + "\n  user: " + Deger(Eskiz(p)) +
                "\n  downloads: " + Deger(Path.Combine(p.Arduino15, "staging")) +
                "\nboard_manager:\n  additional_urls:\n    - " + Deger(index) + "\n" +
                (offline ? "network:\n  proxy: 'http://127.0.0.1:1'\n" : "");
        }
    }

    public interface IOnarim
    {
        void PortlariBosalt();
        void IdeKapat();
        void AyarlariYedekle();
        bool IdeSaglam();
        string KurucuHazirla();
        void Kaldir();
        void Kur(string dosya);
        void KartKur(Paket paket);
        string SurucuHazirla(Paket paket);
        void SurucuKur(Paket paket, string cab);
    }

    public static class Onarim
    {
        public static void Calistir(IKontrol kontrol, IOnarim islem, CancellationToken iptal, Action<string> adim)
        {
            void Yap(string ad, Action eylem)
            {
                iptal.ThrowIfCancellationRequested();
                adim(ad);
                var sure = System.Diagnostics.Stopwatch.StartNew();
                try { eylem(); }
                finally { adim(ad + " • " + sure.ElapsedMilliseconds + " ms"); }
            }

            if (kontrol is PortKontrol) Yap("Seri portlar kontrol ediliyor", islem.PortlariBosalt);
            else if (kontrol is IdeKontrol)
            {
                Yap("IDE kapatılıyor", islem.IdeKapat);
                Yap("Ayarlar ve önbellek yedekleniyor", islem.AyarlariYedekle);
                if (islem.IdeSaglam()) return;
                string msi = null;
                Yap("IDE kurucusu doğrulanıyor", () => msi = islem.KurucuHazirla());
                // Kaldırma ile yeniden kurma arasında iptal edilmez.
                Yap("IDE yeniden kuruluyor", () => { islem.Kaldir(); islem.Kur(msi); });
            }
            else if (kontrol is PaketKontrol kart)
            {
                Yap("IDE kapatılıyor", islem.IdeKapat);
                Yap(kart.Ad + " kuruluyor", () => islem.KartKur(kart.Paket));
            }
            else if (kontrol is SurucuKontrol surucu)
            {
                string cab = null;
                Yap(surucu.Ad + " sürücü paketi doğrulanıyor", () => cab = islem.SurucuHazirla(surucu.Paket));
                Yap(surucu.Ad + " sürücüsü kuruluyor", () => islem.SurucuKur(surucu.Paket, cab));
            }
            else throw new NotSupportedException("Bu kontrol onarılamaz: " + kontrol.Ad);
        }

        public static bool GorevBitti(int durum, int kod) => durum != 2 && durum != 4 &&
            kod != 0x41303 && kod != 0x41301 && kod != 0x41325;

        public static bool Cikis(string arac, int kod)
        {
            if (kod == 0 || (arac == "pnputil" && kod == 259)) return false;
            if (arac != "arduino-cli" && (kod == 3010 || kod == 1641)) return true;
            throw new InvalidOperationException(arac + " başarısız. Çıkış kodu " + kod);
        }
    }
}
