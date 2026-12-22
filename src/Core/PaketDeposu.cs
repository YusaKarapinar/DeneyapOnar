using System;
using System.IO;
using System.Security.Cryptography;
using System.Threading;

namespace KartOnar
{
    public sealed class PaketDeposu
    {
        private readonly string payload, cache;
        private readonly Action<Uri, Stream> indir;
        private readonly Action<IndirmeDurumu> bildir;
        private readonly CancellationToken iptal;
        private readonly Func<Paket, string, bool> sinif;
        public bool Cevrimdisi => Directory.Exists(payload);

        public PaketDeposu(string payload, string cache, Action<Uri, Stream> indir,
            Action<IndirmeDurumu> bildir = null, CancellationToken iptal = default,
            Func<Paket, string, bool> sinif = null)
        {
            this.payload = payload;
            this.cache = cache;
            this.indir = indir;
            this.bildir = bildir;
            this.iptal = iptal;
            this.sinif = sinif;
        }

        public static void Dogrula(string dosya, string sha)
        {
            using (var akim = File.OpenRead(dosya)) Dogrula(akim, dosya, sha);
        }

        internal static void Dogrula(Stream akim, string dosya, string sha)
        {
            using (var hash = SHA256.Create())
                if (!string.Equals(BitConverter.ToString(hash.ComputeHash(akim)).Replace("-", ""),
                    sha, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("SHA256 uyuşmuyor: " + Path.GetFileName(dosya));
        }

        private static bool YereldenAl(Func<string, bool> yerel, string gecici, string sha)
        {
            try
            {
                if (yerel(gecici))
                {
                    Dogrula(gecici, sha);
                    return true;
                }
            }
            catch (InvalidDataException) { /* Bozuk yerel kopya yerine asıl kaynağı dene. */ }
            File.Delete(gecici);
            return false;
        }

        public string Al(Paket p) => Al(p, sinif == null ? (Func<string, bool>)null : gecici => sinif(p, gecici));

        public string Al(Paket p, Func<string, bool> yerel)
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
                if (!Cevrimdisi && yerel != null && YereldenAl(yerel, gecici, p.sha256))
                {
                    File.Move(gecici, hedef);
                    return hedef;
                }
                using (var dosya = new FileStream(gecici, FileMode.CreateNew, FileAccess.Write))
                {
                    if (Cevrimdisi)
                    {
                        using (var veri = File.OpenRead(kaynak))
                            IndirmeDurumu.Kopyala(veri, dosya, veri.Length, iptal, bildir);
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
}
