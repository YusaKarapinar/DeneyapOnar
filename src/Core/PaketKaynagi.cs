using System;
using System.IO;
using System.Linq;
using System.Threading;

namespace KartOnar
{
    /// <summary>
    /// Doğrulanmış paketi önce sınıf sunucusundan, olmazsa internetten getirir. Onarım ve uzak destek bunu kullanır.
    /// Sunucu henüz aranmadıysa küçük paket önce kısa süre internetten denenir.
    /// Satırları yalnız verilen <c>log</c> ile yazar, bu nedenle başka bir işle aynı anda çalışabilir.
    /// </summary>
    internal sealed class PaketKaynagi
    {
        // Sunucu araması 2 sn sürer. Bu boyutun altındaki paket 1 MB/sn ağda daha çabuk iner.
        private const long KucukPaket = 1L << 20;

        private readonly Manifest manifest;
        private readonly IOnarimOrtami ortam;
        private readonly Action<string> log;
        private readonly Action<IndirmeDurumu> indirme;
        private readonly Func<string, DateTime, DateTime, string> sureSatiri;

        /// <param name="sureSatiri">Her denemenin kaynağını, başlangıcını ve bitişini günlük satırına çevirir; null ise yazılmaz.</param>
        internal PaketKaynagi(Manifest manifest, IOnarimOrtami ortam, Action<string> log,
            Action<IndirmeDurumu> indirme = null,
            Func<string, DateTime, DateTime, string> sureSatiri = null)
        {
            this.manifest = manifest;
            this.ortam = ortam;
            this.log = log;
            this.indirme = indirme;
            this.sureSatiri = sureSatiri;
        }

        /// <summary>Yanıt vermeyen internet, sınıf sunucusunu bundan uzun bekletmesin.</summary>
        internal TimeSpan KucukPaketSiniri { get; set; } = TimeSpan.FromSeconds(10);

        internal PaketDeposu Depo(CancellationToken iptal) =>
            new PaketDeposu(ortam.PayloadDizini, Path.Combine(ortam.KorumaliKok, "cache"), (url, hedef) =>
                InternettenAl(url, hedef, manifest.packages.FirstOrDefault(p => p.url == url.OriginalString)?.size, iptal),
                indirme, iptal, (paket, gecici) =>
                {
                    var ad = Path.GetFileName(new Uri(paket.url).AbsolutePath);
                    return KucuguInternettenAl(paket, ad, gecici, iptal) ||
                        SiniftanAl(ad, paket.sha256, paket.size, gecici, iptal);
                });

        private void InternettenAl(Uri url, Stream hedef, long? boyut, CancellationToken iptal)
        {
            log(GunlukSatiri.Indiriliyor(url));
            Olc("internet", () =>
            {
                ortam.Indir(url, hedef, iptal, indirme, boyut);
                return true;
            });
        }

        /// <summary>Başarısızsa false döner; çağıran sınıf sunucusunu, ardından süre sınırı olmadan interneti dener.</summary>
        private bool KucuguInternettenAl(Paket paket, string ad, string gecici, CancellationToken iptal)
        {
            if (!(paket.size <= KucukPaket) || ortam.Sinif.Arandi) return false;
            using (var sinir = CancellationTokenSource.CreateLinkedTokenSource(iptal))
                try
                {
                    sinir.CancelAfter(KucukPaketSiniri);
                    using (var dosya = new FileStream(gecici, FileMode.CreateNew, FileAccess.Write))
                        InternettenAl(new Uri(paket.url), dosya, paket.size, sinir.Token);
                    // Okul ağının giriş sayfası da dosya yerine gelebilir.
                    PaketDeposu.Dogrula(gecici, paket.sha256);
                    return true;
                }
                catch (Exception hata) when (!iptal.IsCancellationRequested)
                {
                    log(GunlukSatiri.Uyari(ad + " internetten alınamadı. Sınıf sunucusu aranıyor. " +
                        (sinir.IsCancellationRequested ? "Süre doldu." : hata.Message)));
                    File.Delete(gecici);
                    return false;
                }
        }

        /// <summary>Sunucu yoksa veya aktarım bozulursa false döner; çağıran asıl kaynağı kullanır.</summary>
        internal bool SiniftanAl(string ad, string sha, long? boyut, string gecici, CancellationToken iptal) =>
            Olc("yerel ağ", () =>
            {
                if (!ortam.Sinif.Var(iptal)) return false;
                log(GunlukSatiri.SiniftanIndiriliyor(ad));
                try
                {
                    ortam.Sinif.Al(sha, gecici, boyut, iptal, indirme);
                    return true;
                }
                catch (Exception hata) when (!iptal.IsCancellationRequested)
                {
                    log(GunlukSatiri.SiniftanAlinamadi(ad, hata.Message));
                    return false;
                }
            });

        private bool Olc(string kaynak, Func<bool> al)
        {
            var basla = DateTime.Now;
            try { return al(); }
            finally { if (sureSatiri != null) log(sureSatiri(kaynak, basla, DateTime.Now)); }
        }
    }
}
