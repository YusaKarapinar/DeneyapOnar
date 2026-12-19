using System;
using System.IO;
using System.Security.Cryptography;
using System.Threading;

namespace DeneyapOnar
{
    public sealed class PaketDeposu
    {
        private readonly string payload, cache;
        private readonly Action<Uri, Stream> indir;
        private readonly Action<IndirmeDurumu> bildir;
        private readonly CancellationToken iptal;
        public bool Cevrimdisi => Directory.Exists(payload);

        public PaketDeposu(string payload, string cache, Action<Uri, Stream> indir,
            Action<IndirmeDurumu> bildir = null, CancellationToken iptal = default)
        {
            this.payload = payload;
            this.cache = cache;
            this.indir = indir;
            this.bildir = bildir;
            this.iptal = iptal;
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
